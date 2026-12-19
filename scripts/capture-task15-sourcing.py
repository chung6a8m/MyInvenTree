"""Task 15 first live oracle slice; synthetic runner only, review candidates."""
import importlib.util
import json
import os
from pathlib import Path
from hashlib import sha256
from contextlib import closing
import sqlite3

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("t14", ROOT / "scripts/capture-task14-company.py")
t14 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(t14)
p2, check = t14.p2, t14.check
M = "/api/company/part/manufacturer/"
S = "/api/company/part/"

def snapshot():
    path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    check(path.parent == Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(), "isolated-db")
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True)) as db:
        db.row_factory = sqlite3.Row
        db.execute("BEGIN")
        return {key: [dict(r) for r in db.execute('SELECT * FROM "' + table + '" ORDER BY id')]
                for key, table in p2.TABLES.items()}

def run():
    task8 = p2.sanitizer()
    t14.t12.t11.source_literals(task8)
    task8.SAFE.update({"T15 MPN", "T15 SKU", "T15 SKU2", "t15 mpn", "t15 sku", "2", "0", "-1", "2.5", "T15 synthetic"})
    core = task8.load_core()
    ids = p2.read_json(Path(os.environ["RUNNER_TEMP"]) / "p2-ids.json")
    actors = {name: core.client() for name in ("admin", "editor", "readonly", "restricted", "anonymous")}
    for name in ("admin", "editor", "readonly", "restricted"):
        task8.login(core, actors[name], "p2-" + name)
    folder = ROOT / ".upstream/task15-sourcing-candidates"
    folder.mkdir(parents=True, exist_ok=False, mode=0o700)
    hashes, statuses = {}, {}
    def record(key, method, route, body=None, actor="admin"):
        check(key not in hashes, "duplicate-case")
        t14.t12.admit(task8, body)
        before = snapshot()
        client = actors[actor]
        token = client.cookies.get("csrftoken")
        response = client.request(method, core.BASE + route, json=body,
            headers={"X-CSRFToken": token} if token else {}, timeout=30, allow_redirects=False)
        after = snapshot()
        status = response.status_code
        check(200 <= status < 500 and status not in (301,302,307,308), "unexpected-http")
        check(len(response.content) <= 2_000_000, "response-size")
        changed = sorted(k for k in before if before[k] != after[k])
        if method not in p2.UNSAFE or status >= 400:
            check(not changed, "unexpected-domain-state-change")
        check(set(changed) <= {"manufacturers", "suppliers"}, "cross-module-change")
        try:
            raw = response.json()
        except ValueError:
            raw = None
        if raw is not None:
            t14.t12.t11.add_paging_links(task8, raw, route, core.BASE)
        def projection(state):
            return {k: [{f:r.get(f) for f in ("id","part_id","manufacturer_id","supplier_id","manufacturer_part_id","MPN","SKU","primary","pack_quantity","pack_quantity_native","packaging") if f in r} for r in state[k]] for k in ("manufacturers","suppliers")}
        candidate = {"id":key,"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],
            "review_status":"Pending review","request":{"method":method,"path":route,"actor":actor,"body":body},
            "response":{"status":status,"body":task8.scrub(raw),"allow":response.headers.get("Allow","").split(", ")},
            "state":{"before_sha256":t14.t12.digest(before),"after_sha256":t14.t12.digest(after),
                     "changed":changed,"before":task8.scrub(projection(before)),"after":task8.scrub(projection(after))}}
        secrets = [core.PASSWORD,*[c.value for cl in actors.values() for c in cl.cookies]]
        file = folder / (key + ".json")
        file.write_text(p2.safe_serialization(candidate,secrets),encoding="utf-8")
        hashes[key] = sha256(file.read_bytes()).hexdigest()
        statuses[key] = status
        print(key + ": HTTP " + str(status), flush=True)
        return status, raw.get("pk") if isinstance(raw,dict) else None
    for label, route, pk in (("manufacturer",M,ids["manufacturer"]),("supplier",S,ids["supplier"])):
        for actor in actors:
            for action, method, path in (("list","GET",route),("detail","GET",route+str(pk)+"/"),("options","OPTIONS",route),("detail-options","OPTIONS",route+str(pk)+"/")):
                status,_ = record(label+"-"+actor+"-"+action,method,path,actor=actor)
                if actor == "admin": check(status == 200,"admin-read")
        record(label+"-filter","GET",route+"?part="+str(ids["part"])+"&limit=1")
    m = {"part":ids["part"],"manufacturer":ids["company"],"MPN":"T15 MPN"}
    status, mid = record("manufacturer-create","POST",M,m)
    check(status == 201 and type(mid) is int,"manufacturer-create")
    for key, body in (("duplicate",m),("case",{**m,"MPN":"t15 mpn"}),("null",{**m,"MPN":None}),("missing",{k:v for k,v in m.items() if k!="MPN"})):
        record("manufacturer-"+key,"POST",M,body)
    record("manufacturer-patch","PATCH",M+str(mid)+"/",{"description":"T15 synthetic"})
    record("manufacturer-put","PUT",M+str(mid)+"/",m)
    s = {"part":ids["part"],"supplier":ids["company"],"manufacturer_part":mid,"SKU":"T15 SKU","pack_quantity":"2"}
    status, sid = record("supplier-create","POST",S,s)
    check(status == 201 and type(sid) is int,"supplier-create")
    for key, body in (("duplicate",s),("case",{**s,"SKU":"t15 sku"}),("zero",{**s,"SKU":"T15 SKU2","pack_quantity":"0"}),("negative",{**s,"SKU":"T15 SKU2","pack_quantity":"-1"})):
        record("supplier-"+key,"POST",S,body)
    record("supplier-promote","PATCH",S+str(sid)+"/",{"primary":True})
    record("supplier-demote","PATCH",S+str(sid)+"/",{"primary":False})
    record("supplier-put","PUT",S+str(sid)+"/",{**s,"pack_quantity":"2.5"})
    record("manufacturer-linked-delete","DELETE",M+str(mid)+"/")
    record("supplier-delete","DELETE",S+str(sid)+"/")
    record("manufacturer-delete","DELETE",M+str(mid)+"/")
    check(len(hashes)==60,"case-inventory")
    for key,digest in hashes.items():
        check(sha256((folder/(key+".json")).read_bytes()).hexdigest()==digest,"digest-mismatch")
    (folder.parent/"task15-sourcing-digest.json").write_text(json.dumps({"count":len(hashes),"statuses":statuses,"sha256":hashes,"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],"review_status":"Pending review"},indent=2,sort_keys=True)+"\n")

if __name__ == "__main__":
    try:
        run()
    except Exception as exc:
        print("Task 15 capture diagnostic: " + p2.failure_code(exc), flush=True)
        raise SystemExit("Task 15 capture incomplete; no raw payload printed.")
