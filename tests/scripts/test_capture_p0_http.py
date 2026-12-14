"""Regression tests for redaction-safe capture diagnostics (no live server)."""
import importlib.util
import os
from pathlib import Path
import sqlite3
import tempfile
import unittest
from unittest.mock import patch

import requests

PATH = Path(__file__).resolve().parents[2] / "scripts" / "capture-p0-http.py"
spec = importlib.util.spec_from_file_location("capture_p0_http", PATH)
core = importlib.util.module_from_spec(spec)
with patch.dict(os.environ, {"GITHUB_RUN_ID": "unit-test", "P0_CAPTURE_PASSWORD": "synthetic-unit-test", "P0_CAPTURE_PART_ID": "1"}):
    spec.loader.exec_module(core)


def response(status, content):
    res = requests.Response()
    res.status_code = status
    res._content = content
    res.encoding = "utf-8"
    return res


class CaptureDiagnosticTests(unittest.TestCase):
    def test_cookie_parser_selects_only_named_cookie(self):
        self.assertEqual(core.cookie_value("csrftoken=synthetic; sessionid=mock-key", "sessionid"), "mock-key")
        self.assertIsNone(core.cookie_value("csrftoken=synthetic", "sessionid"))
        self.assertIsNone(core.cookie_value(None, "sessionid"))

    def test_session_row_state_is_read_only(self):
        with tempfile.TemporaryDirectory() as folder:
            db_path = Path(folder) / "session.sqlite3"
            self.assertEqual(core.session_row_state(db_path, "mock-key"), "unavailable")
            self.assertFalse(db_path.exists())
            with sqlite3.connect(db_path) as db:
                db.execute("CREATE TABLE django_session (session_key TEXT PRIMARY KEY)")
                db.execute("INSERT INTO django_session VALUES (?)", ("mock-key",))
            self.assertEqual(core.session_row_state(db_path, "mock-key"), "present")
            self.assertEqual(core.session_row_state(db_path, "missing"), "missing")
            self.assertEqual(core.session_row_state(db_path, None), "not-sent")
            self.assertEqual(core.session_row_state(db_path, "' OR 1=1 --"), "missing")

    def test_auth_failure_categories_never_return_arbitrary_body_text(self):
        for status, payload, expected in [
            (401, b'{"id":"mfa_register","error":"private value"}', "mfa-registration-required"),
            (401, b'{"detail":"Authentication credentials were not provided."}', "drf-not-authenticated"),
            (403, b'{"detail":"You do not have permission to perform this action."}', "drf-permission-denied"),
            (403, b'{"detail":"CSRF failed: private value"}', "csrf-denied"),
            (401, b'{"meta":{"is_authenticated":false}}', "allauth-anonymous"),
            (401, b'Unauthorized', "plain-unauthorized"),
            (401, b'private opaque value', "non-json"),
            (401, b'{"detail":"private opaque value"}', "other-json"),
            (401, b'[]', "other-json"),
            (200, b'private opaque value', "none"),
        ]:
            with self.subTest(expected=expected):
                self.assertEqual(core.failure_class(response(status, payload)), expected)

    def test_real_session_followup_requires_auth_and_revocation(self):
        def session(authenticated):
            return response(200 if authenticated else 401,
                            b'{"meta":{"is_authenticated":true}}' if authenticated
                            else b'{"meta":{"is_authenticated":false}}')

        def scenarios():
            return [
                session(True), response(200, b''),
                response(200, b'{"is_superuser":true,"roles":{"part":["change"]}}'),
                session(False), session(False),
            ]

        for index, invalid in [
            (0, session(False)), (1, response(401, b'')),
            (2, response(200, b'{"is_superuser":false,"roles":{}}')),
            (3, session(True)), (4, session(True)),
        ]:
            with self.subTest(index=index):
                results = scenarios()
                results[index] = invalid
                with patch.object(core, "exchange", side_effect=[(r, {}) for r in results]):
                    self.assertFalse(core.verify_real_session_followup(core.client()))
        with patch.object(core, "exchange", side_effect=[(r, {}) for r in scenarios()]) as exchanges:
            self.assertTrue(core.verify_real_session_followup(core.client()))
            self.assertEqual([call.args[1:3] for call in exchanges.call_args_list],
                             [("GET", core.SESSION), ("GET", "/auth/"),
                              ("GET", "/api/user/me/?roles=true"), ("DELETE", core.SESSION),
                              ("GET", core.SESSION)])
