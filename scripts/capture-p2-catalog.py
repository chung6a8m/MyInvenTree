"""Task 10 candidate discovery only; never produce or replay canonical fixtures."""
from contextlib import closing
from datetime import datetime, timezone
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import sqlite3
import subprocess
import sys

import capture_task8_loader

ROOT = Path(__file__).resolve().parents[1]
PIN = "0a803ef22a736a479439a73d4776ed26abb59924"
MANIFEST = ROOT / "scripts/p2-contract-manifest.json"
ACTORS = {"superuser", "editor", "readonly", "restricted", "anonymous", "revoked"}
METHODS = {"GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE"}
UNSAFE = {"POST", "PUT", "PATCH", "DELETE"}
ID = re.compile(r"p2-[a-z0-9-]{1,70}")
TOKEN = re.compile(r"\{([a-z_]+)\}")
STATE = {"unchanged", "created", "updated", "deleted"}
BINDINGS = {"category","other","part","company","manufacturer","supplier","template","category_param","param","attachment"}
SYNTHETIC = {"P2 root","P2 other","P2 child","P2 part","P2 company","P2 MPN","P2 SKU","P2 template",
             "P2 value","P2 synthetic","P2 mutation","P2 edited","P2 denied","p2.txt",
             "p2-admin","p2-editor","p2-readonly","p2-restricted","part","partcategory","company",
             "manufacturerpart","supplierpart","parameter","1","True","False","text/plain"}
# Pinned 1.7.6 preserves legacy table names after app/model moves.
# common/models.py: ParameterTemplate (2781), Parameter (3020);
# company/models.py: SupplierPart (734). Verify against ORM metadata during seed.
TABLES = {"parts":"part_part","companies":"company_company","manufacturers":"company_manufacturerpart",
          "suppliers":"part_supplierpart","templates":"part_partparametertemplate",
          "category_parameters":"part_partcategoryparametertemplate","parameters":"part_partparameter",
          "attachments":"common_attachment","stock":"stock_stockitem"}

class CaptureError(ValueError):
    """An internal fixed diagnostic code; never interpolate untrusted values."""


def require(ok, reason):
    if not ok:
        raise CaptureError(reason)


def failure_code(error):
    # Never print external exception messages (HTTP/SQLite can contain secrets).
    if type(error) is CaptureError and re.fullmatch(r"[a-z0-9-]{1,80}", str(error)):
        return str(error)
    for cls in (sqlite3.Error, OSError, KeyError, TypeError, ValueError, RuntimeError):
        if isinstance(error, cls):
            return cls.__name__
    return "unexpected-exception"

def read_json(path):
    def pairs(items):
        d = {}
        for k,v in items:
            require(k not in d, "duplicate-json-key")
            d[k] = v
        return d
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=pairs,
                      parse_constant=lambda _: (_ for _ in ()).throw(ValueError("non-finite-json")))

def validate_manifest(manifest):
    require(manifest.get("schema") == 1 and manifest.get("stage") == "proposed-discovery", "manifest-version")
    require(manifest.get("upstream") == {"tag":"1.7.6","sha":PIN}, "wrong-sha")
    cases = manifest.get("cases")
    require(isinstance(cases,list) and cases, "missing-cases")
    seen = set()
    available = set(BINDINGS)
    for case in cases:
        cid = case.get("id","")
        require(isinstance(cid,str) and ID.fullmatch(cid) and cid not in seen, "duplicate-or-invalid-id")
        seen.add(cid)
        require(case.get("task") in range(11,18) and case.get("workflow") in {"WF-03","WF-04","WF-11"}, "ownership")
        require(case.get("source") in {"src/backend/InvenTree/part/api.py","src/backend/InvenTree/company/api.py",
                    "src/backend/InvenTree/common/api.py"}, "source-path")
        require(case.get("actor") in ACTORS and case.get("method") in METHODS, "actor-method")
        path = case.get("path","")
        require(isinstance(path,str) and path.startswith("/api/") and not any(c in path for c in ("//","..","#","\\","%")), "route")
        require(set(TOKEN.findall(path)).issubset(available), "unbound-route")
        require(case.get("normalization") == [], "unsupported-normalization")
        status = case.get("upstream_status")
        require(isinstance(status,list) and status and all(type(s) is int and 200 <= s < 500 for s in status), "status-hypothesis")
        require(case.get("state") in STATE, "missing-state")
        require(case["method"] in UNSAFE or case["state"] == "unchanged", "read-mutates")
        require("body" in case and (case["body"] is None or isinstance(case["body"],dict)), "request-body")
        require(case.get("expected_headers") == {"content_type":"record","allow":"record","redirect":"record"}, "header-contract")
        require(isinstance(case.get("preconditions"),str) and case["preconditions"], "preconditions")
        require(case.get("csrf","valid") in {"valid","invalid"}, "csrf-mode")
        if case.get("save_id"):
            require(case["state"]=="created" and case["save_id"]=="created" and "created" not in available, "save-id")
            available.add("created")
    return cases

