"""Task 7 live capture against the pinned, isolated upstream.

Review candidates only: never copy these automatically into the P0 fixtures.
Only known synthetic values, structural JSON and selected cookie attributes
are retained. Raw response bodies, passwords and cookie/token values never
leave process memory. Run only in the dedicated synthetic CI environment.
"""
import argparse
from contextlib import closing
from datetime import datetime, timedelta, timezone
from http.cookies import SimpleCookie, CookieError
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import http.client
import json
import os
from pathlib import Path
import re
import sqlite3
import ssl
import subprocess
import threading
import requests

ROOT = Path(__file__).resolve().parents[1]
PIN = "0a803ef22a736a479439a73d4776ed26abb59924"
SESSION = "/api/auth/v1/auth/session"
LOGIN = "/api/auth/v1/auth/login"
CONFIG = "/api/auth/v1/config"
ROLES = "/api/user/me/roles/"
ME = "/api/user/me/?roles=true"
REDACTED = "[REDACTED]"
MISSING = object()
# Unknown text is deliberately redacted; a new fixed error message requires
# source audit/review before it can be retained. Never retain HTML/debug pages.
SAFE_TEXT = frozenset({
    "", "username", "email", "password", "login", "signup", "verify_email",
    "mfa_login_webauthn", "mfa_authenticate", "mfa_register", "reauthenticate",
    "reset_password", "login_by_code", "verify_login_code", "totp", "webauthn",
    "recovery_codes", "add", "change", "delete", "view", "p0-admin", "p0-restricted",
    "p0-admin@example.invalid", "p0-restricted@example.invalid", "invalid_login",
    "invalid_credentials", "required", "invalid", "too_many_requests", "password_mismatch",
    "email_verification", "Unauthorized", "Forbidden", "OK",
    "Authentication credentials were not provided.",
    "You do not have permission to perform this action.",
    "The username and/or password you specified are not correct.",
    "The email address and/or password you specified are not correct.",
    "This field is required.",
})
SENSITIVE = re.compile(r"^(authorization|cookie|setcookie|password[12]?|passwd|secret|clientsecret|apikey|privatekey|token|accesstoken|refreshtoken|idtoken|csrftoken|xcsrftoken|sessionid|sessiontoken|xsessiontoken|otp|credentials?)$", re.I)
KEY = re.compile(r"^[a-zA-Z][a-zA-Z0-9_.-]{0,63}$")
PERMISSION_VERBS = {"add", "change", "delete", "view"}


def require(condition, case):
    if not condition:
        raise RuntimeError("Unexpected upstream outcome: " + case)


def scrub(value, path=()):
    if isinstance(value, dict):
        result = {}
        for key, val in value.items():
            if not isinstance(key, str) or not KEY.fullmatch(key):
                raise ValueError("Unexpected JSON key shape")
            # Upstream permission-model keys can themselves be named token.
            if path and path[-1] in ("permissions", "roles") and isinstance(val, list) and all(
                isinstance(x, str) and x in PERMISSION_VERBS for x in val
            ):
                result[key] = val
            elif SENSITIVE.fullmatch(re.sub(r"[^a-zA-Z0-9]", "", key)):
                result[key] = REDACTED
            else:
                result[key] = scrub(val, (*path, key))
        return result
    if isinstance(value, list):
        return [scrub(item, path) for item in value]
    if isinstance(value, str):
        return value if value in SAFE_TEXT else REDACTED
    if value is None or isinstance(value, (bool, int, float)):
        return value
    raise ValueError("Unexpected JSON type")


def cookie_attributes(headers):
    """Never serialize morsel.value or arbitrary extension attribute values."""
    output = []
    for header in headers:
        cookie = SimpleCookie()
        try:
            cookie.load(header)
        except CookieError:
            raise ValueError("Unexpected Set-Cookie syntax") from None
        if not cookie:
            raise ValueError("Could not parse Set-Cookie")
        for name, morsel in cookie.items():
            if name not in ("sessionid", "csrftoken"):
                continue
            age = morsel["max-age"]
            expires = morsel["expires"]
            domain = morsel["domain"]
            path = morsel["path"]
            samesite = morsel["samesite"].lower()
            output.append({
                "name": name, "value_redacted": True,
                "http_only": bool(morsel["httponly"]),
                "secure": bool(morsel["secure"]),
                "same_site": samesite if samesite in ("", "lax", "strict", "none") else REDACTED,
                "path": path if path in ("", "/") else REDACTED,
                "domain": domain if domain in ("", "localhost", "127.0.0.1") else REDACTED,
                "max_age": int(age) if re.fullmatch(r"-?\d{1,12}", age) else None,
                "expires_present": bool(expires),
                "expires": expires if re.fullmatch(r"[A-Za-z]{3}, \d{2} [A-Za-z]{3} \d{4} \d{2}:\d{2}:\d{2} GMT", expires) else None,
                "deletion": not bool(morsel.value) or age == "0",
            })
    return output


