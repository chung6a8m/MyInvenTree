"""Owning-task capture: actual pinned upstream HTTP + independent SQL state.
Uncertain outcomes require review; no canonical fixture promotion or replay.
"""
from contextlib import closing
from datetime import datetime, timezone
from hashlib import sha256
import importlib.util
import json
import os
from pathlib import Path
import re
import sqlite3
from urllib.parse import urlencode

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("task11", ROOT / "scripts/capture-task11-category.py")
t11 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(t11)
p2 = t11.p2
check = p2.require
PART = "/api/part/"
MISSING = 2147483647
FIELDS = ("id", "name", "description", "IPN", "revision", "units", "keywords", "link",
          "category_id", "active", "locked", "assembly", "component", "purchaseable",
          "salable", "testable", "trackable", "virtual", "consumable", "is_template",
          "default_expiry", "minimum_stock", "maximum_stock", "variant_of_id", "revision_of_id")
TREE = {"lft", "rght", "tree_id", "level"}
QUERY = {"context", "search", "ordering", "limit", "offset", "category", "cascade", "active",
         "locked", "purchaseable", "has_ipn", "has_units", "IPN", "category_detail", "path_detail",
         "parameters", "pricing", "tags", "exclude_id", "assembly", "is_template"}

def detail(pk):
    check(type(pk) is int and 0 < pk <= 9007199254740991, "part-id")
    return PART + str(pk) + "/"

def query(path, **params):
    check(set(params) <= QUERY, "query-key")
    return path + ("?" + urlencode(params) if params else "")

def digest(value):
    return sha256(json.dumps(value, sort_keys=True, ensure_ascii=True, allow_nan=False,
        default=lambda v: {"bytes_sha256": sha256(v).hexdigest()} if isinstance(v, bytes) else None).encode()).hexdigest()

def snapshot():
    path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    check(path.parent == Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(), "isolated-db")
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True, timeout=10)) as db:
        db.row_factory = sqlite3.Row
        db.execute("BEGIN")
        parts = {}
        for row in db.execute("SELECT * FROM part_part ORDER BY id"):
            raw = dict(row)
            check(set(FIELDS) <= set(raw), "part-columns")
            # Only MPTT physical coordinate changes excluded; all business columns hashed.
            parts[raw["id"]] = {"hash": digest({k: v for k, v in raw.items() if k not in TREE}),
                                "fields": {k: raw[k] for k in FIELDS}}
        other = {}
        for key, table in {**p2.TABLES, "categories": "part_partcategory"}.items():
            if key != "parts":
                rows = [dict(row) for row in db.execute("SELECT * FROM " + table + " ORDER BY id")]
                other[key] = {"count": len(rows), "sha256": digest(rows)}
    return {"parts": parts, "other": other}

def changes(a, b):
    return {key for key in set(a) | set(b) if a.get(key) != b.get(key)}

def verify_state(before, after, operation, status, pk=None, effects=()):
    if status >= 400 or operation == "read":
        check(before == after, "unexpected-domain-change")
        return
    a, b = before["parts"], after["parts"]
    check(type(pk) is int and pk > 0 and changes(a, b) <= {pk}, "unrelated-part-change")
    if operation == "create":
        check(pk not in a and set(b) == set(a) | {pk}, "create-state")
    elif operation == "update":
        check(pk in a and set(a) == set(b), "update-state")
    elif operation == "delete":
        check(pk in a and set(b) == set(a) - {pk}, "delete-state")
    else:
        check(False, "operation")
    check(changes(before["other"], after["other"]) <= set(effects), "unrelated-domain-change")

def admit(task8, value):
    # Only authored synthetic inputs enter the allowlist, never arbitrary response strings.
    if isinstance(value, str):
        task8.SAFE.update((value, value.strip()))
    elif isinstance(value, dict):
        for v in value.values():
            admit(task8, v)

