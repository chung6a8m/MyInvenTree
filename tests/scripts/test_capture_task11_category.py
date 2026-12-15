import importlib.util
from pathlib import Path
import unittest
from copy import deepcopy
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))
spec = importlib.util.spec_from_file_location("task11_capture", ROOT / "scripts/capture-task11-category.py")
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)

class CategoryOracleTests(unittest.TestCase):
    def state(self):
        def cat(name, parent, level, path):
            return {"name": name, "parent_id": parent, "level": level, "pathstring": path}
        return {"categories": {
            1: cat("outer", None, 0, "outer"),
            2: cat("victim", 1, 1, "outer/victim"),
            3: cat("child", 2, 2, "outer/victim/child"),
            4: cat("grand", 3, 3, "outer/victim/child/grand"),
            5: cat("unrelated", None, 0, "unrelated")},
            "parts": {6: {"name": "direct", "category_id": 2}, 7: {"name": "nested", "category_id": 4},
                      8: {"name": "unrelated", "category_id": 5}},
            "other": {"stock": {"count": 0, "sha256": "same"}}}

    def test_four_delete_outcomes(self):
        ids = dict(outer=1, victim=2, child=3, grand=4, direct=6, nested=7)
        before = self.state()
        for key, removed_cats, removed_parts, remaining_links in (
            ("00", {2}, set(), {6: 1, 7: 4, 8: 5}),
            ("01", {2}, {6}, {7: 4, 8: 5}),
            ("10", {2, 3, 4}, set(), {6: 1, 7: 1, 8: 5}),
            ("11", {2, 3, 4}, {6, 7}, {8: 5}),
        ):
            with self.subTest(key=key):
                after = deepcopy(before)
                for pk in removed_cats:
                    del after["categories"][pk]
                if 3 in after["categories"]:
                    after["categories"][3].update(parent_id=1, level=1, pathstring="outer/child")
                    after["categories"][4].update(level=2, pathstring="outer/child/grand")
                for pk in removed_parts:
                    del after["parts"][pk]
                for pk, parent in remaining_links.items():
                    after["parts"][pk]["category_id"] = parent
                m.verify_delete(before, after, ids, key)
                bad = deepcopy(after)
                bad["parts"][8]["category_id"] = None
                with self.assertRaises(m.p2.CaptureError):
                    m.verify_delete(before, bad, ids, key)

    def test_failed_mutation_must_not_change_state(self):
        before = self.state()
        after = deepcopy(before)
        after["categories"][3]["parent_id"] = 5
        with self.assertRaises(m.p2.CaptureError):
            m.verify_unchanged(before, after)

    def test_create_does_not_accept_unrelated_changes(self):
        before = self.state()
        after = deepcopy(before)
        after["categories"][9] = {"name": "new", "parent_id": 1}
        m.verify_create(before, after, 9, {"name": "new", "parent": 1})
        after["parts"][6]["category_id"] = None
        with self.assertRaises(m.p2.CaptureError):
            m.verify_create(before, after, 9, {"name": "new", "parent": 1})

    def test_paging_does_not_allow_arbitrary_host_or_query(self):
        class Sanitizer:
            SAFE = set()
        route = m.query(m.CAT, search="T11", limit=2)
        valid = "http://127.0.0.1:8000/api/part/category/?search=T11&limit=2&offset=2"
        m.add_paging_links(Sanitizer, {"next": valid}, route, "http://127.0.0.1:8000")
        self.assertIn(valid, Sanitizer.SAFE)
        for value in (valid.replace("127.0.0.1", "example.invalid"), valid + "&token=secret",
                      valid.replace("search=T11", "search=other"), valid + "&offset=4"):
            with self.assertRaises(m.p2.CaptureError):
                m.add_paging_links(Sanitizer, {"next": value}, route, "http://127.0.0.1:8000")

    def test_exact_manifest_and_head_divergence(self):
        expected = m.expected_case_ids()
        self.assertEqual(103, len(expected))
        self.assertEqual({"t11-readonly-detail-head": 200, "t11-restricted-detail-head": 403},
                         m.HEAD_DIVERGENCES)
        self.assertTrue(set(m.HEAD_DIVERGENCES) <= expected)
        import tempfile
        from hashlib import sha256
        with tempfile.TemporaryDirectory() as root:
            path = Path(root)
            hashes = {}
            for cid in expected:
                data = cid.encode()
                (path / (cid + ".json")).write_bytes(data)
                hashes[cid] = sha256(data).hexdigest()
            m.verify_candidate_set(path, hashes)
            missing = dict(hashes)
            missing.pop("t11-nonempty-delete-11")
            with self.assertRaises(m.p2.CaptureError):
                m.verify_candidate_set(path, missing)
            (path / "t11-nonempty-delete-11.json").write_bytes(b"tampered")
            with self.assertRaises(m.p2.CaptureError):
                m.verify_candidate_set(path, hashes)

    def test_query_rejects_unknown_keys(self):
        with self.assertRaises(m.p2.CaptureError):
            m.query(m.CAT, token="not-allowed")

if __name__ == "__main__":
    unittest.main()
