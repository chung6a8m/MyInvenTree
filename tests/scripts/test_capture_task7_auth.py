"""Offline tests for Task 7 candidate sanitization."""
import importlib.util
import json
from pathlib import Path
import unittest

SPEC = importlib.util.spec_from_file_location("capture_task7_auth", Path(__file__).resolve().parents[2] / "scripts" / "capture-task7-auth.py")
capture = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(capture)


class AuthCaptureSanitizationTests(unittest.TestCase):
    def test_cookie_attributes_keep_flags_without_values(self):
        result = capture.cookie_attributes([
            "sessionid=secret-session-value; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age=3600",
            "csrftoken=secret-csrf-value; Path=/; Secure; SameSite=Lax",
            "sessionid=; Path=/; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT",
            "unknown=secret-other-value; Path=/",
        ])
        self.assertEqual(len(result), 3)
        self.assertTrue(result[0]["http_only"])
        self.assertTrue(result[0]["secure"])
        self.assertEqual(result[0]["same_site"], "lax")
        self.assertEqual(result[0]["max_age"], 3600)
        self.assertFalse(result[1]["http_only"])
        self.assertTrue(result[2]["deletion"])
        self.assertEqual(result[2]["expires"], "Thu, 01 Jan 1970 00:00:00 GMT")
        self.assertNotIn("secret-", json.dumps(result))

    def test_scrub_nested_auth_shapes(self):
        body = {"data": {"username": "p0-admin", "password": "secret", "unknown": "opaque",
                         "meta": {"is_authenticated": True}, "flows": [{"id": "login"}]},
                "permissions": {"token": ["view"], "part": ["view", "add"]},
                "errors": [{"code": "invalid_login", "message": "unreviewed secret text"}]}
        result = capture.scrub(body)
        self.assertEqual(result["permissions"], body["permissions"])
        self.assertEqual(result["data"]["username"], "p0-admin")
        self.assertIs(result["data"]["meta"]["is_authenticated"], True)
        self.assertEqual(result["errors"][0]["code"], "invalid_login")
        self.assertEqual(result["data"]["password"], capture.REDACTED)
        self.assertEqual(result["data"]["unknown"], capture.REDACTED)
        self.assertNotIn("secret", json.dumps(result))
        self.assertNotIn("opaque", json.dumps(result))

    def test_unrecognized_cookie_extension_values_are_not_retained(self):
        result = capture.cookie_attributes(["sessionid=opaque; Path=/private-secret; Domain=secret.example.invalid; SameSite=Strict"])
        self.assertEqual(result[0]["path"], capture.REDACTED)
        self.assertEqual(result[0]["domain"], capture.REDACTED)
        self.assertEqual(result[0]["same_site"], "strict")
        self.assertNotIn("secret", json.dumps(result))

    def test_unrecognized_json_key_fails_closed(self):
        with self.assertRaises(ValueError):
            capture.scrub({"unsafe key with spaces": "opaque"})

    def test_non_permission_token_value_is_redacted(self):
        self.assertEqual(capture.scrub({"permissions": {"token": ["unrecognized"]}}),
                         {"permissions": {"token": capture.REDACTED}})
