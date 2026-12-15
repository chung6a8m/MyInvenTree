"""Media URL bounds: tests use only synthetic relative URLs."""
import importlib.util
import sys
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/"scripts"))
spec=importlib.util.spec_from_file_location("p2_media",ROOT/"scripts/capture-p2-media.py")
m=importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)

class MediaTests(unittest.TestCase):
    def test_same_origin_media_only(self):
        base="http://127.0.0.1:8000"
        self.assertEqual(m.media_path("/media/part/probe.txt",base),"/media/part/probe.txt")
        self.assertEqual(m.media_path(base+"/media/part/probe.txt",base),"/media/part/probe.txt")
        for value in ("https://example.invalid/media/a","/media/a/%2e%2e/b","/media/a?unexpected=1","/api/file/","/media/a%5cb","//example.invalid/media/a","/media/a/%252e%252e/b"):
            with self.subTest(value=value),self.assertRaises(ValueError):
                m.media_path(value,base)
    def test_full_row_hash_not_only_counts(self):
        self.assertEqual(m.changed({"part":{"count":1,"sha256":"a"}},{"part":{"count":1,"sha256":"b"}}),["part"])

if __name__=="__main__":
    unittest.main()