def bound(value, bindings):
    if isinstance(value, dict):
        return {k:bound(v,bindings) for k,v in value.items()}
    if isinstance(value,str):
        exact = TOKEN.fullmatch(value)
        if exact:
            return bindings[exact.group(1)]
        return TOKEN.sub(lambda m:str(bindings[m.group(1)]), value)
    return value

def validate_bindings(bindings):
    require(isinstance(bindings,dict) and BINDINGS.issubset(bindings) and set(bindings)<=BINDINGS|{"created"}, "binding-keys")
    require(all(type(v) is int and 0<v<=9007199254740991 for v in bindings.values()), "binding-id")

def sanitizer():
    task8 = capture_task8_loader.load()
    task8.load_safe_text()
    task8.SAFE.update(SYNTHETIC)
    return task8

def safe_serialization(item, secrets):
    serialized = json.dumps(item, sort_keys=True, indent=2, ensure_ascii=True, allow_nan=False) + "\n"
    require(all(not secret or len(secret)<16 or secret not in serialized for secret in secrets), "credential-detected")
    return serialized

def snapshot():
    path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    require(path.parent == Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(), "isolated-db")
    with closing(sqlite3.connect(path.as_uri()+"?mode=ro",uri=True,timeout=5)) as db:
        db.execute("BEGIN")
        try:
            rows = db.execute("SELECT id,name,description,parent_id,structural FROM part_partcategory ORDER BY id").fetchall()
        except sqlite3.Error:
            raise CaptureError("snapshot-categories") from None
        categories = [{"id":r[0],"name":r[1],"description":r[2],"parent_id":r[3],"structural":bool(r[4])} for r in rows]
        counts = {}
        for name,table in TABLES.items():
            try:
                counts[name] = db.execute("SELECT COUNT(*) FROM "+table).fetchone()[0]
            except sqlite3.Error:
                raise CaptureError("snapshot-"+name.replace("_","-")) from None
    return {"categories":categories,"counts":counts}

def validate_state_shape(state):
    require(isinstance(state,dict) and set(state)=={"categories","counts"}, "state-shape")
    require(isinstance(state["counts"],dict) and set(state["counts"])==set(TABLES), "state-counts")
    require(all(type(v) is int and v>=0 for v in state["counts"].values()), "state-count-type")
    require(isinstance(state["categories"],list), "category-state")
    seen=set()
    for row in state["categories"]:
        require(isinstance(row,dict) and set(row)=={"id","name","description","parent_id","structural"}, "category-row")
        require(type(row["id"]) is int and row["id"]>0 and row["id"] not in seen, "category-id")
        seen.add(row["id"])
        require(row["name"] in SYNTHETIC and row["description"] in SYNTHETIC, "non-synthetic-category")
        require(row["parent_id"] is None or type(row["parent_id"]) is int and row["parent_id"]>0, "parent-id")
        require(type(row["structural"]) is bool, "structural-type")

def check_state(case, before, after, bindings):
    validate_state_shape(before); validate_state_shape(after)
    require(before["counts"]==after["counts"], "unexpected-domain-count-change")
    if case["state"]=="unchanged":
        require(before==after,"unexpected-state-change")
        return
    a={r["id"]:r for r in before["categories"]}
    b={r["id"]:r for r in after["categories"]}
    target=bindings["created"]
    if case["state"]=="created":
        require(target not in a and target in b and set(b)==set(a)|{target}, "create-state")
    elif case["state"]=="updated":
        require(target in a and target in b and a[target]!=b[target] and set(a)==set(b), "update-state")
    elif case["state"]=="deleted":
        require(target in a and target not in b and set(a)==set(b)|{target}, "delete-state")
    require({k:v for k,v in a.items() if k!=target}=={k:v for k,v in b.items() if k!=target}, "unrelated-category-change")
    for k,v in bound(case.get("assert_row",{}),bindings).items():
        require(b[target].get(k)==v,"category-field-state")

