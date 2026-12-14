"""Capture real HTTP exchanges against the loopback pinned upstream CI instance.

Only synthetic users/data. No raw payloads or credentials are printed.
The HAR importer produces review candidates, never final fixtures.
"""
import datetime
import json
import os
import re
from pathlib import Path
import subprocess
import tempfile

import requests

ROOT = Path(__file__).resolve().parents[1]
BASE = "http://127.0.0.1:8000"
SESSION = "/api/auth/v1/auth/session"
LOGIN = "/api/auth/v1/auth/login"
SOURCE = "github-actions-" + os.environ["GITHUB_RUN_ID"]
PASSWORD = os.environ["P0_CAPTURE_PASSWORD"]
PART = int(os.environ["P0_CAPTURE_PART_ID"])

def require(condition, case):
    if not condition:
        raise RuntimeError("Unexpected upstream outcome: " + case)

def client():
    s = requests.Session()
    s.trust_env = False
    s.headers.update({"Accept": "application/json", "Accept-Language": "en", "Origin": BASE, "Referer": BASE + "/"})
    return s

def exchange(s, method, route, body=None):
    start = datetime.datetime.now(datetime.timezone.utc).isoformat(timespec='milliseconds')
    csrf = s.cookies.get("csrftoken")
    extra = {"X-CSRFToken": csrf} if csrf else {}
    res = s.request(method, BASE + route, json=body, headers=extra, timeout=30, allow_redirects=False)
    print(f"HTTP {method} {route}: {res.status_code}; CSRF header present={bool(csrf)}", flush=True)
    if res.status_code >= 500:
        # Django DEBUG HTML may contain secrets. Only extract a restricted type.
        match = re.search(r'<th>Exception Type:</th>\s*<td>([A-Za-z_][A-Za-z0-9_]{0,79})</td>', res.text)
        if match:
            print("Upstream exception type:", match.group(1), flush=True)
    if route == LOGIN and res.status_code != 200:
        try:
            data = res.json()
            # Only fixed safe classifications, never raw messages/response.
            codes = {e.get("code") for e in data.get("errors", []) if isinstance(e, dict)}
            for code in ("email_verification", "invalid_login", "invalid_credentials", "password_mismatch", "required", "invalid", "too_many_requests"):
                if code in codes:
                    print("Login error classification:", code, flush=True)
            flows = data.get("data", {}).get("flows", [])
            for flow in ("verify_email", "login", "mfa_authenticate", "mfa_login_webauthn"):
                if any(isinstance(item, dict) and item.get("id") == flow for item in flows):
                    print("Login flow:", flow, flush=True)
        except (ValueError, TypeError, AttributeError):
            pass
    def header_list(h):
        return [{"name": k, "value": v} for k,v in h.items()]
    req = {"url":res.request.url, "method":res.request.method, "headers":header_list(res.request.headers)}
    if res.request.body is not None:
        raw = res.request.body
        req["postData"]={"text":raw.decode() if isinstance(raw,bytes) else raw}
    rh = header_list(res.headers)
    entry = {"startedDateTime":start, "request":req, "response":{"status":res.status_code,"headers":rh,"content":{"text":res.text}}}
    return res, entry

def auth_state(res, expected):
    try:
        return res.json()["meta"]["is_authenticated"] is expected
    except (KeyError, TypeError, ValueError):
        return False

