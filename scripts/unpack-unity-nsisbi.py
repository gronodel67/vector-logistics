"""Read Unity NSISBI file payloads without executing an installer.

Tooling only. Algorithm adapted from Midori Kochiya's MIT-licensed
https://github.com/kmod-midori/unity-nsisbi-ext (2024).
Only trusted, checksum-verified Unity distributions are supported.
"""
import argparse
import lzma
import mmap
import pathlib
import re
import struct


def decoder(props):
    value = props[0]
    return lzma.LZMADecompressor(format=lzma.FORMAT_RAW, filters=[{
        "id": lzma.FILTER_LZMA1, "dict_size": struct.unpack_from("<I", props, 1)[0],
        "lc": value % 9, "lp": value // 9 % 5, "pb": value // 45,
    }])


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("installer", type=pathlib.Path)
    parser.add_argument("output", type=pathlib.Path)
    parser.add_argument("--filter", default=r"^Editor/")
    parser.add_argument("--list", action="store_true")
    args = parser.parse_args()
    root = args.output.resolve()
    pattern = re.compile(args.filter)
    with args.installer.open("rb") as source, mmap.mmap(source.fileno(), 0, access=mmap.ACCESS_READ) as data:
        base = data.find(b"\xef\xbe\xad\xdeNullsoftInst") - 4
        if base < 0:
            raise ValueError("NSIS signature missing")
        flags, signature, magic, header_size, archive_size = struct.unpack_from("<II12sII", data, base)
        if not flags & 0x30 or flags & 0x40:
            raise ValueError("Unsupported NSISBI layout; expected Unity embedded data")
        if not 0 < header_size <= 32 * 1024 * 1024:
            raise ValueError("Header bound")
        cursor = base + 36
        compressed = struct.unpack_from("<I", data, cursor)[0]
        size = compressed & 0x7fffffff
        cursor += 4
        if not compressed & 0x80000000 or cursor + size > len(data):
            raise ValueError("Compressed header bounds")
        header = decoder(data[cursor:cursor + 5]).decompress(data[cursor + 5:cursor + size], max_length=header_size)
        if len(header) != header_size:
            raise ValueError("Incomplete header")
        start_data = cursor + size
        blocks = [struct.unpack_from("<II", header, 4 + i * 8) for i in range(8)]
        entries, count = blocks[2]
        strings = blocks[3][0]
        if count > 500000 or entries + count * 36 > len(header) or strings >= len(header):
            raise ValueError("Entry bounds")

        # Unity's Editor package places its recursive Data tree beneath the
        # NSIS internal _OUTDIR slot (31), separate from literal Editor paths.
        variables = {21: "", 22: "", 23: "_installer", 25: "_temporary", 26: "_plugins", 31: "Editor/Data"}

        def text(index):
            units = []
            offset = strings + index * 2
            for _ in range(65536):
                value = struct.unpack_from("<H", header, offset)[0]
                offset += 2
                if value == 0:
                    break
                if value == 3:
                    coded = struct.unpack_from("<H", header, offset)[0]
                    variable = (coded & 0x7f) | (((coded >> 8) & 0x7f) << 7)
                    replacement = variables.get(variable, f"_variable_{variable}")
                    units.extend(struct.unpack("<" + "H" * (len(replacement.encode("utf-16-le")) // 2), replacement.encode("utf-16-le")))
                    offset += 2
                elif value == 2:
                    offset += 2
                else:
                    units.append(value)
            return b"".join(struct.pack("<H", x) for x in units).decode("utf-16-le").replace("\\", "/").lstrip("/")

        def references(index, variable):
            offset = strings + index * 2
            for _ in range(65536):
                value = struct.unpack_from("<H", header, offset)[0]
                offset += 2
                if value == 0:
                    return False
                if value in (2, 3):
                    coded = struct.unpack_from("<H", header, offset)[0]
                    offset += 2
                    if value == 3 and ((coded & 0x7f) | (((coded >> 8) & 0x7f) << 7)) == variable:
                        return True
            raise ValueError("String limit")

        directory = ""
        stack = []
        written = 0
        for index in range(count):
            command, *params = struct.unpack_from("<9I", header, entries + index * 36)
            if command == 31:
                if params[1] == 0:
                    stack.append(text(params[0]))
                elif params[1] == 1 and stack:
                    variables[params[0]] = stack.pop()
            elif command == 25 and params[0] != 21:
                variables[params[0]] = text(params[1])
            elif command == 11 and params[1]:
                directory = text(params[0])
                variables[22] = directory
                if not references(params[0], 31):
                    variables[31] = directory
            elif command == 20:
                name = text(params[1])
                relative = pathlib.PurePosixPath(directory) / name
                if not pattern.search(str(relative)):
                    continue
                if ".." in relative.parts or relative.is_absolute() or ":" in str(relative):
                    raise ValueError("Unsafe archived path")
                destination = (root / relative).resolve()
                if not destination.is_relative_to(root):
                    raise ValueError("Outside extraction root")
                if args.list:
                    print(relative)
                    continue
                offset = start_data + params[2]
                size = struct.unpack_from("<I", data, offset)[0]
                compressed = bool(size & 0x80000000)
                size &= 0x7fffffff
                offset += 4
                end = offset + size
                if end > len(data):
                    raise ValueError("File data bound")
                destination.parent.mkdir(parents=True, exist_ok=True)
                with destination.open("wb") as target:
                    if compressed and size:
                        decompressor = decoder(data[offset:offset + 5])
                        offset += 5
                        total = 0
                        while offset < end or not decompressor.needs_input:
                            block = data[offset:min(offset + 1048576, end)] if decompressor.needs_input else b""
                            offset += len(block)
                            output = decompressor.decompress(block, max_length=1048576)
                            total += len(output)
                            if total > 2 * 1024 * 1024 * 1024:
                                raise ValueError("Expanded file bound")
                            target.write(output)
                            if decompressor.eof:
                                break
                    else:
                        target.write(data[offset:end])
                written += 1
                if written % 500 == 0:
                    print(f"Extracted {written} files", flush=True)
        print(f"Completed: {written} extracted files")


if __name__ == "__main__":
    main()
