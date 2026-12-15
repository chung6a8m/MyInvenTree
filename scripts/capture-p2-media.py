"""Synthetic multipart and file-byte discovery for the four proposed P2 parents.

The DEBUG media endpoint is an upstream observation, not a production ACL
oracle. No actual file URL, credentials or arbitrary response body is stored.
"""
from contextlib import closing
from hashlib import sha256
import importlib.util
import json
import os
from pathlib import Path
import sqlite3
from urllib.parse import urlsplit, unquote

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location("capture",ROOT/"scripts/capture-p2-catalog.py")
p2=importlib.util.module_from_spec(spec)
spec.loader.exec_module(p2)
PARENTS={"part":"part","company":"company","manufacturerpart":"manufacturer","supplierpart":"supplier"}
PAYLOAD=b"P2 supplemental file\n"

def media_path(value,base):
    p2.require(isinstance(value,str) and len(value)<500,"media-url")
    u=urlsplit(value); b=urlsplit(base)
    p2.require((not u.scheme and not u.netloc) or (u.scheme==b.scheme and u.netloc==b.netloc),"media-origin")
    p2.require(not u.query and not u.fragment and not u.username and not u.password,"media-url-components")
    path=unquote(u.path)
    p2.require(path.startswith("/media/") and not any(s in ("",".","..") for s in path.split("/")[2:])
               and not any(c in path for c in ("\\","\x00","?","#","%")),"media-path")
    return u.path

def row_hashes():
    """Independent comparison of full rows in the synthetic domain tables."""
    path=Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    p2.require(path.parent==Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(),"isolated-db")
    result={}
    with closing(sqlite3.connect(path.as_uri()+"?mode=ro",uri=True,timeout=5)) as db:
        db.execute("BEGIN")
        for key,table in {"categories":"part_partcategory",**p2.TABLES}.items():
            rows=db.execute("SELECT * FROM "+table+" ORDER BY id").fetchall()
            data=json.dumps(rows,ensure_ascii=True,separators=(",",":"),allow_nan=False,
                            default=lambda v:{"bytes_sha256":sha256(v).hexdigest()} if isinstance(v,bytes) else None)
            result[key]={"count":len(rows),"sha256":sha256(data.encode()).hexdigest()}
    return result

def changed(before,after):
    p2.require(set(before)==set(after),"state-keys")
    return sorted(k for k in before if before[k]!=after[k])

def run():
    task8=p2.sanitizer()
    core=task8.load_core()
    ids=p2.read_json(Path(os.environ["RUNNER_TEMP"])/"p2-ids.json")
    p2.validate_bindings(ids)
    output=ROOT/".upstream/p2-media-candidates"
    output.mkdir(parents=True,exist_ok=False,mode=0o700)
    clients={a:core.client() for a in ("superuser","readonly","restricted","anonymous")}
    for role in ("superuser","readonly","restricted"):
        task8.login(core,clients[role],"p2-"+("admin" if role=="superuser" else role))
    admin=clients["superuser"]
    route="/api/attachment/"
    hashes={}
    for parent,key in PARENTS.items():
        print("p2s-media-"+parent+": begin",flush=True)
        before=row_hashes()
        name="p2-"+parent+"-probe.txt"
        response=admin.post(core.BASE+route,headers={"X-CSRFToken":admin.cookies.get("csrftoken")},
                            data={"model_type":parent,"model_id":str(ids[key]),"comment":"P2 synthetic"},
                            files={"attachment":(name,PAYLOAD,"text/plain")},timeout=30,allow_redirects=False)
        p2.require(response.status_code==201,"media-upload-status")
        data=response.json(); pk=data.get("pk")
        p2.require(type(pk) is int and pk>0 and data.get("model_type")==parent and data.get("model_id")==ids[key],"media-parent")
        p2.require(data.get("file_size")==len(PAYLOAD),"media-size")
        path=media_path(data.get("attachment"),core.BASE)
        detail=route+str(pk)+"/"
        post=row_hashes()
        p2.require(changed(before,post)==["attachments"] and post["attachments"]["count"]==before["attachments"]["count"]+1,"media-upload-state")
        results={}
        for actor,client in clients.items():
            meta,_=core.exchange(client,"GET",detail)
            file=client.get(core.BASE+path,timeout=30,allow_redirects=False)
            p2.require(meta.status_code in (200,401,403,404) and file.status_code in (200,302,401,403,404),"media-read-status")
            exact=file.content==PAYLOAD if file.status_code==200 else False
            p2.require(file.status_code!=200 or exact,"media-bytes")
            mime=file.headers.get("Content-Type","").split(";")[0]
            results[actor]={"metadata_status":meta.status_code,"media_status":file.status_code,"bytes_match":exact,
                            "size":len(file.content) if exact else None,"sha256":sha256(file.content).hexdigest() if exact else None,
                            "content_type":mime if mime in ("text/plain","application/octet-stream") else "[REDACTED]",
                            "content_disposition_present":"Content-Disposition" in file.headers}
        p2.require(results["superuser"]["metadata_status"]==200 and results["superuser"]["bytes_match"],"media-admin-read")
        head=admin.head(core.BASE+path,timeout=30,allow_redirects=False)
        p2.require(head.status_code in (200,405),"media-head")
        p2.require(row_hashes()==post,"media-read-state")
        deleted,_=core.exchange(admin,"DELETE",detail)
        p2.require(deleted.status_code==204,"media-delete-status")
        missing,_=core.exchange(admin,"GET",detail)
        file=admin.get(core.BASE+path,timeout=30,allow_redirects=False)
        p2.require(missing.status_code==404 and file.status_code!=200,"media-after-delete")
        p2.require(row_hashes()==before,"media-delete-state")
        cid="p2s-media-"+parent
        result={"id":cid,"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],"source":"github-actions-"+os.environ["GITHUB_RUN_ID"],
                "review_status":"Pending review","parent":parent,"parent_id":ids[key],"upload_status":201,"multipart":True,
                "file_size":len(PAYLOAD),"fixture_sha256":sha256(PAYLOAD).hexdigest(),"reads":results,
                "head_status":head.status_code,"delete_status":204,"metadata_after_delete":404,"media_after_delete":file.status_code,
                "domain_rows_equal_after_lifecycle":True,"oracle":"django-debug-no-production-proxy"}
        out=output/(cid+".json")
        with out.open("x",encoding="utf-8") as f:
            f.write(p2.safe_serialization(result,[core.PASSWORD,*[c.value for cl in clients.values() for c in cl.cookies]]))
        hashes[cid]=sha256(out.read_bytes()).hexdigest()
        print(cid+": recorded",flush=True)
    p2.require(set(hashes)=={"p2s-media-"+p for p in PARENTS},"media-completeness")
    (output.parent/"p2-media-digest.json").write_text(json.dumps({"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],"count":len(hashes),"sha256":hashes},sort_keys=True,indent=2)+"\n")

if __name__=="__main__":
    try:
        run()
    except Exception as exc:
        print("P2 media diagnostic: "+p2.failure_code(exc),flush=True)
        raise SystemExit("Media discovery incomplete; no raw data printed.")
