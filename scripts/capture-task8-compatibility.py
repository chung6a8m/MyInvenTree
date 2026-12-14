"""Live Task 8 observations. Run only on synthetic pinned CI data.

No raw request/response bodies, cookies or credentials are written. These
are deliberately conservative review candidates, not P0 fixtures or an
automatic source of production settings/metadata. Unknown text is redacted.
"""
from datetime import datetime, timezone
import importlib.util
import json
import os
from pathlib import Path
import re
import sqlite3
import subprocess
import sys
from contextlib import closing

ROOT = Path(__file__).resolve().parents[1]
PIN = "0a803ef22a736a479439a73d4776ed26abb59924"
REDACTED = "[REDACTED]"
KEY = re.compile(r"^[A-Za-z_][A-Za-z0-9_.-]{0,79}$")
SETTING = re.compile(r"^[A-Z][A-Z0-9_]{0,63}$")
SENSITIVE = re.compile(r"(password|secret|token|credential|cookie|authorization|apikey|privatekey|csrf|sessionid|sessionkey)", re.I)
SAFE = {"", "P0 synthetic part", "P0 contract capture", "p0-admin", "p0-restricted",
        "Authentication credentials were not provided.",
        "You do not have permission to perform this action.", "Not found.",
        "application/json", "text/html", "application/x-www-form-urlencoded",
        "multipart/form-data", "GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE",
        "inventreelabelmachine", "00000000-0000-4000-8000-000000000001",
        "00000000-0000-4000-8000-000000000002", "unknown-field", "unknown-action"}

def known_text(value):
    if isinstance(value, str):
        if not SENSITIVE.search(value) and len(value) <= 500:
            SAFE.add(value)
    elif isinstance(value, list):
        for item in value:
            known_text(item)
    elif isinstance(value, dict):
        for item in value.values():
            known_text(item)

def load_safe_text():
    # The original reviewed captures authorize only *text literals* in the
    # sanitizer. They never provide a response body or replace live HTTP.
    for path in (ROOT / "tests/Compatibility/Fixtures").glob("*/*.json"):
        item = json.loads(path.read_text(encoding="utf-8"))
        if item["case_id"].startswith("part-form") or item["case_id"] == "auth-bootstrap-01":
            known_text(item["expected"]["body"])
            if "comparison" in item:
                known_text(item["comparison"]["expected"]["body"])

def scrub(value, *, settings=False, field=""):
    if isinstance(value, dict):
        result = {}
        for index, (key, item) in enumerate(value.items()):
            # Arbitrary keys can also contain secret data. Keep conventional
            # schema names, not arbitrary UUIDs/URLs/opaque identifiers.
            name = key if KEY.fullmatch(key) else f"_redacted_key_{index}"
            if name in result:
                raise ValueError("Redacted key collision")
            if SENSITIVE.search(re.sub(r"[^A-Za-z0-9]", "", key)):
                result[name] = REDACTED
            elif settings and key in ("value", "default"):
                # Never export raw setting values, including numeric secrets.
                result[name] = None if item is None else REDACTED
            else:
                result[name] = scrub(item, settings=settings, field=key)
        return result
    if isinstance(value, list):
        return [scrub(item, settings=settings, field=field) for item in value]
    if isinstance(value, str):
        if settings and field == "key" and SETTING.fullmatch(value):
            return value
        return value if value in SAFE else REDACTED
    if value is None or isinstance(value, (int, float, bool)):
        return value
    raise ValueError("Unexpected JSON type")

