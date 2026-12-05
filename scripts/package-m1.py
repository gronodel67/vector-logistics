"""Package the two verified M1 Players with Unix executable permissions."""
from pathlib import Path
import hashlib
import json
import stat
import zipfile

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'out' / 'M1'


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    checksums = []
    build_ids = set()
    prepared = []
    common_inputs = None
    for platform in ('windows', 'linux'):
        player = OUTPUT / platform / 'player'
        manifest_path = player / 'BuildManifest.json'
        manifest = json.loads(manifest_path.read_text(encoding='utf-8-sig'))
        build_ids.add(manifest['buildId'])
        if manifest['sourceInputsSha256'] != sha256(player / 'SourceInputs.json'):
            raise RuntimeError(f'{platform}: mismatched SourceInputs')
        executable = 'VectorLogistics.exe' if platform == 'windows' else 'VectorLogistics.x86_64'
        if not (player / executable).is_file():
            raise RuntimeError(f'{platform}: missing executable')
        source_inputs = json.loads((player / 'SourceInputs.json').read_text(encoding='utf-8-sig'))
        authored = {item['path']: item['sha256'] for item in source_inputs
                    if item['path'].startswith('Assets/')}
        if common_inputs is not None and authored != common_inputs:
            raise RuntimeError('Players were built from different authored assets or code')
        common_inputs = authored
        prepared.append((platform, player, executable, manifest))
    if len(build_ids) != 1:
        raise RuntimeError('Players belong to different builds')
    for platform, player, executable, manifest in prepared:
        archive = OUTPUT / f"{manifest['buildId']}-{platform}-x64.zip"
        temporary = archive.with_suffix('.zip.tmp')
        with zipfile.ZipFile(temporary, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as bundle:
            for path in sorted(player.rglob('*')):
                if not path.is_file():
                    continue
                relative = path.relative_to(player)
                if any(any(marker in part.lower() for marker in ('backup', 'debug', 'donotship')) or part.startswith('staging-') for part in relative.parts):
                    raise RuntimeError(f'Unexpected directory in Player: {relative}')
                info = zipfile.ZipInfo(relative.as_posix(), (2026, 11, 5, 0, 0, 0))
                info.create_system = 3
                mode = 0o755 if path.name == 'VectorLogistics.x86_64' or path.suffix == '.sh' else 0o644
                info.external_attr = (stat.S_IFREG | mode) << 16
                info.compress_type = zipfile.ZIP_DEFLATED
                bundle.writestr(info, path.read_bytes())
        with zipfile.ZipFile(temporary) as bundle:
            if bundle.testzip() is not None:
                raise RuntimeError('Invalid archive')
            if platform == 'linux' and bundle.getinfo(executable).external_attr >> 16 & 0o111 != 0o111:
                raise RuntimeError('Missing Linux execute permissions')
        temporary.replace(archive)
        checksums.append(f'{sha256(archive)}  {archive.name}')
    (OUTPUT / 'checksums.sha256').write_text('\n'.join(checksums) + '\n', encoding='utf-8')
    print('\n'.join(checksums))


if __name__ == '__main__':
    main()
