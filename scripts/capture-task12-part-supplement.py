"""Supplemental Task 12 owning-task probes, default profile only.
Runs after the frozen 114-case capture against the same disposable oracle.
Only selected setting values, synthetic request fields, scrubbed responses,
and independent business-state hashes are exported. No raw HTTP logs.
"""
from datetime import datetime, timezone
from hashlib import sha256
import importlib.util
import json
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("t12", ROOT / "scripts/capture-task12-part.py")
t12 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(t12)
p2 = t12.p2
check = p2.require
PART = t12.PART

def run():
    check(os.environ["TASK12_IPN_POLICY"] == "default", "default-only")
    task8 = p2.sanitizer()
    t12.t11.source_literals(task8)
    core = task8.load_core()
    admin, editor = core.client(), core.client()
    task8.login(core, admin, "p2-admin")
    task8.login(core, editor, "p2-editor")
    output = ROOT / ".upstream/task12-part-supplement"
    output.mkdir(parents=True, exist_ok=False, mode=0o700)
    settings = ("PART_ALLOW_EDIT_IPN", "PART_IPN_REGEX", "PART_ENABLE_REVISION", "PART_ENABLE_LOCKING")
    initial = {}
    hashes = {}

    def request(client, method, route, body=None):
        csrf = client.cookies.get("csrftoken")
        check(bool(csrf), "csrf")
        return client.request(method, core.BASE + route, json=body, headers={"X-CSRFToken": csrf},
                              timeout=30, allow_redirects=False)

    def change(key, value):
        check(key in settings, "setting-allowlist")
        route = "/api/settings/global/" + key + "/"
        before = t12.snapshot()
        response = request(admin, "PATCH", route, {"value": value})
        check(response.status_code == 200, "setting-write")
        readback = request(admin, "GET", route)
        check(readback.status_code == 200, "setting-read")
        actual = readback.json()["value"]
        if isinstance(value, bool):
            check(str(actual).lower() == str(value).lower(), "setting-value")
        else:
            check(actual == value, "setting-value")
        check(t12.snapshot() == before, "setting-domain-side-effect")

    def observe(cid, method, body=None, pk=None, expected=(200, 400)):
        check(cid not in hashes, "duplicate-case")
        route = PART if pk is None else t12.detail(pk)
        t12.admit(task8, body)
        before = t12.snapshot()
        response = request(editor, method, route, body)
        check(response.status_code in expected, "unexpected-status-" + cid)
        after = t12.snapshot()
        raw = response.json() if response.content else None
        operation = "create" if method == "POST" else "delete" if method == "DELETE" else "update"
        changed_pk = raw.get("pk") if operation == "create" and response.status_code == 201 else pk
        t12.verify_state(before, after, operation, response.status_code, changed_pk)
        record = {"id": cid, "upstream_sha": p2.PIN, "head_sha": os.environ["GITHUB_SHA"],
                  "source": "github-actions-" + os.environ["GITHUB_RUN_ID"],
                  "captured_at": datetime.now(timezone.utc).isoformat(),
                  "request": {"method": method, "path": route, "body": body},
                  "response": {"status": response.status_code, "body": task8.scrub(raw)},
                  "state": {"before_sha256": t12.digest(before), "after_sha256": t12.digest(after),
                    "part_deltas": [{"pk": i, "before": task8.scrub(before["parts"].get(i)),
                                     "after": task8.scrub(after["parts"].get(i))}
                                    for i in sorted(t12.changes(before["parts"], after["parts"]))]}}
        path = output / (cid + ".json")
        secrets = [core.PASSWORD, *[c.value for cl in (admin, editor) for c in cl.cookies]]
        with path.open("x", encoding="utf-8") as stream:
            stream.write(p2.safe_serialization(record, secrets))
        hashes[cid] = sha256(path.read_bytes()).hexdigest()
        print(cid + ": HTTP " + str(response.status_code), flush=True)
        return response.status_code, changed_pk

    def create(cid, fields, expected=(201, 400)):
        return observe(cid, "POST", {"name": "T12S " + cid, "copy_category_parameters": False, **fields},
                       expected=expected)

    for key in settings:
        response = request(admin, "GET", "/api/settings/global/" + key + "/")
        check(response.status_code == 200, "initial-setting")
        initial[key] = response.json()["value"]
    try:
        units = ("piece", "each", "ea", "pcs", "dozen", "dz", "m", "cm", "mm", "kg", "g", "mg",
                 "L", "mL", "s", "A", "V", "ohm", "R", "F", "Hz", "W", "kOhm", "µF", "m/s", "kg/m^3",
                 "not_a_real_t12_unit", "x"*21)
        for i, unit in enumerate(units):
            create("unit-%02d" % i, {"units": unit})
        create("invalid-max", {"maximum_stock": "-1"}, (400,))
        create("overprecision", {"minimum_stock": "0.0000001"}, (201, 400))
        create("overrange", {"maximum_stock": "10000000000000"}, (400,))
        create("long-ipn", {"IPN": "x"*101}, (400,))
        create("long-revision", {"revision": "x"*101}, (400,))
        create("long-keywords", {"keywords": "x"*251}, (400,))
        create("long-description", {"description": "x"*251}, (400,))
        create("null-keywords-link", {"keywords": None, "link": None}, (201,))
        create("url-no-scheme", {"link": "example.invalid/t12"})
        create("url-ftp", {"link": "ftp://example.invalid/t12"})
        status, pk = create("settings-baseline", {"IPN": "T12S-001", "revision": "A"}, (201,))
        check(status == 201 and pk, "baseline")
        observe("put-omitted-name", "PUT", {"description": "T12S changed"}, pk)
        change("PART_ALLOW_EDIT_IPN", False)
        observe("edit-ipn-disabled", "PATCH", {"IPN": "T12S-002"}, pk)
        change("PART_ALLOW_EDIT_IPN", initial["PART_ALLOW_EDIT_IPN"])
        change("PART_IPN_REGEX", "^T12S-[0-9]+$")
        create("regex-valid", {"IPN": "T12S-003"}, (201,))
        create("regex-invalid", {"IPN": "BAD"}, (400,))
        create("regex-blank", {"IPN": ""}, (400,))
        observe("regex-invalid-edit", "PATCH", {"IPN": "BAD"}, pk, (400,))
        change("PART_IPN_REGEX", initial["PART_IPN_REGEX"])
        change("PART_ENABLE_REVISION", False)
        create("revision-disabled-create", {"revision": "C"})
        observe("revision-disabled-edit", "PATCH", {"revision": "B"}, pk)
        change("PART_ENABLE_REVISION", initial["PART_ENABLE_REVISION"])
        observe("set-locked", "PATCH", {"locked": True}, pk, (200,))
        observe("set-inactive", "PATCH", {"active": False}, pk, (200,))
        observe("locked-delete-enabled", "DELETE", pk=pk, expected=(400,))
        change("PART_ENABLE_LOCKING", False)
        observe("locked-delete-disabled", "DELETE", pk=pk, expected=(204,))
        create("locking-disabled-create", {"locked": True})
    finally:
        for key in settings:
            change(key, initial[key])
    check(len(hashes) == 53, "supplement-case-count")
    check({p.name for p in output.iterdir()} == {cid + ".json" for cid in hashes}, "supplement-file-set")
    for cid, value in hashes.items():
        check(sha256((output / (cid + ".json")).read_bytes()).hexdigest() == value, "supplement-hash")
    (output.parent / "task12-part-supplement-digest.json").write_text(json.dumps(
        {"upstream_sha": p2.PIN, "head_sha": os.environ["GITHUB_SHA"], "count": len(hashes), "sha256": hashes,
         "review_status": "Pending review"}, sort_keys=True, indent=2) + "\n", encoding="utf-8")
    print("Task 12 supplemental capture: " + str(len(hashes)) + " observations.", flush=True)

if __name__ == "__main__":
    try:
        run()
    except Exception as exc:
        print("Task 12 supplement diagnostic: " + p2.failure_code(exc), flush=True)
        raise SystemExit("Task 12 supplement incomplete; no raw payloads printed.")