def validate_candidate(item, case, task8, *, check_status=True):
    require(set(item)=={"case_id","upstream","source","head_sha","captured_at","review_status","bindings",
             "request","response","state_before","state_after","normalization"}, "candidate-shape")
    require(item["case_id"]==case["id"] and item["upstream"]=={"tag":"1.7.6","sha":PIN}, "candidate-id-sha")
    require(item["review_status"]=="Pending review" and item["normalization"]==[], "candidate-review-normalization")
    require(re.fullmatch(r"github-actions-[0-9]+",item["source"]) and re.fullmatch(r"[0-9a-f]{40}",item["head_sha"]), "candidate-provenance")
    require(isinstance(item["captured_at"],str) and datetime.fromisoformat(item["captured_at"]).tzinfo is not None, "capture-time")
    bindings=item["bindings"]; validate_bindings(bindings)
    request=item["request"]
    require(set(request)=={"method","path","actor","body","csrf_mode","csrf_header_present"}, "request-shape")
    require(request["method"]==case["method"] and request["path"]==bound(case["path"],bindings) and
            request["actor"]==case["actor"] and request["body"]==bound(case["body"],bindings), "request-drift")
    require(request["csrf_mode"]==case.get("csrf","valid") and type(request["csrf_header_present"]) is bool, "csrf-request")
    if case["method"] in UNSAFE and case["actor"] not in {"anonymous","revoked"}:
        require(request["csrf_header_present"], "missing-csrf-probe")
    response=item["response"]
    require(set(response)=={"status","kind","body","allow","content_type","redirect_present"}, "response-shape")
    require(type(response["status"]) is int and 100<=response["status"]<=599, "status-type")
    require(response["kind"] in {"json","empty","non-json"} and type(response["redirect_present"]) is bool, "response-kind")
    require(isinstance(response["allow"],list) and len(response["allow"])==len(set(response["allow"])) and
            set(response["allow"])<=METHODS, "allow-header")
    require(response["content_type"] in task8.SAFE|{task8.REDACTED}, "content-type")
    if response["kind"]=="json":
        require(task8.scrub(response["body"])==response["body"], "unscrubbed-body")
    elif response["kind"]=="empty":
        require(response["body"] is None, "nonempty-body")
    else:
        require(response["body"]==task8.REDACTED, "raw-non-json")
    validate_state_shape(item["state_before"]); validate_state_shape(item["state_after"])
    if check_status:
        require(response["status"] in case["upstream_status"], "unexpected-status")
        check_state(case,item["state_before"],item["state_after"],bindings)

def validate_directory(output, cases, task8):
    ids={c["id"]:c for c in cases}
    paths=sorted(output.iterdir())
    require({p.name for p in paths}=={cid+".json" for cid in ids}, "missing-or-extra-candidate")
    hashes={}
    provenance=set()
    seed_bindings=set()
    for path in paths:
        require(path.is_file() and not path.is_symlink(), "invalid-candidate-path")
        item=read_json(path)
        validate_candidate(item,ids[path.stem],task8)
        provenance.add((item["source"],item["head_sha"]))
        seed_bindings.add(tuple(sorted((k,v) for k,v in item["bindings"].items() if k in BINDINGS)))
        hashes[path.name]=sha256(path.read_bytes()).hexdigest()
    require(len(provenance)==1 and len(seed_bindings)==1, "mixed-capture-provenance")
    return hashes

