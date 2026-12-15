"""Task 13 owning-task live HTTP oracle. Candidate evidence, not frozen parity."""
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
T = "/api/parameter/template/"
C = "/api/part/category/parameters/"
P = "/api/parameter/"
PART = "/api/part/"
MISSING = 2147483647
TABLES = {**p2.TABLES, "categories": "part_partcategory"}
PARAM_TABLES = {"templates", "category_parameters", "parameters"}
QUERY = {"model_type", "model_id", "template", "for_model", "exists_for_model", "category",
         "cascade", "context", "limit", "offset", "search", "ordering", "enabled",
         "checkbox", "has_units", "has_choices", "unique", "template_detail", "category_detail",
         "updated_by_detail"}
FIELDS = {"templates": ("name", "description", "units", "checkbox", "choices", "enabled",
                         "unique", "model_type_id", "selectionlist_id"),
          "category_parameters": ("category_id", "template_id", "default_value"),
          "parameters": ("model_type_id", "model_id", "template_id", "data", "data_numeric",
                         "note", "updated_by_id"),
          "parts": ("name", "category_id")}

def detail(route, pk):
    check(route in (T, C, P, PART) and type(pk) is int and 0 < pk <= 9007199254740991, "detail")
    return route + str(pk) + "/"

def query(route, **kwargs):
    check(set(kwargs) <= QUERY, "query-key")
    return route + "?" + urlencode(kwargs)

def snapshot():
    path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    check(path.parent == Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(), "isolated-db")
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True, timeout=10)) as db:
        db.row_factory = sqlite3.Row
        db.execute("BEGIN")
        result = {}
        for key, table in TABLES.items():
            result[key] = {}
            for row in db.execute('SELECT * FROM "' + table + '" ORDER BY id'):
                values = dict(row)
                # Physical MPTT coordinates can move after Part creation, not business fields.
                if key == "parts":
                    values = {k:v for k,v in values.items() if k not in t12.TREE}
                selected = FIELDS.get(key, ())
                check(set(selected) <= set(values), "snapshot-columns")
                result[key][values["id"]] = {"hash": t12.digest(values),
                    "fields": {k:values[k] for k in selected}}
    return result

def verify_state(before, after, status, method, allowed, table=None, pk=None):
    changed = {k for k in before if before[k] != after[k]}
    if method not in p2.UNSAFE or status >= 400:
        check(not changed, "unexpected-domain-change")
        return
    check(changed <= set(allowed), "unrelated-table-change")
    if table is None:
        return
    a, b = before[table], after[table]
    check(type(pk) is int and pk > 0, "mutation-id")
    if method == "POST":
        check(set(b) == set(a) | {pk} and pk not in a, "create-row-set")
    elif method == "DELETE":
        check(pk in a and set(b) == set(a) - {pk}, "delete-row-set")
    else:
        check(pk in a and set(a) == set(b), "update-row-set")
    check(t12.changes(a, b) <= {pk}, "unrelated-row-change")

def verify_copy(before, after, part, expected, model_type):
    check(all(after["parameters"].get(pk) == row for pk, row in before["parameters"].items()),
          "copy-overwrote-existing")
    check(not any(r["fields"]["model_id"] == part and r["fields"]["model_type_id"] == model_type
                  for r in before["parameters"].values()), "copy-preexisting-parent")
    new = set(after["parameters"]) - set(before["parameters"])
    values = {}
    for pk in new:
        row = after["parameters"][pk]["fields"]
        check(row["model_type_id"] == model_type and row["model_id"] == part, "copy-wrong-parent")
        template = row["template_id"]
        check(template not in values, "copy-duplicate-template")
        values[template] = row["data"]
    # Unknown expectations are permitted for new probes; reviewed cases pass an exact map.
    if expected is not None:
        check(values == expected, "copy-values")


