#!/usr/bin/env python3
"""Measure local forum read requests under ten parallel clients."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from http.client import HTTPConnection
import json
import math
from pathlib import Path
from time import perf_counter
from urllib.parse import urlencode, urlsplit


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("url")
    parser.add_argument("report", type=Path)
    parser.add_argument("--rounds", type=int, default=15)
    args = parser.parse_args()
    endpoint = urlsplit(args.url)
    if endpoint.scheme != "http" or not endpoint.hostname or endpoint.path not in ("", "/"):
        parser.error("Use a local HTTP origin.")
    pools = {
        "index": ["/ru/forum", "/en/forum"],
        "category": ["/ru/forum/c/transport", "/en/forum/c/industry"],
        "tracker": ["/ru/forum/tracker", "/en/forum/tracker?language=en"],
        "search": [
            "/ru/forum/search?" + urlencode({"q": "светофоры"}),
            "/en/forum/search?" + urlencode({"q": "steelworks"}),
            "/en/forum/search?" + urlencode({"q": "m6.2042", "titles": 1}),
            "/ru/forum/search?" + urlencode({"q": "доставка грузов"}),
        ],
    }

    def request(sample):
        index, route = sample
        begin = perf_counter()
        source = (f"127.0.0.{2 + index % 10}", 0) if endpoint.hostname == "127.0.0.1" else None
        connection = HTTPConnection(endpoint.hostname, endpoint.port, timeout=30, source_address=source)
        try:
            connection.request("GET", route)
            response = connection.getresponse()
            response.read()
            status = response.status
        except OSError:
            status = 0
        finally:
            connection.close()
        return route, status, round((perf_counter() - begin) * 1000, 3)

    results = {}
    with ThreadPoolExecutor(max_workers=10) as pool:
        for label, routes in pools.items():
            list(pool.map(request, enumerate(routes * 10)))
            samples = list(pool.map(request, enumerate(routes * args.rounds)))
            durations = sorted(sample[2] for sample in samples)
            results[label] = {
                "count": len(samples),
                "p50_ms": durations[math.ceil(0.50 * len(samples)) - 1],
                "p95_ms": durations[math.ceil(0.95 * len(samples)) - 1],
                "errors": sum(status != 200 for _, status, _ in samples),
                "samples": [{"route": route, "status": status, "ms": ms} for route, status, ms in samples],
            }
    args.report.write_text(json.dumps({"clients": 10, "measure": "HTTP elapsed time", "results": results}, indent=2) + "\n", encoding="utf-8")
    return int(any(group["errors"] for group in results.values()))


if __name__ == "__main__":
    raise SystemExit(main())