class LoopbackTlsProxy(BaseHTTPRequestHandler):
    """Actual TLS termination; fixed loopback backend, no request logging."""
    def log_message(self, *_args):
        pass

    def forward(self):
        upstream = http.client.HTTPConnection("127.0.0.1", 8000, timeout=30)
        try:
            n = int(self.headers.get("Content-Length", "0"))
            if n < 0 or n > 65536 or not self.path.startswith("/") or self.path.startswith("//"):
                self.send_error(400)
                return
            allowed = {"host", "accept", "accept-language", "cookie", "content-type",
                       "content-length", "origin", "referer", "x-csrftoken", "user-agent"}
            headers = {k: v for k, v in self.headers.items() if k.lower() in allowed}
            headers["X-Forwarded-Proto"] = "https"
            upstream.request(self.command, self.path, body=self.rfile.read(n) if n else None, headers=headers)
            response = upstream.getresponse()
            data = response.read()
            self.send_response_only(response.status)
            for key, value in response.getheaders():
                if key.lower() not in {"connection", "transfer-encoding", "content-length", "keep-alive"}:
                    self.send_header(key, value)
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)
        except (OSError, http.client.HTTPException, ValueError):
            # Never emit exception messages containing raw headers.
            self.close_connection = True
        finally:
            upstream.close()

    do_GET = do_POST = do_DELETE = do_OPTIONS = forward


def csrf_token(client):
    return client.cookies.get("csrftoken")


def authenticated(response):
    try:
        return response.json().get("meta", {}).get("is_authenticated") is True
    except (ValueError, AttributeError):
        return False