def main():
    cases=validate_manifest(read_json(MANIFEST))
    task8=sanitizer()
    source=ROOT/".upstream/inventree"
    require(subprocess.check_output(["git","-C",str(source),"rev-parse","HEAD"],text=True).strip()==PIN, "pinned-source")
    require(not subprocess.check_output(["git","-C",str(source),"status","--porcelain"],text=True).strip(),"dirty-source")
    core=task8.load_core()
    bindings=read_json(Path(os.environ["RUNNER_TEMP"])/"p2-ids.json")
    validate_bindings(bindings)
    output=ROOT/".upstream/p2-catalog-candidates"
    output.mkdir(parents=True,exist_ok=False,mode=0o700)
    clients={actor:core.client() for actor in ACTORS}
    for role in ("superuser","editor","readonly","restricted"):
        task8.login(core,clients[role],"p2-"+("admin" if role=="superuser" else role))
    stale=core.client()
    task8.login(core,stale,"p2-admin")
    clients["revoked"].cookies.update(stale.cookies)
    diagnostic=core.client()
    diagnostic.cookies.update(stale.cookies)
    secrets=[core.PASSWORD,*[c.value for c in stale.cookies]]
    logout,_=core.exchange(stale,"DELETE",core.SESSION)
    require(logout.status_code==401 and core.auth_state(logout,False),"logout")
    revoked,_=core.exchange(diagnostic,"GET",core.SESSION)
    require(revoked.status_code==401 and core.auth_state(revoked,False),"revoked-session")
    # Verify the independent state reader before attempting any request.
    validate_state_shape(snapshot())
    print("Synthetic state snapshot verified.",flush=True)
    failures=[]
    for case in cases:
        cid=case["id"]
        if "created" in TOKEN.findall(case["path"]) and "created" not in bindings:
            failures.append(cid); print(cid+": missing lifecycle prerequisite",flush=True); continue
        print(cid+": begin",flush=True)
        client=clients[case["actor"]]
        route=bound(case["path"],bindings); body=bound(case["body"],bindings)
        before=snapshot()
        csrf=client.cookies.get("csrftoken")
        headers={"X-CSRFToken":csrf} if csrf else {}
        if case.get("csrf")=="invalid":
            headers["X-CSRFToken"]="invalid"
        response=client.request(case["method"],core.BASE+route,json=body,headers=headers,timeout=30,allow_redirects=False)
        try:
            raw=response.json()
        except ValueError:
            kind="non-json" if response.content else "empty"; payload=task8.REDACTED if response.content else None
        else:
            kind="json"; payload=task8.scrub(raw)
        if case.get("save_id") and response.status_code==201:
            pk=raw.get("pk") if kind=="json" and isinstance(raw,dict) else None
            require(type(pk) is int and pk>0,"created-id")
            bindings[case["save_id"]]=pk
        after=snapshot()
        media=response.headers.get("Content-Type","").split(";")[0]
        item={"case_id":cid,"upstream":{"tag":"1.7.6","sha":PIN},"source":"github-actions-"+os.environ["GITHUB_RUN_ID"],
            "head_sha":os.environ["GITHUB_SHA"],"captured_at":datetime.now(timezone.utc).isoformat(),"review_status":"Pending review",
            "bindings":dict(bindings),"normalization":[],
            "request":{"method":case["method"],"path":route,"actor":case["actor"],"body":body,
                       "csrf_mode":case.get("csrf","valid"),"csrf_header_present":"X-CSRFToken" in response.request.headers},
            "response":{"status":response.status_code,"kind":kind,"body":payload,
                        "allow":[x.strip() for x in response.headers.get("Allow","").split(",") if x.strip()],
                        "content_type":media if media in task8.SAFE else task8.REDACTED,"redirect_present":"Location" in response.headers},
            "state_before":before,"state_after":after}
        # Validate scrubbed structure before writing even on a hypothesis mismatch.
        validate_candidate(item,case,task8,check_status=False)
        secrets.extend(c.value for cl in clients.values() for c in cl.cookies)
        serialized=safe_serialization(item,secrets)
        with (output/(cid+".json")).open("x",encoding="utf-8") as f:
            f.write(serialized)
        print(cid+": HTTP "+str(response.status_code),flush=True)
        try:
            validate_candidate(item,case,task8)
        except ValueError as error:
            print(cid+": hypothesis/state mismatch "+failure_code(error),flush=True)
            failures.append(cid)
    require(not failures,"discovery-hypothesis-or-state-mismatch")
    hashes=validate_directory(output,cases,task8)
    report={"review_status":"Pending review","upstream_sha":PIN,"head_sha":os.environ["GITHUB_SHA"],
            "case_count":len(hashes),"sha256":hashes}
    (output.parent/"p2-catalog-digest.json").write_text(safe_serialization(report,secrets),encoding="utf-8")
    print("Validated "+str(len(hashes))+" sanitized candidates; not canonical fixtures.",flush=True)

if __name__=="__main__":
    try:
        if sys.argv[1:]==["--validate-manifest"]:
            print("Proposed cases: "+str(len(validate_manifest(read_json(MANIFEST)))))
        elif len(sys.argv)==1:
            main()
        else:
            raise ValueError("invalid-mode")
    except Exception as error:
        print("Task 10 diagnostic: "+failure_code(error),flush=True)
        raise SystemExit("Task 10 incomplete; no raw response or credentials printed. Review only scrubbed candidates.")
