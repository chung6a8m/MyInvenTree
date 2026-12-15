"""Bounded projection regression tests."""
import importlib.util
import sys
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/"scripts"))
spec=importlib.util.spec_from_file_location("p2_supplement",ROOT/"scripts/capture-p2-supplement.py")
s=importlib.util.module_from_spec(spec)
spec.loader.exec_module(s)

class ProjectionTests(unittest.TestCase):
    def test_metadata_allowlist(self):
        result=s.metadata_field({"type":"related field","model":"partcategory","api_url":"/api/part/category/","label":"Parent Category","required":True,"help_text":"unknown","default":"opaque","choices":[{"value":"part.part"},{"value":"opaque"}]})
        self.assertEqual(result["type"],"related field")
        self.assertEqual(result["api_url"],"/api/part/category/")
        self.assertEqual(result["choices"],["part.part",s.REDACTED])
        self.assertEqual(result["default"],s.REDACTED)
        self.assertNotIn("help_text",result)
        self.assertEqual(s.metadata_field({"api_url":"/api/private/value","label":"unknown"}),{"api_url":s.REDACTED,"label":s.REDACTED})
    def test_actions_and_field_scope(self):
        self.assertEqual(s.metadata_projection({"actions":{"POST":{"name":{"type":"string"},"other":{"type":"string"}}}},("name",)),{"POST":{"name":{"type":"string"}}})
        with self.assertRaises(ValueError):
            s.metadata_projection({"actions":{"TRACE":{}}},("name",))
    def test_pagination_and_errors(self):
        base="http://127.0.0.1:8000"
        body={"count":3,"results":[{"pk":1,"pathstring":"P2 root/P2 child"}],"next":base+"/api/part/category/?cascade=true&search=P2&limit=2&offset=2&ordering=name"}
        self.assertEqual(s.category_page(body,base)["next_query"]["offset"],"2")
        body["next"]=base+"/api/part/category/?unexpected=value"
        with self.assertRaises(ValueError):
            s.category_page(body,base)
        self.assertEqual(s.error_projection({"parent":["Invalid choice","unknown"]}),{"parent":["Invalid choice",s.REDACTED]})

if __name__=="__main__":
    unittest.main()