class Capture:
    def __init__(self, transport, cert=None):
        self.transport = transport
        self.base = "https://127.0.0.1:8443" if transport == "https" else "http://127.0.0.1:8000"
        self.cert = cert
        self.output = ROOT / ".upstream" / "task7-auth-candidates" / transport
        self.output.mkdir(parents=True, exist_ok=False, mode=0o700)
        self.password = os.environ["P0_CAPTURE_PASSWORD"]
        self.part = int(os.environ["P0_CAPTURE_PART_ID"])
        self.source = "github-actions-" + os.environ["GITHUB_RUN_ID"]

    def client(self):
        client = requests.Session()
        client.trust_env = False
        if self.cert:
            client.verify = self.cert
        client.headers.update({"Accept": "application/json", "Accept-Language": "en",
                               "Origin": self.base, "Referer": self.base + "/"})
        return client

    def exchange(self, case, client, method, route, role, *, body=None, csrf=MISSING,
                 origin=None, note=None):
        token = csrf_token(client) if csrf is MISSING else csrf
        headers = {"X-CSRFToken": token} if token else {}
        if origin is not None:
            headers["Origin"] = origin
        before = client.cookies.get("sessionid")
        csrf_before = csrf_token(client)
        response = client.request(method, self.base + route, headers=headers, json=body,
                                  timeout=30, allow_redirects=False)
        after = client.cookies.get("sessionid")
        try:
            payload = scrub(response.json())
            kind = "json"
        except requests.exceptions.JSONDecodeError:
            text = response.text.strip()
            payload = text if text in ("", "Unauthorized", "Forbidden", "OK") else REDACTED
            kind = "text" if "text/plain" in response.headers.get("Content-Type", "") else "non-json"
        candidate = {
            "case": case, "review_status": "Pending review",
            "upstream": {"tag": "1.7.6", "sha": PIN},
            "source": self.source, "transport": self.transport,
            "captured_at": datetime.now(timezone.utc).isoformat(),
            "request": {"method": method, "path": route, "role": role,
                        "body_fields": sorted(body) if body else [],
                        "csrf_header_present": bool(token), "csrf_cookie_present": bool(csrf_before),
                        "session_cookie_present": bool(before),
                        "origin": "same-origin" if origin is None else "foreign"},
            "response": {
                "status": response.status_code, "body_kind": kind, "body": payload,
                "cookie_attributes": cookie_attributes(response.raw.headers.getlist("Set-Cookie")),
                "session_cookie_changed": before != after,
                "csrf_cookie_changed": csrf_before != csrf_token(client),
                "session_cookie_present_after": bool(after),
                "csrf_cookie_present_after": bool(csrf_token(client)),
                "cache_control": response.headers.get("Cache-Control", "") if
                    response.headers.get("Cache-Control", "") == "max-age=0, no-cache, no-store, must-revalidate, private" else REDACTED,
            },
            "note": note,
        }
        # Defense in depth for the only generated credential and live cookie values.
        serialized = json.dumps(candidate, indent=2, ensure_ascii=True, allow_nan=False) + "\n"
        for secret in (self.password, before, after, csrf_before, csrf_token(client), token):
            if secret and len(secret) >= 16 and secret in serialized:
                raise ValueError("Credential material detected in candidate")
        path = self.output / (case + ".json")
        with path.open("x", encoding="utf-8") as out:
            out.write(serialized)
        print(f"{self.transport} {case}: HTTP {response.status_code}", flush=True)
        require(response.status_code < 500, case)
        return response

    def login(self, client, username, label):
        result = self.exchange(label + "-prelogin", client, "GET", SESSION, "anonymous")
        require(result.status_code == 401 and bool(csrf_token(client)), label + "-prelogin")
        result = self.exchange(label + "-login", client, "POST", LOGIN, "anonymous",
                               body={"username": username, "password": self.password})
        require(result.status_code == 200 and authenticated(result)
                and bool(client.cookies.get("sessionid")), label + "-login")
        return result

    def run(self):
        anonymous = self.client()
        result = self.exchange("config-anonymous", anonymous, "GET", CONFIG, "anonymous")
        require(result.status_code == 200, "config-anonymous")
        result = self.exchange("session-anonymous", anonymous, "GET", SESSION, "anonymous")
        require(result.status_code == 401 and not authenticated(result), "session-anonymous")
        for name, route in (("auth-check", "/auth/"), ("roles", ROLES), ("me", ME)):
            result = self.exchange(name + "-anonymous", anonymous, "GET", route, "anonymous")
            require(result.status_code in (401, 403), name + "-anonymous")

        result = self.exchange("invalid-password", anonymous, "POST", LOGIN, "anonymous",
                               body={"username": "p0-admin", "password": self.password + "-incorrect"})
        require(result.status_code in (400, 401, 403) and not authenticated(result), "invalid-password")
        admin = self.client()
        self.login(admin, "p0-admin", "admin")
        for name, route in (("session", SESSION), ("auth-check", "/auth/"),
                            ("roles", ROLES), ("me", ME), ("config", CONFIG)):
            result = self.exchange(name + "-authenticated", admin, "GET", route, "superuser")
            require(result.status_code == 200, name + "-authenticated")
        # Source-audited allauth LoginView: valid credentials on an existing
        # authenticated browser session yield 409 rather than switching actors.
        # Preserve the original session and check that it still resolves as admin.
        previous = admin.cookies.get("sessionid")
        result = self.exchange("authenticated-login-conflict", admin, "POST", LOGIN, "superuser",
                               body={"username": "p0-restricted", "password": self.password})
        require(result.status_code == 409 and result.json().get("status") == 409
                and admin.cookies.get("sessionid") == previous, "authenticated-login-conflict")
        result = self.exchange("conflict-session-retained", admin, "GET", SESSION, "superuser")
        require(result.status_code == 200 and authenticated(result)
                and result.json().get("data", {}).get("user", {}).get("username") == "p0-admin",
                "conflict-session-retained")
        restricted = self.client()
        self.login(restricted, "p0-restricted", "restricted")
        result = self.exchange("roles-restricted", restricted, "GET", ROLES, "restricted")
        require(result.status_code == 200, "roles-restricted")
        result = self.exchange("me-restricted", restricted, "GET", ME, "restricted")
        require(result.status_code == 200, "me-restricted")
        result = self.exchange("part-denied", restricted, "OPTIONS", "/api/part/", "restricted")
        require(result.status_code == 403, "part-denied")

        for label, csrf, origin in (("missing-csrf", None, None),
                                     ("invalid-csrf", "invalid-csrf", None),
                                     ("cross-session-header", csrf_token(restricted), None),
                                     ("invalid-origin", MISSING, "https://invalid.example.invalid")):
            result = self.exchange(label, admin, "DELETE", SESSION, "superuser",
                                   csrf=csrf, origin=origin)
            require(result.status_code == 403, label)
            result = self.exchange(label + "-session-retained", admin, "GET", SESSION, "superuser")
            require(result.status_code == 200 and authenticated(result), label + "-session-retained")

        stale = self.client()
        stale.cookies.update(restricted.cookies)
        result = self.exchange("logout", restricted, "DELETE", SESSION, "restricted")
        require(result.status_code == 401 and not authenticated(result), "logout")
        result = self.exchange("revoked-replay", stale, "GET", SESSION, "revoked-session")
        require(result.status_code == 401 and not authenticated(result), "revoked-replay")

        malformed = self.client()
        malformed.cookies.set("sessionid", "malformed!", domain="127.0.0.1", path="/")
        result = self.exchange("malformed-session", malformed, "GET", SESSION, "malformed-session")
        require(result.status_code == 401 and not authenticated(result), "malformed-session")

        # Force the persisted expiry into the past in the disposable oracle;
        # keep the row and original cookie. This is not logout or revocation.
        key = admin.cookies.get("sessionid")
        db_path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
        runner = Path(os.environ["RUNNER_TEMP"]).resolve()
        require(db_path.parent == runner and db_path.is_file(), "isolated-expiry-db")
        now = datetime.now(timezone.utc).replace(tzinfo=None)
        past = now - timedelta(seconds=60)
        with closing(sqlite3.connect(db_path.as_uri() + "?mode=rw", uri=True, timeout=10)) as db:
            with db:
                row = db.execute("SELECT expire_date FROM django_session WHERE session_key = ?", (key,)).fetchone()
                require(row is not None and datetime.fromisoformat(str(row[0])).replace(tzinfo=None) > now,
                        "active-row-before-expiry")
                cursor = db.execute("UPDATE django_session SET expire_date = ? WHERE session_key = ?",
                                    (past.isoformat(sep=" "), key))
                require(cursor.rowcount == 1, "expiry-row-update")
                require(db.execute("SELECT 1 FROM django_session WHERE session_key = ?", (key,)).fetchone()
                        is not None, "expired-row-not-deleted")
        result = self.exchange("ttl-expired", admin, "GET", SESSION, "expired-session",
                               note="Existing persisted row retained; expire_date set 60 seconds in the past on isolated SQLite, original cookie replayed; no logout.")
        require(result.status_code == 401 and not authenticated(result), "ttl-expired")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("transport", choices=("http", "https"))
    parser.add_argument("--cert")
    parser.add_argument("--key")
    args = parser.parse_args()
    proxy = None
    try:
        require(subprocess.check_output(["git", "-C", str(ROOT / ".upstream/inventree"),
                                         "rev-parse", "HEAD"], text=True).strip() == PIN, "pinned-source")
        require(not subprocess.check_output(["git", "-C", str(ROOT / ".upstream/inventree"),
                                             "status", "--porcelain"], text=True).strip(), "clean-source")
        if args.transport == "https":
            require(bool(args.cert and args.key), "tls-cert")
            proxy = ThreadingHTTPServer(("127.0.0.1", 8443), LoopbackTlsProxy)
            context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
            context.load_cert_chain(args.cert, args.key)
            proxy.socket = context.wrap_socket(proxy.socket, server_side=True)
            threading.Thread(target=proxy.serve_forever, daemon=True).start()
        Capture(args.transport, args.cert).run()
    except Exception as error:
        if isinstance(error, RuntimeError) and str(error).startswith("Unexpected upstream outcome: "):
            print(str(error), flush=True)
        raise SystemExit("Task 7 capture incomplete; only scrubbed candidates retained. No raw payloads printed.")
    finally:
        if proxy:
            proxy.shutdown()
            proxy.server_close()


if __name__ == "__main__":
    main()
