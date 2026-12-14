import importlib.util
from pathlib import Path
import unittest

path = Path(__file__).resolve().parents[2] / "scripts/capture-task8-compatibility.py"
spec = importlib.util.spec_from_file_location("task8", path)
capture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(capture)

class CaptureSanitizationTests(unittest.TestCase):
    def test_settings_values_are_never_exported(self):
        payload = [{"key": "MAIL_PASSWORD", "value": "secret", "default": 123456,
                    "label": "private", "hidden": True}]
        result = capture.scrub(payload, settings=True)
        self.assertEqual(result[0]["key"], "MAIL_PASSWORD")
        self.assertEqual(result[0]["value"], capture.REDACTED)
        self.assertEqual(result[0]["default"], capture.REDACTED)
        self.assertEqual(result[0]["label"], capture.REDACTED)
        self.assertTrue(result[0]["hidden"])

    def test_nested_credentials_unknown_strings_and_keys(self):
        payload = {"nested": {"session_id": "opaque-secret", "password": "another",
                              "name": "unknown", "https://private.invalid": "secret"}}
        result = capture.scrub(payload)["nested"]
        self.assertEqual(result["session_id"], capture.REDACTED)
        self.assertEqual(result["password"], capture.REDACTED)
        self.assertEqual(result["name"], capture.REDACTED)
        self.assertNotIn("https://private.invalid", result)

    def test_known_text_does_not_authorize_sensitive_fields(self):
        self.assertEqual(capture.scrub({"authorization": "GET"})["authorization"], capture.REDACTED)
        self.assertEqual(capture.scrub({"method": "GET"})["method"], "GET")
        self.assertEqual(capture.scrub({"default": 12})["default"], 12)
