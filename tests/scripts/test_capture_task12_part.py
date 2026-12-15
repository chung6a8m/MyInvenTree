import importlib.util
from pathlib import Path
import sys
import unittest

scripts = Path(__file__).resolve().parents[2] / "scripts"
sys.path.insert(0, str(scripts))
spec = importlib.util.spec_from_file_location("t12", scripts / "capture-task12-part.py")
t12 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(t12)

class PartCaptureTests(unittest.TestCase):
    def setUp(self):
        self.before = {"parts": {1: {"name": "A"}}, "other": {"stock": {"count": 0}}}

    def test_create_and_rejection(self):
        after = {"parts": {1: {"name": "A"}, 2: {"name": "B"}}, "other": self.before["other"]}
        t12.verify_state(self.before, after, "create", 201, 2)
        for operation, status in (("read", 200), ("create", 400)):
            with self.assertRaises(t12.p2.CaptureError):
                t12.verify_state(self.before, after, operation, status, 2)

    def test_unrelated_part_change(self):
        after = {"parts": {1: {"name": "changed"}, 2: {"name": "B"}}, "other": self.before["other"]}
        with self.assertRaises(t12.p2.CaptureError):
            t12.verify_state(self.before, after, "create", 201, 2)

    def test_effect_allowlist(self):
        after = {"parts": {1: {"name": "A"}, 2: {"name": "B"}}, "other": {"stock": {"count": 1}}}
        with self.assertRaises(t12.p2.CaptureError):
            t12.verify_state(self.before, after, "create", 201, 2)
        t12.verify_state(self.before, after, "create", 201, 2, ("stock",))

    def test_update_and_delete(self):
        after = {"parts": {1: {"name": "B"}}, "other": self.before["other"]}
        t12.verify_state(self.before, after, "update", 200, 1)
        with self.assertRaises(t12.p2.CaptureError):
            t12.verify_state(self.before, after, "update", 403, 1)
        t12.verify_state(self.before, {"parts": {}, "other": self.before["other"]}, "delete", 204, 1)

    def test_query_and_id_bounds(self):
        with self.assertRaises(t12.p2.CaptureError):
            t12.query(t12.PART, token="secret")
        with self.assertRaises(t12.p2.CaptureError):
            t12.detail(9007199254740992)
        self.assertEqual(t12.query(t12.PART, category="null", cascade="false"), "/api/part/?category=null&cascade=false")
