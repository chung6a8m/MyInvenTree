"""Negative tests for Task 10 discovery; no network or Django required."""
import copy
import importlib.util
import os
import sqlite3
import tempfile
from unittest.mock import patch
from pathlib import Path
import sys
import unittest

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/"scripts"))
spec=importlib.util.spec_from_file_location("p2_capture",ROOT/"scripts/capture-p2-catalog.py")
p2=importlib.util.module_from_spec(spec)
spec.loader.exec_module(p2)

class CaptureTests(unittest.TestCase):
    def setUp(self):
        self.manifest=p2.read_json(p2.MANIFEST)
        self.scrubber=p2.sanitizer()
        self.case=self.manifest["cases"][0]
        self.bindings={k:i+1 for i,k in enumerate(sorted(p2.BINDINGS))}
        state={"categories":[{"id":1,"name":"P2 root","description":"P2 synthetic","parent_id":None,"structural":False}],
               "counts":{k:0 for k in p2.TABLES}}
        self.item={"case_id":self.case["id"],"upstream":{"tag":"1.7.6","sha":p2.PIN},"source":"github-actions-1",
            "head_sha":"a"*40,"captured_at":"2026-12-15T00:00:00+00:00","review_status":"Pending review",
            "bindings":self.bindings,"normalization":[],
            "request":{"method":self.case["method"],"path":p2.bound(self.case["path"],self.bindings),"actor":self.case["actor"],
                       "body":None,"csrf_mode":"valid","csrf_header_present":True},
            "response":{"status":200,"kind":"json","body":{"name":"P2 root"},"allow":["GET","OPTIONS"],
                        "content_type":"application/json","redirect_present":False},
            "state_before":state,"state_after":copy.deepcopy(state)}
    def test_snapshot_uses_pinned_legacy_tables(self):
        # Explicit pinned schema, not p2.TABLES (which could mask a mapping bug).
        tables = {
            "parts":"part_part","companies":"company_company","manufacturers":"company_manufacturerpart",
            "suppliers":"part_supplierpart","templates":"part_partparametertemplate",
            "category_parameters":"part_partcategoryparametertemplate","parameters":"part_partparameter",
            "attachments":"common_attachment","stock":"stock_stockitem",
        }
        with tempfile.TemporaryDirectory() as tmp:
            path=Path(tmp)/"oracle.sqlite3"
            db=sqlite3.connect(path)
            try:
                with db:
                    db.execute("CREATE TABLE part_partcategory (id INTEGER PRIMARY KEY, name TEXT, description TEXT, parent_id INTEGER, structural INTEGER)")
                    db.execute("INSERT INTO part_partcategory VALUES (1,'P2 root','P2 synthetic',NULL,0)")
                    for i,table in enumerate(tables.values(),start=1):
                        db.execute("CREATE TABLE "+table+" (id INTEGER PRIMARY KEY)")
                        db.executemany("INSERT INTO "+table+" VALUES (?)",[(x,) for x in range(i)])
                with patch.dict(os.environ,{"RUNNER_TEMP":tmp,"INVENTREE_DB_NAME":str(path)}):
                    snapshot=p2.snapshot()
                    self.assertEqual(snapshot["counts"],{k:i for i,k in enumerate(tables,start=1)})
                    self.assertEqual(snapshot["categories"],self.item["state_before"]["categories"])
                    p2.validate_state_shape(snapshot)
                    with db:
                        db.execute("DROP TABLE part_supplierpart")
                    with self.assertRaisesRegex(ValueError,"snapshot-suppliers"):
                        p2.snapshot()
            finally:
                db.close()

    def test_diagnostics_do_not_emit_external_exception_message(self):
        secret="arbitrary sensitive response detail"
        self.assertEqual(p2.failure_code(sqlite3.OperationalError(secret)),"Error")
        self.assertEqual(p2.failure_code(ValueError(secret)),"ValueError")
        self.assertEqual(p2.failure_code(p2.CaptureError("snapshot-suppliers")),"snapshot-suppliers")

    def test_valid_manifest_and_candidate(self):
        self.assertGreater(len(p2.validate_manifest(self.manifest)),0)
        p2.validate_candidate(self.item,self.case,self.scrubber)
    def test_wrong_sha(self):
        self.manifest["upstream"]["sha"]="b"*40
        with self.assertRaisesRegex(ValueError,"wrong-sha"):
            p2.validate_manifest(self.manifest)
        self.item["upstream"]["sha"]="b"*40
        with self.assertRaisesRegex(ValueError,"candidate-id-sha"):
            p2.validate_candidate(self.item,self.case,self.scrubber)
    def test_duplicate_id(self):
        self.manifest["cases"].append(copy.deepcopy(self.case))
        with self.assertRaisesRegex(ValueError,"duplicate-or-invalid-id"):
            p2.validate_manifest(self.manifest)
    def test_unsupported_normalization(self):
        self.case["normalization"]=["response.body.pk"]
        with self.assertRaisesRegex(ValueError,"unsupported-normalization"):
            p2.validate_manifest(self.manifest)
    def test_missing_mutation_state(self):
        mutation=next(c for c in self.manifest["cases"] if c["method"]=="POST")
        del mutation["state"]
        with self.assertRaisesRegex(ValueError,"missing-state"):
            p2.validate_manifest(self.manifest)
        del self.item["state_after"]
        with self.assertRaisesRegex(ValueError,"candidate-shape"):
            p2.validate_candidate(self.item,self.case,self.scrubber)
    def test_credentials_and_raw_text(self):
        raw={"password":"private-value","name":"unknown literal","session_id":"private-value"}
        self.assertEqual(self.scrubber.scrub(raw),{"password":"[REDACTED]","name":"[REDACTED]","session_id":"[REDACTED]"})
        self.item["response"]["body"]=raw
        with self.assertRaisesRegex(ValueError,"unscrubbed-body"):
            p2.validate_candidate(self.item,self.case,self.scrubber)
        with self.assertRaisesRegex(ValueError,"credential-detected"):
            p2.safe_serialization({"field":"abcdefghijklmnop-secret"},["abcdefghijklmnop-secret"])
    def test_unchanged_checks_not_only_counts(self):
        self.item["state_after"]["categories"][0]["name"]="P2 other"
        with self.assertRaisesRegex(ValueError,"unexpected-state-change"):
            p2.validate_candidate(self.item,self.case,self.scrubber)
    def test_reject_wrong_route_status_and_headers(self):
        self.item["request"]["path"]="/api/part/"
        with self.assertRaisesRegex(ValueError,"request-drift"):
            p2.validate_candidate(self.item,self.case,self.scrubber)
        self.item["request"]["path"]=p2.bound(self.case["path"],self.bindings)
        self.item["response"]["status"]=500
        with self.assertRaisesRegex(ValueError,"unexpected-status"):
            p2.validate_candidate(self.item,self.case,self.scrubber)
        self.item["response"]["status"]=200
        self.item["response"]["allow"]=["GET","TRACE"]
        with self.assertRaisesRegex(ValueError,"allow-header"):
            p2.validate_candidate(self.item,self.case,self.scrubber)
    def test_category_state_mutation_and_unrelated_change(self):
        before=self.item["state_before"]
        after=copy.deepcopy(before)
        self.bindings["created"]=99
        self.bindings["category"]=1
        after["categories"].append({"id":99,"name":"P2 mutation","description":"P2 synthetic","parent_id":1,"structural":False})
        case=next(c for c in self.manifest["cases"] if c["state"]=="created")
        p2.check_state(case,before,after,self.bindings)
        after["categories"][0]["description"]="P2 edited"
        with self.assertRaisesRegex(ValueError,"unrelated-category-change"):
            p2.check_state(case,before,after,self.bindings)

if __name__=="__main__":
    unittest.main()
