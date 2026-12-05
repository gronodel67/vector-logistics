#!/usr/bin/env python3
"""Convert the attributed DB-IP Country Lite CSV into sorted binary ranges."""

import argparse
import csv
import gzip
import ipaddress
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    ranges = {4: [], 6: []}
    with gzip.open(args.source, "rt", encoding="ascii", newline="") as file:
        for start, end, country in csv.reader(file):
            first = ipaddress.ip_address(start)
            last = ipaddress.ip_address(end)
            if first.version != last.version or first > last or len(country) != 2 or not country.isalpha():
                raise ValueError(f"Invalid country range: {start}")
            ranges[first.version].append((first.packed, last.packed, country.encode("ascii")))
    args.destination.mkdir(parents=True, exist_ok=True)
    for version, records in ranges.items():
        records.sort()
        if any(previous[1] >= current[0] for previous, current in zip(records, records[1:])):
            raise ValueError(f"Overlapping IPv{version} ranges")
        with (args.destination / f"country-v{version}.dat").open("wb") as file:
            for record in records:
                file.write(b"".join(record))
        print(f"IPv{version}: {len(records)} ranges")


if __name__ == "__main__":
    main()