def verify_observed_inventory(lock, statuses, error_fields):
    """Lock only reviewed upstream observations; never reuse as target ACL policy."""
    check(lock["schema_version"] == 1 and lock["upstream_sha"] == p2.PIN, "inventory-source")
    expected = lock["statuses"]
    digest = sha256(json.dumps(expected, sort_keys=True, separators=(",", ":")).encode("utf-8")).hexdigest()
    check(digest == lock["status_map_sha256"], "inventory-digest")
    check(len(expected) == lock["case_count"] and set(statuses) == set(expected), "inventory-case-set")
    check(statuses == expected, "inventory-status-drift")
    check(set(lock["error_fields"]) == {k for k,v in expected.items() if v == 400}, "inventory-error-set")
    check(error_fields == lock["error_fields"], "inventory-error-fields")


def run():
    task8 = p2.sanitizer()
    t12.t11.source_literals(task8)
    t12.t11.QUERY_KEYS |= QUERY
    task8.SAFE.update({"part", "part.part", "company.company", "mm", "cm", "kg", "red", "blue",
        "True", "False", "true", "false", "1", "0", "1 cm", "10 mm", "root only",
        "root value", "child value", "skip me", "disabled value", "delete probe",
        "T13 root", "T13 child", "T13 grand", "T13 other", "T13 first", "T13 second",
        "T13 root/T13 child", "T13 root/T13 child/T13 grand",
        "Parameter template name must be unique", "Choices must be unique",
        "Checkbox parameters cannot have units", "Checkbox parameters cannot have choices",
        "Invalid choice for parameter value", "Parameter value must be unique"})
    core = task8.load_core()
    ids = p2.read_json(Path(os.environ["RUNNER_TEMP"]) / "task13-ids.json")
    templates = ids["templates"]
    task8.SAFE.update("T13 " + key for key in templates)
    output = ROOT / ".upstream/task13-parameters-candidates"
    output.mkdir(parents=True, exist_ok=False, mode=0o700)
    actors = {a:core.client() for a in ("superuser", "editor", "readonly", "restricted", "anonymous", "revoked")}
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
    statuses, error_fields = {}, {}

    def observe(cid, method, route, body=None, *, actor="superuser", expected=(200,),
                allowed=(), table=None, pk=None, csrf=True, copy=None):
        cid = "t13-" + cid
        check(re.fullmatch(r"t13-[a-z0-9-]+", cid) and cid not in hashes, "case-id")
        t12.admit(task8, body)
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
            t12.t11.add_paging_links(task8, raw, route, core.BASE)
            payload = task8.scrub(raw)
        status = response.status_code
        statuses[cid] = status
        if status == 400:
            error_fields[cid] = sorted(raw) if isinstance(raw, dict) else None
        if method == "POST" and status == 201:
            pk = raw.get("pk") if isinstance(raw, dict) else None
        code = "pass"
        try:
            check(status in expected, "unexpected-status")
            verify_state(before, after, status, method, allowed, table, pk)
            if table == "parts" and method == "POST" and status == 201:
                verify_copy(before, after, pk, copy, part_model_type)
        except p2.CaptureError as exc:
            code = p2.failure_code(exc)
            failures.append(cid)
        deltas = {k:[{"pk":i,"before":task8.scrub(before[k].get(i)),
                       "after":task8.scrub(after[k].get(i))}
                      for i in sorted(t12.changes(before[k], after[k]))]
                  for k in (*sorted(PARAM_TABLES), "parts")}
        record = {"id":cid,"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],
            "source":"github-actions-" + os.environ["GITHUB_RUN_ID"],
            "captured_at":datetime.now(timezone.utc).isoformat(),"review_status":"Pending review",
            "request":{"actor":actor,"method":method,"path":route,"body":body,"csrf_mode":"valid" if csrf else "invalid"},
            "response":{"status":status,"kind":kind,"body":payload,
                "allow":[v.strip() for v in response.headers.get("Allow","").split(",") if v.strip()],
                "content_type":task8.scrub(response.headers.get("Content-Type","").split(";")[0])},
            "state":{"before_sha256":t12.digest(before),"after_sha256":t12.digest(after),
                "changed_tables":sorted(k for k in before if before[k] != after[k]),"deltas":deltas},
            "check":code}
        secrets = [core.PASSWORD,*[c.value for cl in (*actors.values(),stale) for c in cl.cookies]]
        path = output / (cid + ".json")
        with path.open("x",encoding="utf-8") as stream:
            stream.write(p2.safe_serialization(record,secrets))
        hashes[cid] = sha256(path.read_bytes()).hexdigest()
        print(cid + ": HTTP " + str(status) + "; " + code, flush=True)
        return status, pk

    def post(cid, route, body, table, expected=(201,), actor="superuser", extra=()):
        return observe(cid,"POST",route,body,actor=actor,expected=expected,
                       allowed=(table,*extra),table=table)
    def edit(cid, route, pk, body, table, expected=(200,), actor="superuser", method="PATCH"):
        return observe(cid,method,detail(route,pk),body,actor=actor,expected=expected,allowed=(table,),table=table,pk=pk)
    def remove(cid, route, pk, table, expected=(204,), extra=()):
        return observe(cid,"DELETE",detail(route,pk),expected=expected,allowed=(table,*extra),table=table,pk=pk)

    initial = snapshot()
    sample_cat = next(pk for pk,r in initial["category_parameters"].items()
                      if r["fields"]["template_id"] == templates["override"] and r["fields"]["category_id"] == ids["child"])
    sample_param = next(pk for pk,r in initial["parameters"].items()
                        if r["fields"]["template_id"] == templates["delete"])
    part_model_type = initial["parameters"][sample_param]["fields"]["model_type_id"]
    for name,route,pk in (("template",T,templates["text"]),("assignment",C,sample_cat),("parameter",P,sample_param)):
        for actor in actors:
            for label,method,url in (("list","GET",route),("detail","GET",detail(route,pk)),
                    ("options","OPTIONS",query(route,context="true")),
                    ("detail-options","OPTIONS",query(detail(route,pk),context="true")),
                    ("missing","GET",detail(route,MISSING))):
                expected = (401,403) if actor in ("anonymous","revoked") else (200,403,404)
                if actor == "superuser":
                    expected = (404,) if label == "missing" else (200,)
                observe(name+"-"+actor+"-"+label,method,url,actor=actor,expected=expected)
    for cid,route in (
        ("template-search",query(T,search="T13",ordering="-name",limit=2,offset=1)),
        ("template-for-model",query(T,for_model="part")),
        ("template-dotted",query(T,model_type="part.part")),
        ("template-choice",query(T,has_choices="true")),
        ("template-units",query(T,has_units="true")),
        ("template-checkbox",query(T,checkbox="true")),
        ("template-disabled",query(T,enabled="false")),
        ("assignment-category",query(C,category=ids["child"],limit=2)),
        ("assignment-cascade",query(C,category=ids["grand"],cascade="true")),
        ("parameter-short",query(P,model_type="part",model_id=ids["second"],limit=2)),
        ("parameter-dotted",query(P,model_type="part.part",model_id=ids["second"])),
        ("parameter-spoof-filter",query(P,model_type="auth.user",model_id=ids["second"])),
        ("parameter-expansion",query(P,template_detail="true",updated_by_detail="false",ordering="data")),
    ):
        observe(cid,"GET",route,expected=(200,400))
    # Required lifecycle; uncertain cases are explicit hypotheses, to be frozen only after review.
    status, created = post("template-create",T,{"name":"T13 lifecycle","model_type":"part.part"},"templates")
    if status == 201:
        edit("template-patch",T,created,{"description":"T13 edited"},"templates")
        edit("template-put",T,created,{"name":"T13 lifecycle","model_type":"part.part","description":"T13 put"},"templates",method="PUT")
        remove("template-delete",T,created,"templates")
    else:
        failures.append("template-lifecycle-prerequisite")
    for cid,body in (
        ("missing",{}),("blank",{"name":""}),("case-duplicate",{"name":"t13 TEXT"}),
        ("duplicate-choice",{"name":"T13 duplicate choices","choices":"red, red"}),
        ("checkbox-units",{"name":"T13 bad checkbox units","checkbox":True,"units":"mm"}),
        ("checkbox-choice",{"name":"T13 bad checkbox choices","checkbox":True,"choices":"red,blue"}),
        ("bad-units",{"name":"T13 bad units","units":"invalid-unit-t13"}),
        ("bad-unique",{"name":"T13 bad unique","unique":3}),
        ("selectionlist",{"name":"T13 selectionlist","selectionlist":MISSING}),
        ("other-model",{"name":"T13 company model","model_type":"company.company"}),
        ("spoof-model",{"name":"T13 spoof model","model_type":"auth.user"}),
        ("generic",{"name":"T13 generic","model_type":None}),
    ):
        post("template-"+cid,T,body,"templates",expected=(201,400))
    for actor in ("editor","readonly","restricted","anonymous","revoked"):
        post("template-"+actor+"-create",T,{"name":"T13 actor "+actor,"model_type":"part.part"},
             "templates",expected=(201,401,403,400),actor=actor)
    def assignment(cid,cat,template,value,expected=(201,400)):
        return post(cid,C,{"category":cat,"template":template,"default_value":value},
                    "category_parameters",expected)
    status, assignment_pk = assignment("assignment-create",ids["other"],templates["text"],"T13 default",(201,))
    if status == 201:
        assignment("assignment-duplicate",ids["other"],templates["text"],"T13 duplicate",(400,))
        edit("assignment-edit",C,assignment_pk,{"default_value":"T13 changed"},"category_parameters")
        remove("assignment-delete",C,assignment_pk,"category_parameters")
    assignment("assignment-invalid-parent",MISSING,templates["text"],"")
    assignment("assignment-invalid-template",ids["other"],MISSING,"")
    assignment("assignment-invalid-choice",ids["other"],templates["choice"],"green")
    assignment("assignment-invalid-unit",ids["other"],templates["length"],"1 kg")
    assignment("assignment-valid-unit",ids["other"],templates["length"],"1 cm")
    def value(cid,part,template,data,expected=(201,400),model="part.part",actor="superuser"):
        return post(cid,P,{"model_type":model,"model_id":part,"template":template,"data":data},
                    "parameters",expected,actor)
    status, val = value("parameter-create",ids["first"],templates["text"],"T13 text value",(201,),actor="editor")
    if status == 201:
        value("parameter-duplicate",ids["first"],templates["text"],"T13 another",(400,))
        edit("parameter-edit",P,val,{"data":"T13 edited","note":"T13 note"},"parameters",actor="editor")
        edit("parameter-put",P,val,{"model_type":"part.part","model_id":ids["first"],"template":templates["text"],
             "data":"T13 put"},"parameters",method="PUT")
        remove("parameter-delete",P,val,"parameters")
    value("parameter-invalid-choice",ids["first"],templates["choice"],"green",(400,))
    value("parameter-valid-choice",ids["first"],templates["choice"],"red",(201,))
    value("parameter-checkbox",ids["first"],templates["checkbox"],"true",(201,))
    value("parameter-invalid-unit",ids["first"],templates["length"],"1 kg",(400,))
    value("parameter-native-unit",ids["first"],templates["length"],"10 mm",(201,))
    value("parameter-compatible-unit",ids["second"],templates["length"],"1 cm",(201,))
    value("parameter-unique-first",ids["first"],templates["unique"],"T13 unique value",(201,))
    value("parameter-unique-case",ids["second"],templates["unique"],"t13 UNIQUE value",(400,))
    value("parameter-global-first",ids["first"],templates["global"],"T13 global value",(201,))
    value("parameter-global-case",ids["second"],templates["global"],"t13 GLOBAL value",(400,))
    # Both selected uniqueness modes must reject equivalent physical values,
    # including PATCH of an already existing distinct value.
    for mode in (1, 2):
        label = "normalized-" + str(mode)
        status, unit_template = post("template-"+label,T,
            {"name":"T13 "+label,"model_type":"part.part","unique":mode,"units":"mm"},"templates")
        if status == 201:
            value("parameter-"+label+"-first",ids["first"],unit_template,"10 mm",(201,))
            value("parameter-"+label+"-duplicate",ids["second"],unit_template,"1 cm",(400,))
            distinct_status, distinct_pk = value("parameter-"+label+"-distinct",ids["second"],unit_template,"20 mm",(201,))
            if distinct_status == 201:
                edit("parameter-"+label+"-patch-duplicate",P,distinct_pk,{"data":"1 cm"},"parameters",(400,))
    value("parameter-short-model",ids["second"],templates["choice"],"blue",model="part")
    value("parameter-missing-parent",MISSING,templates["text"],"T13 missing")
    value("parameter-spoof-model",ids["first"],templates["text"],"T13 spoof",model="auth.user")
    for actor in ("readonly","restricted","anonymous","revoked"):
        value("parameter-"+actor+"-create",ids["first"],templates["text"],"T13 denied "+actor,
              (400,401,403,404),actor=actor)
    observe("parameter-invalid-csrf","PATCH",detail(P,sample_param),{"data":"T13 denied"},
            expected=(403,),csrf=False)
    # Independently reviewed upstream artifact 16857705054: omitted and
    # explicit true both copy four rows, including blank and disabled defaults.
    # This asserts upstream observations, not a decision to expose disabled
    # templates in target UI.
    inherited = {templates["ancestor"]:"root only", templates["override"]:"child value",
                 templates["disabled"]:"disabled value", templates["blank"]:""}
    for cid,fields,copy in (
        ("inherit-omitted",{},inherited),
        ("inherit-explicit",{"copy_category_parameters":True},inherited),
        ("inherit-false",{"copy_category_parameters":False},{}),
    ):
        observe(cid,"POST",PART,{"name":"T13 "+cid,"category":ids["grand"],**fields},expected=(201,),
                table="parts",allowed=("parts","parameters"),copy=copy)
    # Probe update/copy and destructive template cascade only on disposable data.
    remove("template-referenced-delete",T,templates["delete"],"templates",
           expected=(204,400,403,409),extra=("category_parameters","parameters"))
    check(hashes and {p.name for p in output.iterdir()} == {cid+".json" for cid in hashes},"candidate-set")
    for cid,expected_hash in hashes.items():
        check(sha256((output/(cid+".json")).read_bytes()).hexdigest()==expected_hash,"candidate-digest")
    lock = p2.read_json(ROOT / "docs/compatibility/task13-upstream-observations.json")
    try:
        verify_observed_inventory(lock, statuses, error_fields)
    except p2.CaptureError as exc:
        failures.append("reviewed-inventory:" + p2.failure_code(exc))
    (output.parent/"task13-parameters-digest.json").write_text(json.dumps({
        "upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],"count":len(hashes),
        "review_status":"Pending review","sha256":hashes,"failures":failures},sort_keys=True,indent=2)+"\n")
    check(not failures,"hypothesis-or-state-mismatch")
    print("Task 13: "+str(len(hashes))+" candidates match reviewed upstream status/error inventory; new payloads still require review.",flush=True)

if __name__ == "__main__":
    try:
        run()
    except Exception as exc:
        print("Task 13 diagnostic: "+p2.failure_code(exc),flush=True)
        raise SystemExit("Task 13 capture incomplete; no raw payloads printed.")