def load_core():
    spec = importlib.util.spec_from_file_location("capture_core", ROOT / "scripts/capture-p0-http.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module

def require(condition, case):
    if not condition:
        raise RuntimeError("Unexpected upstream outcome: " + case)

def observe(core, case, client, role, method, route, body=None, *, expected=None):
    # Reuse the actual request helper; the unsanitized exchange remains in
    # process memory. Never call its HAR importer or save() here.
    response, _ = core.exchange(client, method, route, body)
    settings = route.startswith("/api/settings/")
    try:
        raw = response.json()
    except ValueError:
        payload = REDACTED if response.content else None
        kind = "non-json" if response.content else "empty"
    else:
        payload = scrub(raw, settings=settings)
        kind = "json"
    allow = response.headers.get("Allow", "")
    allowed = [x.strip() for x in allow.split(",") if x.strip()]
    require(all(x in {"GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE"} for x in allowed), case+"-allow")
    item = {
        "case": case, "review_status": "Pending review",
        "upstream": {"tag": "1.7.6", "sha": PIN},
        "source": "github-actions-" + os.environ["GITHUB_RUN_ID"],
        "captured_at": datetime.now(timezone.utc).isoformat(),
        "request": {"method": method, "path": route, "role": role,
                    "body": scrub(body), "csrf_header_present": "X-CSRFToken" in response.request.headers},
        "response": {"status": response.status_code, "kind": kind, "body": payload,
                     "allow": allowed,
                     "content_type": response.headers.get("Content-Type", "").split(";")[0]
                         if response.headers.get("Content-Type", "").split(";")[0] in SAFE else REDACTED,
                     "redirect_present": "Location" in response.headers},
        "notes": "Synthetic live response, unknown text redacted; all global/user setting values redacted. Review/source audit required before implementation."
    }
    serialized = json.dumps(item, indent=2, ensure_ascii=True, allow_nan=False) + "\n"
    for secret in [core.PASSWORD, *[c.value for c in client.cookies]]:
        if secret and len(secret) >= 16 and secret in serialized:
            raise ValueError("Credential detected")
    output = ROOT / ".upstream/task8-compatibility-candidates"
    output.mkdir(parents=True, exist_ok=True, mode=0o700)
    with (output / (case + ".json")).open("x", encoding="utf-8") as stream:
        stream.write(serialized)
    require(response.status_code < 500, case)
    if expected is not None:
        require(response.status_code == expected, case)
    return response

def login(core, client, name):
    pre, _ = core.exchange(client, "GET", core.SESSION)
    require(pre.status_code == 401 and bool(client.cookies.get("csrftoken")), name+"-prelogin")
    res, _ = core.exchange(client, "POST", core.LOGIN,
                           {"username": name, "password": core.PASSWORD})
    require(res.status_code == 200 and core.auth_state(res, True), name+"-login")

def part_snapshot(core):
    path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    require(path.parent == Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(), "isolated-db")
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True)) as db:
        return db.execute("SELECT * FROM part_part WHERE id = ?", (core.PART,)).fetchone()

def startup(core):
    detail = "/api/part/" + str(core.PART) + "/"
    missing = "/api/part/2147483647/"
    clients = {"anonymous": core.client(), "superuser": core.client(), "restricted": core.client()}
    login(core, clients["superuser"], "p0-admin")
    login(core, clients["restricted"], "p0-restricted")
    routes = [("server", "/api/"), ("global-settings", "/api/settings/global/"),
              ("user-settings", "/api/settings/user/"), ("status", "/api/generic/status/"),
              ("icons", "/api/icons/"), ("auth-config", "/api/auth/v1/config"),
              ("me", "/api/user/me/?roles=true")]
    for role, client in clients.items():
        for name, route in routes:
            # All of these role/route outcomes were observed on round 1.
            expected = 401 if role == "anonymous" and name in (
                "global-settings", "user-settings", "status", "me") else 200
            observe(core, f"{role}-{name}", client, role, "GET", route, expected=expected)
        # Round-1 capture (49367246545) established the public root metadata
        # shape for every actor. Name/description are source-audited from
        # InfoView and DRF 3.18.3; compare raw literals in memory, not logs.
        for suffix, route in (("", "/api/"), ("-context", "/api/?context=True")):
            case = f"{role}-server-options{suffix}"
            root = observe(core, case, client, role, "OPTIONS", route, expected=200)
            expected_metadata = {
                "name": "Info",
                "description": "JSON endpoint for InvenTree server information.\n\nUse to confirm that the server is running, etc.",
                "renders": ["application/json", "text/html"],
                "parses": ["application/json", "application/x-www-form-urlencoded", "multipart/form-data"],
            }
            if suffix:
                expected_metadata["context"] = {}
            require(root.json() == expected_metadata, case + "-metadata-shape")
            require(set(v.strip() for v in root.headers.get("Allow", "").split(","))
                    == {"GET", "HEAD", "OPTIONS"}, case + "-allow")
    admin = clients["superuser"]
    restricted = clients["restricted"]
    anonymous = clients["anonymous"]
    observe(core, "part-detail-get", admin, "superuser", "GET", detail, expected=200)
    observe(core, "part-detail-head", admin, "superuser", "HEAD", detail, expected=200)
    observe(core, "part-detail-no-slash", admin, "superuser", "GET", detail.rstrip("/"), expected=404)
    observe(core, "part-missing-get", admin, "superuser", "GET", missing, expected=404)
    before = part_snapshot(core)
    require(before is not None, "part-before")
    for name, route, body in [
        ("collection", "/api/part/", None), ("detail", detail, None),
        ("context", detail + "?context=true", None),
        ("context-capitalized", detail + "?context=True", None),
        ("context-numeric", detail + "?context=1", None),
        ("unknown-field", detail, {"unknown-field": "unknown-field"}),
        ("unknown-action", detail, {"method": "unknown-action"}),
        ("forged-actor", detail, {"actor": "p0-admin", "pk": 2147483647}),
        ("missing-object", missing, None),
    ]:
        result = observe(core, "options-"+name, admin, "superuser", "OPTIONS", route, body, expected=200)
        if name.startswith("context"):
            require("context" in result.json(), "options-"+name+"-context-present")
        if name == "missing-object":
            require("PUT" not in result.json()["actions"], "missing-object-no-put")
    for role, client in [("anonymous", anonymous), ("restricted", restricted)]:
        for name, route in [("collection", "/api/part/"), ("detail", detail)]:
            observe(core, f"{role}-options-{name}", client, role, "OPTIONS", route,
                    expected=401 if role == "anonymous" else 403)
        observe(core, f"{role}-detail-get", client, role, "GET", detail,
                expected=401 if role == "anonymous" else 403)
    require(before == part_snapshot(core), "part-unchanged-after-options")
    # Exact route/body from pinned App.tsx. Only a synthetic trace, not a Part write.
    observe(core, "trace-end", admin, "superuser", "POST", "/api/system-internal/observability/end",
            {"traceid": "00-00000000000000000000000000000001-0000000000000001-01"}, expected=200)
    for role, client in [("superuser", admin), ("restricted", restricted)]:
        observe(core, f"{role}-session-retained", client, role, "GET", core.SESSION, expected=200)

