"""Security and shape tests for the Task 9 public projection."""
import importlib.util
import json
from pathlib import Path
import unittest

path = Path(__file__).resolve().parents[2] / "scripts/task9-contract-projection.py"
spec = importlib.util.spec_from_file_location("projection", path)
projection = importlib.util.module_from_spec(spec)
spec.loader.exec_module(projection)

class ProjectionTests(unittest.TestCase):
    def test_settings_allowlist_and_hashes(self):
        rows = [{"key": "PART_COMPONENT", "value": True, "type": "boolean", "read_only": False},
                {"key": "INVENTREE_INSTANCE", "value": "private-sentinel", "type": "string",
                 "choices": [{"value": "private-choice", "display_name": "private-label"}]},
                {"key": "PRIVATE_PASSWORD", "value": "do-not-export"}]
        actual = projection.project_settings(rows, ["PART_COMPONENT", "INVENTREE_INSTANCE"])
        self.assertEqual(actual["PART_COMPONENT"]["value"], True)
        self.assertEqual(actual["INVENTREE_INSTANCE"]["value"], {"sha256": projection.digest("private-sentinel")})
        for secret in ["PRIVATE_PASSWORD", "do-not-export", "private-sentinel", "private-choice", "private-label"]:
            self.assertNotIn(secret, json.dumps(actual))

    def test_missing_or_duplicate_selected_key_fails(self):
        row = {"key": "PART_COMPONENT", "value": True}
        for rows in [[], [row, row]]:
            with self.assertRaises(ValueError):
                projection.project_settings(rows, ["PART_COMPONENT"])

    def test_http_allowlist_and_required_failure(self):
        rows = [{"id": probe["id"], "status": 200, "content_type": "application/json",
                 "allow": "GET, HEAD, OPTIONS", "redirect": False,
                 "empty": probe.get("required") == "empty", "raw": "private-body"}
                for probe in projection.MANIFEST["probes"]]
        rows[-1]["content_type"] = "private-header"
        actual = projection.project_http(rows)
        self.assertEqual(actual[rows[-1]["id"]]["content_type"], "other")
        self.assertNotIn("private", json.dumps(actual))
        rows[0]["status"] = 406
        with self.assertRaises(ValueError):
            projection.project_http(rows)

    def test_status_inventory_cannot_export_arbitrary_fields(self):
        payload = {group: {"status_class": group, "values": {
            name: {"key": 1, "name": name, "label": "private-label", "color": "private-color"}
            for name in names}}
            for group, names in projection.MANIFEST["statuses"].items()}
        result = projection.project_status(payload)
        self.assertNotIn("private", json.dumps(result))
        payload["UnexpectedKey"] = {}
        with self.assertRaises(ValueError):
            projection.project_status(payload)

if __name__ == "__main__":
    unittest.main()
