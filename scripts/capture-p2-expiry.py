"""Observe a real session expiring naturally under an isolated five-second TTL.

No logout, session deletion, session-record modification or credential export.
An aggregate read-only SQLite check verifies an expired server session exists.
"""
from contextlib import closing
from hashlib import sha256
import importlib.util
import json
import os
from pathlib import Path
import sqlite3
import time

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location("capture",ROOT/"scripts/capture-p2-catalog.py")
p2=importlib.util.module_from_spec(spec)
spec.loader.exec_module(p2)

def counts():
    path=Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    p2.require(path.parent==Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(),"isolated-db")
    with closing(sqlite3.connect(path.as_uri()+"?mode=ro",uri=True,timeout=5)) as db:
        total,past=db.execute("SELECT COUNT(*), COALESCE(SUM(CASE WHEN datetime(expire_date)<=datetime('now') THEN 1 ELSE 0 END),0) FROM django_session").fetchone()
    return total,past

def run():
    task8=p2.sanitizer()
    core=task8.load_core()
    core.BASE="http://127.0.0.1:8001"
    ids=p2.read_json(Path(os.environ["RUNNER_TEMP"])/"p2-ids.json")
    client=core.client()
    initial=counts()
    task8.login(core,client,"p2-admin")
    route="/api/part/category/"+str(ids["category"])+"/"
    response,_=core.exchange(client,"GET",route)
    p2.require(response.status_code==200,"expiry-pre-status")
    live=counts()
    p2.require(live[0]>initial[0] and live[0]-live[1]>=1,"expiry-session-created")
    state=p2.snapshot()
    time.sleep(7)
    after_deadline=counts()
    p2.require(after_deadline[1]>initial[1],"expiry-server-deadline")
    response,_=core.exchange(client,"GET",route)
    p2.require(response.status_code==401 and p2.snapshot()==state,"expiry-denied")
    record={"id":"p2s-session-expired","upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],
            "source":"github-actions-"+os.environ["GITHUB_RUN_ID"],"review_status":"Pending review",
            "test_ttl_seconds":5,"actual_login":True,"pre_status":200,"expired_server_row_observed":True,
            "elapsed_seconds_at_least":7,"logout_used":False,"session_database_modified_by_probe":False,
            "status":401,"scoped_snapshot_unchanged":True,
            "limitations":"Natural client and server expiry under shortened isolated TTL; not a manual replay of an expired cookie or the production default duration."}
    output=ROOT/".upstream/p2-expiry-candidates"
    output.mkdir(mode=0o700,parents=True,exist_ok=False)
    path=output/"p2s-session-expired.json"
    path.write_text(p2.safe_serialization(record,[core.PASSWORD,*[c.value for c in client.cookies]]),encoding="utf-8")
    (output/"sha256.txt").write_text(sha256(path.read_bytes()).hexdigest()+"  "+path.name+"\n",encoding="ascii")
    print("p2s-session-expired: actual short-TTL expiry observed",flush=True)

if __name__=="__main__":
    try:
        run()
    except Exception as exc:
        print("P2 expiry diagnostic: "+p2.failure_code(exc),flush=True)
        raise SystemExit("Expiry discovery incomplete; no raw data printed.")