def dependent(core):
    # Same isolated TESTING-mode oracle and actual test drivers as P0; no print POST.
    core.BASE = "http://127.0.0.1:8001"
    client = core.seeded_client("admin")
    template = json.loads((Path(os.environ["RUNNER_TEMP"]) / "p0-dependent.json").read_text())["template"]
    before = part_snapshot(core)
    route = "/api/label/print/"
    context = {"plugin": "inventreelabelmachine", "template": template,
               "items": [core.PART], "machine": "00000000-0000-4000-8000-000000000001"}
    def label(response):
        return str(response.json()["actions"]["POST"]["driver_options"]["child"]["children"]["label"]["default"])
    a = observe(core, "dependent-a", client, "superuser", "OPTIONS", route, context, expected=200)
    b = observe(core, "dependent-b", client, "superuser", "OPTIONS", route,
                {**context, "machine": "00000000-0000-4000-8000-000000000002"}, expected=200)
    require(label(a) == "12" and label(b) == "24", "dependent-default-change")
    observe(core, "dependent-unknown-machine", client, "superuser", "OPTIONS", route,
            {**context, "machine": "00000000-0000-4000-8000-000000000099"}, expected=400)
    observe(core, "dependent-no-machine", client, "superuser", "OPTIONS", route,
            {k: v for k, v in context.items() if k != "machine"}, expected=200)
    observe(core, "dependent-unknown-field", client, "superuser", "OPTIONS", route,
            {**context, "unknown-field": "unknown-field"}, expected=200)
    observe(core, "dependent-anonymous", core.client(), "anonymous", "OPTIONS", route, context)
    require(before is not None and before == part_snapshot(core), "dependent-part-unchanged")

def main():
    try:
        source = ROOT / ".upstream/inventree"
        require(subprocess.check_output(["git", "-C", str(source), "rev-parse", "HEAD"], text=True).strip() == PIN, "pinned-source")
        require(not subprocess.check_output(["git", "-C", str(source), "status", "--porcelain"], text=True).strip(), "clean-source")
        load_safe_text()
        mode = sys.argv[1:]
        require(mode in (["startup"], ["dependent"]), "capture-mode")
        (startup if mode == ["startup"] else dependent)(load_core())
    except Exception as error:
        if isinstance(error, RuntimeError) and str(error).startswith("Unexpected upstream outcome: "):
            print(str(error), flush=True)
        raise SystemExit("Task 8 capture incomplete; only scrubbed candidates retained. No raw payloads printed.")

if __name__ == "__main__":
    main()