def save(case, role, pre, entry, assertions=()):
    raw = None
    try:
        # tempfile creates a unique mode-0600 file atomically; never unlink
        # an existing HAR from another capture if creating ours fails.
        with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=ROOT / ".upstream",
                                         prefix="p0-http-", suffix=".har", delete=False) as out:
            raw = Path(out.name)
            json.dump({"log":{"entries":[entry]}},out)
        subprocess.run(["node",str(ROOT/"scripts/import-contract-har.mjs"),str(raw),"0",case,role,pre,SOURCE],cwd=ROOT,check=True)
        group="boot-auth" if case.startswith("auth-") else "part-form"
        candidate=ROOT/".upstream"/"contract-candidates"/group/(case+".json")
        f=json.loads(candidate.read_text(encoding="utf-8"))
        f["domain_assertions"]=list(assertions)
        candidate.write_text(json.dumps(f,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
        print("Captured candidate:",case,flush=True)
    finally:
        if raw is not None:
            raw.unlink(missing_ok=True)

def seeded_client(role):
    s = client()
    values = json.loads((Path(os.environ["RUNNER_TEMP"]) / "p0-sessions.json").read_text())
    s.cookies.set(values["cookie_name"], values[role], domain="127.0.0.1", path="/")
    return s

def capture():
    admin=client()
    res,e=exchange(admin,"GET","/api/")
    require(res.status_code==200 and res.json().get("version")=="1.7.6","auth-bootstrap-01")
    save("auth-bootstrap-01","anonymous","clean isolated SQLite; English locale; no worker; synthetic data",e)
    res,e=exchange(admin,"GET",SESSION)
    require(res.status_code==401 and auth_state(res,False),"auth-session-anonymous-01")
    save("auth-session-anonymous-01","anonymous","fresh browser-equivalent HTTP session; no credentials",e,["Session is not authenticated"])
    res,e=exchange(admin,"POST",LOGIN,{"username":"p0-admin","password":PASSWORD})
    login_ok = res.status_code == 200 and auth_state(res,True)
    login_flow_ok = False
    if login_ok:
        save("auth-login-01","superuser","synthetic superuser; obtained CSRF cookie from session GET",e,["Session becomes authenticated"])
        res,e=exchange(admin,"GET",SESSION)
        if res.status_code==200 and auth_state(res,True):
            save("auth-session-01","superuser","logged in with synthetic account",e,["Session is authenticated"])
            # Retain the actual post-login sequence as a distinct diagnostic.
            roles,_=exchange(admin,"GET","/api/user/me/roles/")
            collection,_=exchange(admin,"OPTIONS","/api/part/")
            detail,_=exchange(admin,"OPTIONS","/api/part/"+str(PART)+"/")
            login_flow_ok = (roles.status_code==200 and collection.status_code==200
                             and detail.status_code==200 and "PUT" in detail.json().get("actions",{}))
        if not login_flow_ok:
            print("Actual HTTP login-to-Part flow did not pass; independent captures will not replace this evidence.", flush=True)
    else:
        print("Login failed; login/session candidates are missing, not replaced by seeded sessions.", flush=True)
    # Reproduce the other documented cases with the explicitly seeded session,
    # independently of the login-to-Part flow. This cannot turn that flow green.
    admin = seeded_client("admin")
    session_pre = "synthetic account with a server-side Django session seeded in isolated database (not a successful HTTP login)"
    res,_=exchange(admin,"GET",SESSION)
    require(res.status_code==200 and auth_state(res,True),"independent admin seeded session")
    res,e=exchange(admin,"GET","/api/user/me/roles/")
    require(res.status_code==200,"auth-roles-01")
    save("auth-roles-01","superuser",session_pre,e)
    res,e=exchange(admin,"OPTIONS","/api/part/")
    require(res.status_code==200 and "POST" in res.json().get("actions",{}),"part-form-options-01")
    save("part-form-options-01","superuser",session_pre+"; Part add permission; English locale",e)
    res,e=exchange(admin,"OPTIONS","/api/part/"+str(PART)+"/")
    require(res.status_code==200 and "PUT" in res.json().get("actions",{}),"part-form-edit-options-01")
    save("part-form-edit-options-01","superuser",session_pre+"; existing synthetic Part "+str(PART)+"; edit permission",e)
    stale=client()
    stale.cookies.update(admin.cookies)
    res,e=exchange(admin,"DELETE",SESSION)
    require(res.status_code==401 and auth_state(res,False),"auth-logout-01")
    save("auth-logout-01","superuser",session_pre+"; stale cookie retained in separate in-memory client",e,["Subsequent request with prior session must be unauthenticated; see auth-expired-01"])
    res,e=exchange(stale,"GET",SESSION)
    require(res.status_code==401 and auth_state(res,False),"auth-expired-01")
    save("auth-expired-01","revoked-session",session_pre+"; prior cookie replayed after logout; revocation rather than wall-clock expiry",e,["Revoked session is not authenticated"])
    limited=seeded_client("restricted")
    res,_=exchange(limited,"GET",SESSION)
    require(res.status_code==200 and auth_state(res,True),"restricted seeded session")
    restricted_pre = "authenticated synthetic user without Part add permission; server-side Django session seeded, not HTTP login"
    res,e=exchange(limited,"OPTIONS","/api/part/")
    require(res.status_code==403 or (res.status_code==200 and isinstance(res.json().get("actions"),dict) and "POST" not in res.json()["actions"]),"part-form-permission-01")
    save("part-form-permission-01","restricted",restricted_pre,e,["Cannot obtain permitted POST metadata"])
    if not login_flow_ok:
        raise RuntimeError("Unexpected upstream outcome: actual login-to-Part flow (independent cases attempted)")

if __name__=="__main__":
    # Do not print exception payloads, raw response bodies or server credentials.
    try:
        capture()
    except Exception as error:
        if isinstance(error, RuntimeError) and str(error).startswith('Unexpected upstream outcome: '):
            print(str(error), flush=True)
        raise SystemExit("Live capture failed; last completed case is listed above. No raw payloads printed.")
