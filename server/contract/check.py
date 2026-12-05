from pathlib import Path
import argparse
import json
import ssl
import sys
import urllib.error
import urllib.request

from jsonschema import Draft202012Validator, FormatChecker, ValidationError

ROOT = Path(__file__).parent
SPEC = json.loads((ROOT / "openapi.json").read_text(encoding="utf-8"))


def check(document, path, status, method="get", content_type="application/json"):
    response = SPEC["paths"][path][method]["responses"][str(status)]
    if "$ref" in response:
        response = SPEC["components"]["responses"][response["$ref"].split("/")[-1]]
    content = response.get("content", {})
    if not content:
        if document is not None:
            raise ValueError("unexpected body")
        return
    schema = content[content_type]["schema"]
    if content_type != "application/json":
        return
    wrapped = {"components": SPEC["components"], **schema}
    Draft202012Validator(wrapped, format_checker=FormatChecker()).validate(document)


def audit(report):
    seen = set()
    errors = 0
    count = 0
    for line in sys.stdin:
        record = json.loads(line)
        path, method, status = (record[key] for key in ("path", "method", "status"))
        count += 1
        route = f"{method.upper()} {path} {status}"
        try:
            document = json.loads(record["body"]) if record["body"] else None
            check(document, path, status, method, record["type"])
        except ValidationError as error:
            where = ".".join(str(item) for item in error.absolute_path) or "(root)"
            print(f"{route} violates {error.validator} at {where}", file=sys.stderr)
            errors += 1
        except (KeyError, ValueError):
            print(f"{route} status or media type is missing from contract", file=sys.stderr)
            errors += 1
        else:
            seen.add((method, path, status))
    expected = {(method, path) for path, methods in SPEC["paths"].items() for method in methods}
    covered = {(method, path) for method, path, status in seen if 200 <= status < 300}
    missing = expected - covered
    for method, path in sorted(missing):
        print(f"{method.upper()} {path} lacks a successful response", file=sys.stderr)
    if not count:
        print("No responses captured", file=sys.stderr)
    summary = {"responses": count, "successfulOperations": len(covered), "expectedOperations": len(expected),
               "validationErrors": errors, "missing": [f"{method.upper()} {path}" for method, path in sorted(missing)],
               "checked": [{"method": method.upper(), "path": path, "status": status}
                           for method, path, status in sorted(seen)]}
    report.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    return bool(errors or missing or not count)


def read(base, route, locale, ssl_context, etag=None):
    headers = {"Accept-Language": locale, "Accept": "application/json"}
    if etag:
        headers["If-None-Match"] = etag
    req = urllib.request.Request(base + route, headers=headers)
    try:
        response = urllib.request.urlopen(req, context=ssl_context, timeout=7)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        body = response.read()
        return response.status, response.headers, json.loads(body) if body else None


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--base")
    parser.add_argument("--certificate")
    parser.add_argument("--audit-report", type=Path)
    args = parser.parse_args()
    if args.audit_report:
        raise SystemExit(audit(args.audit_report))
    for example, path, status in (
        ("capabilities", "/capabilities", 200),
        ("article-ru", "/help/articles/{key}", 200),
        ("not-found", "/news/{slug}", 404),
    ):
        check(json.loads((ROOT / "examples" / f"{example}.json").read_text(encoding="utf-8")), path, status)
        print(f"example {example} valid")
    if not args.base:
        return
    context = ssl.create_default_context(cafile=args.certificate)
    base = args.base.rstrip("/") + "/api/v1"
    for locale in ("ru", "en"):
        for route, path, expected in (
            ("/capabilities", "/capabilities", 200),
            ("/help/manifest", "/help/manifest", 200),
            ("/help/articles/road-route", "/help/articles/{key}", 200),
            ("/help/search?q=road-route", "/help/search", 200),
            ("/news?category=announcements", "/news", 200),
            ("/news/help-on-staging", "/news/{slug}", 200),
            ("/news/no-such-publication", "/news/{slug}", 404),
        ):
            status, headers, body = read(base, route, locale, context)
            assert status == expected, (route, status, expected)
            check(body, path, status)
            if status == 200:
                assert headers["ETag"] and headers["Content-Language"] == locale
                assert "public" in headers["Cache-Control"]
                assert read(base, route, locale, context, headers["ETag"])[0] == 304
            else:
                assert "no-store" in headers["Cache-Control"]
            print(f"{locale} {route} {status} valid")


if __name__ == "__main__":
    main()
