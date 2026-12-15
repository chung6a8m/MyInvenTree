"""Task 9 bounded public-contract projection, shared by both live hosts.

Never persist full settings, status response, headers, cookie values, user
identities, HTML, redirects or arbitrary strings. The manifest defines the
only selected public setting/status keys and read-only HTTP probes.
"""
import hashlib
import json
from pathlib import Path
import sys

MANIFEST = json.loads(Path(__file__).with_name("task9-public-contract.json").read_text(encoding="utf-8"))
SAFE_TYPES = {"boolean", "string", "integer", "float", "decimal", "choice"}
SAFE_MEDIA = {"application/json", "text/html", "text/plain", "application/xml",
              "application/x-www-form-urlencoded", "multipart/form-data", "application/octet-stream", ""}
SAFE_METHODS = {"GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE"}

def digest(value):
    raw = json.dumps(value, ensure_ascii=True, sort_keys=True, separators=(",", ":"), allow_nan=False)
    return hashlib.sha256(raw.encode("utf-8")).hexdigest()

def public_scalar(value):
    # Exact JSON type retained. No arbitrary string escapes the projection.
    if value is None or type(value) is bool:
        return value
    if type(value) is str and value in ("true", "false", "True", "False"):
        return value
    if type(value) is int and -1000000 <= value <= 1000000:
        return value
    return {"sha256": digest(value)}

def project_settings(rows, keys):
    if not isinstance(rows, list):
        raise ValueError("settings-not-list")
    result = {}
    for key in keys:
        matches = [row for row in rows if isinstance(row, dict) and row.get("key") == key]
        if len(matches) != 1:
            raise ValueError("missing-or-duplicate-selected-setting")
        row = matches[0]
        # Values are selected from an explicit public key allowlist; arbitrary
        # strings (including instance name and format templates) remain hashed.
        kind = row.get("type")
        choices = row.get("choices") or []
        if not isinstance(choices, list):
            raise ValueError("unexpected-choice-shape")
        result[key] = {
            "value": public_scalar(row["value"]),
            "type": kind if isinstance(kind, str) and kind in SAFE_TYPES else {"sha256": digest(kind)},
            "read_only": public_scalar(row.get("read_only")),
            "choices_count": len(choices),
            "choices_sha256": digest(choices),
        }
    return result

def project_status(payload):
    if set(payload) != set(MANIFEST["statuses"]):
        raise ValueError("status-class-inventory")
    result = {}
    for group, names in MANIFEST["statuses"].items():
        item = payload[group]
        values = item["values"]
        if set(values) != set(names):
            raise ValueError("status-code-inventory")
        result[group] = {
            "class_sha256": digest(item.get("status_class")),
            "values": {name: {
                "key": public_scalar(values[name]["key"]),
                "name_sha256": digest(values[name].get("name")),
                "label_sha256": digest(values[name].get("label")),
                "color_sha256": digest(values[name].get("color")),
            } for name in names}
        }
    return result

def project_http(rows):
    result = {}
    for probe in MANIFEST["probes"]:
        matches = [row for row in rows if row.get("id") == probe["id"]]
        if len(matches) != 1:
            raise ValueError("missing-or-duplicate-probe")
        row = matches[0]
        status = row["status"]
        if type(status) is not int or not 100 <= status < 500:
            raise ValueError("unexpected-http-status")
        media = row.get("content_type", "").split(";")[0].strip().lower()
        allow = sorted({method.strip().upper() for method in row.get("allow", "").split(",") if method.strip()})
        if not set(allow) <= SAFE_METHODS:
            raise ValueError("unexpected-allow")
        if type(row["redirect"]) is not bool or type(row["empty"]) is not bool:
            raise ValueError("invalid-http-flag")
        result[probe["id"]] = {"status": status, "content_type": media if media in SAFE_MEDIA else "other",
                               "allow": allow, "redirect": row["redirect"], "empty": row["empty"]}
        required = probe.get("required")
        if required and (status != 200 or row["redirect"] or
                         (required == "json" and media != "application/json") or
                         (required == "empty" and not row["empty"])):
            raise ValueError("required-browser-contract-" + probe["id"])
    return result

def project(payload):
    return {
        "schema_version": MANIFEST["schema_version"],
        "upstream_sha": MANIFEST["upstream_sha"],
        "settings": {kind: project_settings(payload["settings"][kind], keys)
                     for kind, keys in MANIFEST["settings"].items()},
        "statuses": project_status(payload["statuses"]),
        "http": project_http(payload["http"])
    }

def main():
    mode = sys.argv[1:]
    if mode == ["cases"]:
        print(json.dumps(MANIFEST["probes"]))
    elif mode == ["project"]:
        print(json.dumps(project(json.load(sys.stdin)), sort_keys=True, indent=2, allow_nan=False))
    else:
        raise ValueError("invalid-mode")

if __name__ == "__main__":
    try:
        main()
    except Exception:
        # Never print a raw payload, exception repr or arbitrary header.
        raise SystemExit("Task 9 public contract projection incomplete (inventory, shape or required HTTP check failed).")
