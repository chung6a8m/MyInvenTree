"""Task 14 Company live oracle: pinned InvenTree HTTP plus independent SQL state.

Evidence candidates are sanitized and review-pending; never canonical fixture replay.
Only disposable synthetic upstream databases (INVENTREE_DB_NAME in RUNNER_TEMP).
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
spec = importlib.util.spec_from_file_location("t12", ROOT / "scripts/capture-task12-part.py")
t12 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(t12)
p2, check = t12.p2, t12.check
ROUTE = "/api/company/"
MISSING = 2147483647
QUERY = {"search", "ordering", "limit", "offset", "context", "name", "active",
         "is_supplier", "is_manufacturer", "is_customer", "is_internal",
         "address_detail", "tags", "parameters"}
COMPANY_FIELDS = ("name", "description", "website", "phone", "email", "contact",
                  "link", "active", "is_supplier", "is_manufacturer", "is_customer",
                  "is_internal", "currency", "tax_id")

# Independent, fail-closed inventory for the owning-task capture. A removed or
# renamed observation must be reviewed explicitly rather than silently reducing
# coverage while still producing a successful artifact.
EXPECTED_CASES = (
    frozenset(f"t14-{actor}-{action}"
              for actor in ("superuser", "editor", "readonly", "restricted", "anonymous", "revoked")
              for action in ("list", "detail", "options", "detail-options", "missing"))
    | frozenset(f"t14-filter-{name}" for name in (
        "search", "supplier", "nonsupplier", "manufacturer", "customer", "internal",
        "inactive", "active", "name", "tax", "limit", "bad-order", "bad-flag",
        "address-detail"))
    | frozenset(f"t14-{name}" for name in (
        "head", "detail-head", "linked-delete", "create", "detail-created", "patch",
        "put", "duplicate", "same-name-other-email", "delete",
        "validation-blank-name", "validation-missing-name", "validation-bad-email",
        "validation-bad-website", "validation-bad-contact", "validation-blank-roles",
        "actor-editor-post", "actor-readonly-post", "actor-restricted-post",
        "actor-anonymous-post", "actor-revoked-post", "invalid-csrf", "role-toggle"))
)

def detail(pk):
    check(type(pk) is int and 0 < pk <= 9007199254740991, "company-id")
    return ROUTE + str(pk) + "/"

def query(**params):
    check(set(params) <= QUERY, "company-query")
    return ROUTE + ("?" + urlencode(params) if params else "")

def snapshot():
    path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    check(path.parent == Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(), "isolated-db")
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True, timeout=10)) as db:
        db.row_factory = sqlite3.Row
        db.execute("BEGIN")
        companies = {}
        for record in db.execute("SELECT * FROM company_company ORDER BY id"):
            raw = dict(record)
            check(set(COMPANY_FIELDS) <= set(raw), "company-columns")
            companies[raw["id"]] = {
                "sha256": t12.digest(raw),
                "fields": {k:raw[k] for k in COMPANY_FIELDS}
            }
        other = {}
        for key, table in p2.TABLES.items():
            if key == "companies":
                continue
            rows = [dict(row) for row in db.execute('SELECT * FROM "' + table + '" ORDER BY id')]
            other[key] = t12.digest(rows)
    return {"companies":companies,"other":other}

def changed(before, after):
    return t12.changes(before["companies"], after["companies"])

def check_state(before, after, method, status, pk=None, allowed=()):
    change = changed(before, after)
    other = t12.changes(before["other"], after["other"])
    if method not in p2.UNSAFE or status >= 400:
        check(not change and not other, "unexpected-domain-state-change")
        return
    check(not (other - set(allowed)), "unapproved-cross-module-change")
    check(type(pk) is int and pk > 0 and change <= {pk}, "unrelated-company-row")
    before_ids, after_ids = set(before["companies"]), set(after["companies"])
    if method == "POST":
        check(pk not in before_ids and after_ids == before_ids | {pk}, "create-state")
    elif method == "DELETE":
        check(pk in before_ids and after_ids == before_ids - {pk}, "delete-state")
    else:
        check(pk in before_ids and before_ids == after_ids, "update-state")

def observe_inventory(statuses, hashes):
    check(len(EXPECTED_CASES) == 67, "expected-inventory-definition")
    check(set(statuses) == EXPECTED_CASES and set(hashes) == EXPECTED_CASES,
          "mandatory-case-inventory")
    check(all(type(x) is int and 100 <= x < 600 for x in statuses.values()), "invalid-status")
    check(all(re.fullmatch(r"[0-9a-f]{64}", h) for h in hashes.values()), "invalid-digest")
    return sorted(statuses.items())

def run():
    task8 = p2.sanitizer()
    t12.t11.source_literals(task8)
    t12.t11.QUERY_KEYS |= QUERY
    task8.SAFE.update({
        "T14 synthetic", "T14 supplier", "T14 manufacturer", "T14 customer", "T14 inactive",
        "T14 lifecycle", "T14 changed", "T14 default", "T14 duplicate",
        "T14 different mail", "T14 triple", "T14 role update", "T14 no role",
        "T14 invalid website", "T14 invalid email", "T14 bad contact", "T14 case",
        "T14 tax value", "T14 blocked", "T14 copied", "T14 editor created",
        "T14 missing", "T14 mutation", "T14 actor readonly", "T14 actor restricted",
        "T14 actor anonymous", "T14 actor revoked", "T14 invalid csrf",
        "T14 URL", "supplier@example.invalid", "manufacturer@example.invalid",
        "customer@example.invalid", "inactive@example.invalid", "same@example.invalid",
        "different@example.invalid", "not-an-email", "https://example.invalid/company",
        "javascript:alert(1)", "T14-TAX", "T14", "example.invalid"
    })
    core = task8.load_core()
    ids = p2.read_json(Path(os.environ["RUNNER_TEMP"]) / "task14-ids.json")
    check(set(ids)=={"existing","supplier","manufacturer","customer","inactive"}, "seed-ids")
    check(all(type(pk) is int and pk > 0 for pk in ids.values()), "seed-types")
    folder = ROOT / ".upstream/task14-company-candidates"
    folder.mkdir(parents=True, exist_ok=False, mode=0o700)
    actors = {name:core.client() for name in ("superuser","editor","readonly","restricted","anonymous","revoked")}
    for name in ("superuser","editor","readonly","restricted"):
        task8.login(core, actors[name], "p2-" + ("admin" if name=="superuser" else name))
    stale = core.client()
    task8.login(core, stale, "p2-admin")
    actors["revoked"].cookies.update(stale.cookies)
    logged_out, _ = core.exchange(stale, "DELETE", core.SESSION)
    check(logged_out.status_code == 401 and core.auth_state(logged_out, False), "revocation-logout")
    revoked, _ = core.exchange(actors["revoked"], "GET", core.SESSION)
    check(revoked.status_code == 401 and core.auth_state(revoked, False), "revocation-replay")

    hashes, statuses, error_fields, failures = {}, {}, {}, []
    def record(key, method, route, body=None, *, actor="superuser", expected=(200,),
               pk=None, allowed=(), csrf=True):
        cid = "t14-" + key
        check(re.fullmatch(r"t14-[a-z0-9-]+", cid) and cid not in hashes, "duplicate-id")
        t12.admit(task8, body)
        before = snapshot()
        client = actors[actor]
        token = client.cookies.get("csrftoken")
        headers = {"X-CSRFToken": token} if token else {}
        if not csrf:
            headers["X-CSRFToken"] = "invalid"
        response = client.request(method, core.BASE + route, json=body,
                                  headers=headers, timeout=30, allow_redirects=False)
        after = snapshot()
        check(len(response.content) <= 2_000_000, "response-size")
        try:
            raw = response.json()
        except ValueError:
            raw = None
            kind = "non-json" if response.content else "empty"
            safe_body = task8.REDACTED if response.content else None
        else:
            kind = "json"
            t12.t11.add_paging_links(task8, raw, route, core.BASE)
            safe_body = task8.scrub(raw)
        status = response.status_code
        statuses[cid] = status
        if status == 400:
            error_fields[cid] = sorted(raw) if isinstance(raw, dict) else None
        changed_pk = raw.get("pk") if method=="POST" and status==201 and isinstance(raw,dict) else pk
        code = "pass"
        try:
            check(status in expected, "status-hypothesis")
            check_state(before, after, method, status, changed_pk, allowed)
        except p2.CaptureError as exc:
            code = p2.failure_code(exc)
            failures.append(cid)
        all_ids = sorted(changed(before, after))
        state = {
            "before_sha256":t12.digest(before),
            "after_sha256":t12.digest(after),
            "changed_company_ids":all_ids,
            "company_rows":[{"pk":i,
                "before": task8.scrub(before["companies"].get(i)),
                "after": task8.scrub(after["companies"].get(i))} for i in all_ids],
            "changed_other":sorted(t12.changes(before["other"],after["other"]))
        }
        candidate = {
            "id":cid, "upstream_sha":p2.PIN,
            "head_sha":os.environ["GITHUB_SHA"],
            "source":"github-actions-" + os.environ["GITHUB_RUN_ID"],
            "captured_at":datetime.now(timezone.utc).isoformat(),
            "review_status":"Pending review",
            "request":{"actor":actor,"method":method,"path":route,
                       "body":body,"csrf_mode":"valid" if csrf else "invalid"},
            "response":{"status":status,"kind":kind,"body":safe_body,
                        "allow":[v.strip() for v in response.headers.get("Allow","").split(",") if v.strip()],
                        "content_type":task8.scrub(response.headers.get("Content-Type","").split(";")[0])},
            "state":state, "check":code
        }
        secrets = [core.PASSWORD,*[c.value for cl in (*actors.values(),stale) for c in cl.cookies]]
        file = folder / (cid + ".json")
        with file.open("x",encoding="utf-8") as stream:
            stream.write(p2.safe_serialization(candidate,secrets))
        hashes[cid] = sha256(file.read_bytes()).hexdigest()
        print(cid + ": HTTP " + str(status) + "; " + code, flush=True)
        return status, changed_pk

    initial = snapshot()
    for actor in actors:
        for action,method,route in (
            ("list","GET",ROUTE),
            ("detail","GET",detail(ids["supplier"])),
            ("options","OPTIONS",query(context="true")),
            ("detail-options","OPTIONS",detail(ids["supplier"]) + "?context=true"),
            ("missing","GET",detail(MISSING)),
        ):
            expected = (401,403) if actor in ("anonymous","revoked") else (200,403,404)
            if actor == "superuser":
                expected = (404,) if action=="missing" else (200,)
            record(actor + "-" + action,method,route,actor=actor,expected=expected)

    for name,route in (
        ("search",query(search="T14",ordering="-name",limit=2,offset=1)),
        ("supplier",query(is_supplier="true")),
        ("nonsupplier",query(is_supplier="false")),
        ("manufacturer",query(is_manufacturer="true")),
        ("customer",query(is_customer="true")),
        ("internal",query(is_internal="true")),
        ("inactive",query(active="false")),
        ("active",query(active="true")),
        ("name",query(name="T14 supplier")),
        ("tax",query(search="T14",ordering="name")),
        ("limit",query(limit=1,offset=1)),
        ("bad-order",query(ordering="unsupported")),
        ("bad-flag",query(is_supplier="not-a-bool")),
        ("address-detail",query(address_detail="true")),
    ):
        record("filter-"+name,"GET",route,expected=(200,400))
    record("head","HEAD",ROUTE,expected=(200,))
    record("detail-head","HEAD",detail(ids["supplier"]),expected=(200,))

    # A linked Company is referenced by seeded ManufacturerPart/SupplierPart.
    # Do not infer or enable target cascade behavior from the upstream response.
    record("linked-delete","DELETE",detail(ids["existing"]),expected=(204,400,403,409),
           pk=ids["existing"],allowed=("manufacturers","suppliers"))

    status, created = record("create","POST",ROUTE,{
        "name":"T14 lifecycle","description":"T14 synthetic",
        "website":"https://example.invalid/company","email":"same@example.invalid",
        "tax_id":"T14-TAX","active":True,"is_supplier":True,
        "is_manufacturer":True,"is_customer":True},expected=(201,))
    if status == 201:
        record("detail-created","GET",detail(created))
        record("patch","PATCH",detail(created),{"description":"T14 changed","is_supplier":False},
               expected=(200,),pk=created)
        record("put","PUT",detail(created),{
            "name":"T14 lifecycle","description":"T14 changed","email":"same@example.invalid",
            "is_supplier":False,"is_manufacturer":True,"is_customer":True
        },expected=(200,400),pk=created)
        record("duplicate","POST",ROUTE,{
            "name":"T14 lifecycle","email":"same@example.invalid"
        },expected=(400,201))
        record("same-name-other-email","POST",ROUTE,{
            "name":"T14 lifecycle","email":"different@example.invalid"
        },expected=(201,400))
        record("delete","DELETE",detail(created),expected=(204,400,403),pk=created)
    else:
        failures.append("lifecycle-not-created")

    for key,body in (
        ("blank-name",{"name":""}),
        ("missing-name",{}),
        ("bad-email",{"name":"T14 invalid email","email":"not-an-email"}),
        ("bad-website",{"name":"T14 invalid website","website":"javascript:alert(1)"}),
        ("bad-contact",{"name":"T14 bad contact","contact":"x"*101}),
        ("blank-roles",{"name":"T14 no role","is_supplier":False,
                        "is_manufacturer":False,"is_customer":False}),
    ):
        record("validation-"+key,"POST",ROUTE,body,expected=(201,400))
    for actor in ("editor","readonly","restricted","anonymous","revoked"):
        record("actor-"+actor+"-post","POST",ROUTE,{"name":"T14 actor "+actor},
               actor=actor,expected=(201,400,401,403))
    record("invalid-csrf","POST",ROUTE,{"name":"T14 invalid csrf"},csrf=False,expected=(403,))
    record("role-toggle","PATCH",detail(ids["manufacturer"]),{
        "is_customer":True,"is_manufacturer":True,"is_supplier":True},
        expected=(200,400),pk=ids["manufacturer"])
    observe_inventory(statuses,hashes)
    check({p.name for p in folder.iterdir()} == {k+".json" for k in hashes},"files-inventory")
    for key,digest in hashes.items():
        check(sha256((folder/(key+".json")).read_bytes()).hexdigest()==digest,"digest-mismatch")
    summary = {"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],
               "count":len(hashes),"statuses":statuses,"error_fields":error_fields,
               "sha256":hashes,"failures":failures,"review_status":"Pending review"}
    (folder.parent/"task14-company-digest.json").write_text(
        json.dumps(summary,sort_keys=True,indent=2)+"\n",encoding="utf-8")
    check(not failures, "capture-hypothesis-or-state-mismatch")
    print("Task 14 Company: " + str(len(hashes)) +
          " candidate observations recorded; pending independent review.", flush=True)

if __name__ == "__main__":
    try:
        run()
    except Exception as exc:
        print("Task 14 capture diagnostic: " + p2.failure_code(exc), flush=True)
        raise SystemExit("Task 14 capture incomplete; no raw payload printed.")