def run():
    task8 = p2.sanitizer()
    t11.source_literals(task8)
    t11.QUERY_KEYS |= QUERY
    task8.SAFE.update({"T12 root", "T12 child", "T12 structural", "T12 alternate", "T12 baseline",
        "T12 template", "T12-BASE", "T12 root/T12 child", "T12", "A", "B", "pcs", "kg", "mm",
        'Invalid pk "2147483647" - object does not exist.', "0", "1", "1.25", "2.5"})
    core = task8.load_core()
    root = Path(os.environ["RUNNER_TEMP"])
    ids = p2.read_json(root / "task12-ids.json")
    seed = p2.read_json(root / "p2-ids.json")
    settings = p2.read_json(root / "task12-settings.json")
    policy = os.environ["TASK12_IPN_POLICY"]
    check(policy in ("default", "unique") and settings["PART_ALLOW_DUPLICATE_IPN"] is (policy == "default"), "policy")
    check(set(ids) == {"root", "child", "structural", "alternate", "baseline", "template"}, "seed-keys")
    check(all(type(v) is int and 0 < v <= 9007199254740991 for v in ids.values()), "seed-values")
    output = ROOT / ".upstream/task12-part-candidates"
    output.mkdir(parents=True, exist_ok=False, mode=0o700)
    actors = {a: core.client() for a in ("superuser", "editor", "readonly", "restricted", "anonymous", "revoked")}
    for actor in ("superuser", "editor", "readonly", "restricted"):
        task8.login(core, actors[actor], "p2-" + ("admin" if actor == "superuser" else actor))
    stale = core.client()
    task8.login(core, stale, "p2-admin")
    actors["revoked"].cookies.update(stale.cookies)
    logout, _ = core.exchange(stale, "DELETE", core.SESSION)
    check(logout.status_code == 401 and core.auth_state(logout, False), "logout")
    replay, _ = core.exchange(actors["revoked"], "GET", core.SESSION)
    check(replay.status_code == 401 and core.auth_state(replay, False), "revoked")
    hashes, failures = {}, []
    def observe(cid, method, route, body=None, *, actor="superuser", expected=(200,),
                operation="read", pk=None, effects=(), csrf=True):
        cid = "t12-" + cid
        check(re.fullmatch(r"t12-[a-z0-9-]+", cid) and cid not in hashes, "case-id")
        admit(task8, body)
        before = snapshot()
        client = actors[actor]
        token = client.cookies.get("csrftoken")
        headers = {"X-CSRFToken": token} if token else {}
        if not csrf:
            headers["X-CSRFToken"] = "invalid"
        response = client.request(method, core.BASE + route, json=body, headers=headers,
                                  timeout=30, allow_redirects=False)
        after = snapshot()
        check(len(response.content) <= 2_000_000, "response-bound")
        try:
            raw = response.json()
        except ValueError:
            raw = None
            kind = "non-json" if response.content else "empty"
            payload = task8.REDACTED if response.content else None
        else:
            kind = "json"
            t11.add_paging_links(task8, raw, route, core.BASE)
            payload = task8.scrub(raw)
        allow = [v.strip() for v in response.headers.get("Allow", "").split(",") if v.strip()]
        check(set(allow) <= p2.METHODS, "allow")
        if operation == "create" and response.status_code == 201:
            pk = raw.get("pk") if isinstance(raw, dict) else None
        code = "pass"
        try:
            check(response.status_code in expected, "unexpected-status")
            if method in p2.UNSAFE and actor not in ("anonymous", "revoked"):
                check("X-CSRFToken" in response.request.headers, "missing-csrf")
            verify_state(before, after, operation, response.status_code, pk, effects)
            if operation in ("create", "update") and response.status_code in (200, 201):
                row = after["parts"][pk]["fields"]
                for field in ("name", "description", "IPN", "category"):
                    if field in (body or {}):
                        value = body[field]
                        if isinstance(value, str):
                            value = value.strip()
                        check(row["category_id" if field == "category" else field] == value, "persisted-" + field.lower())
        except p2.CaptureError as exc:
            code = p2.failure_code(exc)
            failures.append(cid)
        record = {"id": cid, "upstream_sha": p2.PIN, "head_sha": os.environ["GITHUB_SHA"],
            "source": "github-actions-" + os.environ["GITHUB_RUN_ID"],
            "captured_at": datetime.now(timezone.utc).isoformat(), "review_status": "Pending review",
            "policy": policy, "settings": settings,
            "request": {"actor": actor, "method": method, "path": route, "body": body,
                "csrf_mode": "valid" if csrf else "invalid",
                "csrf_header_present": "X-CSRFToken" in response.request.headers},
            "response": {"status": response.status_code, "kind": kind, "body": payload, "allow": allow,
                "content_type": task8.scrub(response.headers.get("Content-Type", "").split(";")[0]),
                "redirect_present": "Location" in response.headers},
            "state": {"before_sha256": digest(before), "after_sha256": digest(after),
                "part_deltas": [{"pk": i, "before": task8.scrub(before["parts"].get(i)),
                    "after": task8.scrub(after["parts"].get(i))} for i in sorted(changes(before["parts"], after["parts"]))],
                "other_before": before["other"], "other_after": after["other"]}, "check": code}
        secrets = [core.PASSWORD, *[c.value for cl in (*actors.values(), stale) for c in cl.cookies]]
        path = output / (cid + ".json")
        with path.open("x", encoding="utf-8") as stream:
            stream.write(p2.safe_serialization(record, secrets))
        hashes[cid] = sha256(path.read_bytes()).hexdigest()
        print(cid + ": HTTP " + str(response.status_code) + "; " + code, flush=True)
        return response.status_code, raw

    for cid, route in (
        ("list", PART), ("search-page", query(PART, search="T12", ordering="-name", limit=2, offset=1)),
        ("category", query(PART, category=ids["root"], cascade="false")),
        ("cascade", query(PART, category=ids["root"], cascade="true")),
        ("uncategorized", query(PART, category="null", cascade="false")),
        ("null-cascade", query(PART, category="null", cascade="true")),
        ("missing-category", query(PART, category=MISSING, cascade="true")),
        ("ipn-filter", query(PART, IPN="t12-base")), ("has-ipn", query(PART, has_ipn="true")),
        ("has-units", query(PART, has_units="true")),
        ("flags", query(PART, active="true", purchaseable="true", locked="false")),
        ("order-pk", query(PART, ordering="-id", limit=1)),
        ("order-unknown", query(PART, ordering="unknown")),
        ("expand", query(detail(ids["baseline"]), category_detail="true", path_detail="true", pricing="false")),
    ):
        observe(cid, "GET", route)
    for actor in actors:
        ok = (200,) if actor in ("superuser", "editor", "readonly") else (401, 403, 404)
        for cid, method, route in (
            ("list", "GET", PART), ("detail", "GET", detail(ids["baseline"])),
            ("collection-options", "OPTIONS", query(PART, context="true")),
            ("detail-options", "OPTIONS", query(detail(ids["baseline"]), context="true")),
            ("missing-detail", "GET", detail(MISSING))):
            observe(actor + "-" + cid, method, route, actor=actor,
                    expected=(404,) if cid == "missing-detail" and ok == (200,) else ok)
    observe("collection-head", "HEAD", PART)
    observe("detail-head", "HEAD", detail(ids["baseline"]))
    for actor in ("readonly", "restricted", "anonymous", "revoked"):
        status = (403,) if actor in ("readonly", "restricted") else (401, 403)
        observe(actor + "-create", "POST", PART, {"name": "T12 denied"}, actor=actor, expected=status)
        observe(actor + "-patch", "PATCH", detail(ids["baseline"]), {"name": "T12 denied"}, actor=actor, expected=status)
        observe(actor + "-delete", "DELETE", detail(ids["baseline"]), actor=actor, expected=status)
    observe("invalid-csrf", "PATCH", detail(ids["baseline"]), {"name": "T12 denied"}, expected=(403,), csrf=False)

    def create(cid, body, expected=(201,), effects=()):
        return observe(cid, "POST", PART, body, expected=expected, operation="create", actor="editor", effects=effects)
    def patch(cid, pk, body, expected=(200,), method="PATCH"):
        return observe(cid, method, detail(pk), body, actor="editor", expected=expected, operation="update", pk=pk)
    def delete(cid, pk, expected):
        return observe(cid, "DELETE", detail(pk), actor="editor", expected=expected, operation="delete", pk=pk)
    for cid, body, status in (
        ("missing-name", {}, (400,)), ("blank-name", {"name": ""}, (400,)),
        ("null-name", {"name": None}, (400,)), ("long-name", {"name": "x" * 101}, (400,)),
        ("null-description", {"name": "T12 null description", "description": None}, (400,)),
        ("null-ipn", {"name": "T12 null IPN", "IPN": None}, (400,)),
        ("null-revision", {"name": "T12 null revision", "revision": None}, (201, 400)),
        ("null-units", {"name": "T12 null units", "units": None}, (201, 400)),
        ("invalid-category", {"name": "T12 invalid category", "category": MISSING}, (400,)),
        ("structural-category", {"name": "T12 structural part", "category": ids["structural"]}, (400,)),
        ("invalid-url", {"name": "T12 invalid URL", "link": "not a url"}, (400,)),
        ("invalid-flag", {"name": "T12 invalid flag", "active": "not boolean"}, (400,)),
        ("invalid-expiry", {"name": "T12 invalid expiry", "default_expiry": -1}, (400,)),
        ("invalid-minimum", {"name": "T12 invalid minimum", "minimum_stock": "-1"}, (201, 400)),
        ("tuple-duplicate", {"name": "T12 baseline", "IPN": "T12-BASE", "revision": "A"}, (400,)),
        ("tuple-case", {"name": "t12 baseline", "IPN": "T12-BASE", "revision": "A"}, (201, 400)),
        ("ipn-duplicate", {"name": "T12 different name", "IPN": "T12-BASE"}, (201,) if policy == "default" else (400,)),
        ("ipn-case", {"name": "T12 lower IPN", "IPN": "t12-base"}, (201,) if policy == "default" else (400,)),
        ("ipn-trim", {"name": "T12 trim IPN", "IPN": " T12-BASE "}, (201,) if policy == "default" else (400,)),
        ("blank-first", {"name": "T12 blank tuple", "IPN": "", "revision": ""}, (201,)),
        ("blank-repeat", {"name": "T12 blank tuple", "IPN": "", "revision": ""}, (400,)),
        ("null-first", {"name": "T12 null tuple", "IPN": "", "revision": None}, (201, 400)),
        ("null-repeat", {"name": "T12 null tuple", "IPN": "", "revision": None}, (201, 400)),
    ):
        create(cid, {"copy_category_parameters": False, **body}, status)
    status, raw = create("lifecycle-create", {"name": "T12 lifecycle", "IPN": "T12-LIFE",
        "revision": "A", "description": "T12 synthetic", "units": "pcs", "keywords": "T12 keywords",
        "link": "https://example.invalid/t12", "category": ids["child"], "copy_category_parameters": False,
        "assembly": True, "component": False, "purchaseable": True, "salable": True, "testable": True,
        "trackable": True, "virtual": False, "consumable": False, "is_template": False})
    check(status == 201 and isinstance(raw, dict) and type(raw.get("pk")) is int, "lifecycle-prerequisite")
    pk = raw["pk"]
    observe("lifecycle-detail", "GET", query(detail(pk), category_detail="true", path_detail="true"), actor="editor")
    patch("lifecycle-edit", pk, {"name": "T12 renamed", "description": "T12 edited", "revision": "B", "units": "kg", "IPN": "T12-EDIT"})
    patch("lifecycle-put", pk, {"name": "T12 renamed", "description": "T12 edited", "IPN": "T12-EDIT", "revision": "B", "units": "mm"}, method="PUT")
    patch("lifecycle-null-category", pk, {"category": None})
    patch("lifecycle-move", pk, {"category": ids["alternate"]})
    patch("lifecycle-invalid-category", pk, {"category": MISSING}, (400,))
    patch("lifecycle-structural", pk, {"category": ids["structural"]}, (400,))
    patch("lifecycle-thresholds", pk, {"minimum_stock": "1.25", "maximum_stock": "2.5", "default_expiry": 2})
    patch("lifecycle-null-optional", pk, {"revision": None, "keywords": None, "units": None, "link": None}, (200, 400))
    observe("lifecycle-search", "GET", query(PART, search="T12 renamed", ordering="name", limit=5), actor="editor")
    delete("lifecycle-active-delete", pk, (400,))
    patch("lifecycle-lock", pk, {"locked": True})
    patch("lifecycle-locked-edit", pk, {"description": "T12 locked edit"}, (200, 400, 403))
    delete("lifecycle-locked-delete", pk, (400,))
    patch("lifecycle-unlock", pk, {"locked": False})
    patch("lifecycle-inactive", pk, {"active": False})
    delete("lifecycle-delete", pk, (204,))
    observe("lifecycle-deleted-detail", "GET", detail(pk), actor="editor", expected=(404,))
    # Upstream-only probes. Target must not reproduce deferred cross-module effects.
    for cid, fields, effects in (
        ("copy-category-omitted", {"category": seed["category"]}, ("parameters",)),
        ("copy-category-false", {"category": seed["category"], "copy_category_parameters": False}, ()),
        ("copy-category-true", {"category": seed["category"], "copy_category_parameters": True}, ("parameters",)),
        ("initial-stock-zero", {"initial_stock": {"quantity": "0"}}, ()),
        ("initial-stock-positive", {"initial_stock": {"quantity": "1.25"}}, ("stock",)),
        ("initial-supplier", {"initial_supplier": {"supplier": seed["company"], "sku": "T12-SKU",
                             "manufacturer": seed["company"], "mpn": "T12-MPN"}}, ("manufacturers", "suppliers")),
        ("duplicate", {"duplicate": {"original": seed["part"], "copy_parameters": True,
                       "copy_image": False, "copy_bom": False, "copy_notes": False, "copy_tests": False}}, ("parameters",)),
        ("variant", {"variant_of": ids["template"]}, ()),
        ("revision-of", {"revision_of": ids["baseline"], "revision": "B"}, ()),
        ("image-missing", {"existing_image": "t12-nonexistent.png"}, ()),
        ("responsible-missing", {"responsible": MISSING}, ()),
        ("default-location-missing", {"default_location": MISSING}, ()),
        ("readonly-pk", {"pk": MISSING}, ()),
    ):
        create(cid, {"name": "T12 " + cid, **({"copy_category_parameters": False} if cid != "copy-category-omitted" else {}),
                     **fields}, (201, 400), effects)
    check(hashes and {p.name for p in output.iterdir()} == {cid + ".json" for cid in hashes}, "candidate-set")
    manifest = json.loads((ROOT / "docs/compatibility/task12-part-status-manifest.json").read_text(encoding="utf-8"))
    check(manifest["upstream_sha"] == p2.PIN and len(manifest["cases"]) == 114, "frozen-manifest")
    check(set(hashes) == set(manifest["cases"]), "frozen-case-set")
    for cid in hashes:
        candidate = json.loads((output / (cid + ".json")).read_bytes())
        check(candidate["response"]["status"] == manifest["cases"][cid][policy], "frozen-status-" + cid)
    for cid, expected_hash in hashes.items():
        check(sha256((output / (cid + ".json")).read_bytes()).hexdigest() == expected_hash, "candidate-digest")
    (output.parent / "task12-part-digest.json").write_text(json.dumps({"upstream_sha": p2.PIN,
        "head_sha": os.environ["GITHUB_SHA"], "policy": policy, "count": len(hashes),
        "review_status": "Pending review", "sha256": hashes, "failures": failures}, sort_keys=True, indent=2) + "\n")
    check(not failures, "hypothesis-or-state-mismatch")
    print("Task 12: " + str(len(hashes)) + " candidates; review required.", flush=True)

if __name__ == "__main__":
    try:
        run()
    except Exception as exc:
        print("Task 12 diagnostic: " + p2.failure_code(exc), flush=True)
        raise SystemExit("Task 12 capture incomplete; no raw payloads printed.")
