"""Task 14 oracle helper regression, without Django/network or real data."""
import importlib.util
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))
spec = importlib.util.spec_from_file_location("task14_company_capture", ROOT / "scripts/capture-task14-company.py")
mod = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mod)

class CompanyCaptureTests(unittest.TestCase):
    def setUp(self):
        self.before = {
            "companies": {1: {"sha256":"seed", "fields":{"name":"T14 seed"}}},
            "other": {"parts":"unchanged","manufacturers":"unchanged","suppliers":"unchanged"}
        }

    def test_read_must_not_modify_domain(self):
        mod.check_state(self.before, self.before, "GET", 200)
        after = {"companies":{**self.before["companies"],2:{"sha256":"extra"}}, "other":self.before["other"]}
        with self.assertRaises(mod.p2.CaptureError):
            mod.check_state(self.before, after, "GET", 200)

    def test_rejected_write_is_atomic(self):
        after = {"companies":{1:{"sha256":"changed"}}, "other":self.before["other"]}
        with self.assertRaises(mod.p2.CaptureError):
            mod.check_state(self.before, after, "PATCH", 400, 1)

    def test_created_company_is_exactly_one_row(self):
        after = {"companies":{**self.before["companies"],2:{"sha256":"created"}}, "other":self.before["other"]}
        mod.check_state(self.before, after, "POST", 201, 2)
        with self.assertRaises(mod.p2.CaptureError):
            mod.check_state(self.before, after, "POST", 201, 3)

    def test_delete_cannot_cascade_without_explicit_review(self):
        after = {"companies":{}, "other":{**self.before["other"],"suppliers":"deleted"}}
        with self.assertRaises(mod.p2.CaptureError):
            mod.check_state(self.before, after, "DELETE", 204, 1)
        mod.check_state(self.before, after, "DELETE", 204, 1, allowed=("suppliers",))

    def test_mandatory_candidate_identity_validation(self):
        self.assertEqual(67, len(mod.EXPECTED_CASES))
        statuses = {key: 200 for key in mod.EXPECTED_CASES}
        hashes = {key: "a" * 64 for key in mod.EXPECTED_CASES}
        self.assertEqual(sorted(statuses.items()), mod.observe_inventory(statuses, hashes))
        for invalid in (
            {key: val for key, val in statuses.items() if key != "t14-create"},
            {**statuses, "t14-unknown-case": 200},
        ):
            with self.assertRaises(mod.p2.CaptureError):
                mod.observe_inventory(invalid, hashes)
        with self.assertRaises(mod.p2.CaptureError):
            mod.observe_inventory(statuses, {**hashes, "t14-create": "corrupt"})
        with self.assertRaises(mod.p2.CaptureError):
            mod.observe_inventory({**statuses, "t14-create": True}, hashes)

if __name__ == "__main__":
    unittest.main()
