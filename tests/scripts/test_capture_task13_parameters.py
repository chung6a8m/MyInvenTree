import importlib.util
from pathlib import Path
import sys
import unittest

scripts = Path(__file__).resolve().parents[2] / "scripts"
sys.path.insert(0,str(scripts))
spec = importlib.util.spec_from_file_location("t13",scripts/"capture-task13-parameters.py")
t13 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(t13)

class CaptureStateTests(unittest.TestCase):
    def test_create_and_denied_write(self):
        before = {"templates":{1:{"hash":"a"}},"stock":{}}
        after = {"templates":{1:{"hash":"a"},2:{"hash":"b"}},"stock":{}}
        t13.verify_state(before,after,201,"POST",("templates",),"templates",2)
        with self.assertRaises(t13.p2.CaptureError):
            t13.verify_state(before,after,403,"POST",("templates",),"templates",2)
    def test_unrelated_table_and_row(self):
        before = {"templates":{1:{"hash":"a"}},"stock":{}}
        for after in ({"templates":{1:{"hash":"a"},2:{"hash":"b"}},"stock":{1:{}}},
                      {"templates":{1:{"hash":"changed"},2:{"hash":"b"}},"stock":{}}):
            with self.assertRaises(t13.p2.CaptureError):
                t13.verify_state(before,after,201,"POST",("templates",),"templates",2)
    def test_copy_does_not_overwrite_or_duplicate(self):
        row = {"fields":{"template_id":1,"model_id":2,"model_type_id":7,"data":"old"}}
        new = {"fields":{"template_id":1,"model_id":3,"model_type_id":7,"data":"new"}}
        before = {"parameters":{1:row}}
        t13.verify_copy(before,{"parameters":{1:row,2:new}},3,{1:"new"},7)
        t13.verify_copy(before,{"parameters":{1:row,2:new}},3,None,7)
        for after in ({"parameters":{1:row,2:new,3:new}}, {"parameters":{2:new}},
                      {"parameters":{1:row,2:{"fields":{**new["fields"],"model_type_id":8}}}},
                      {"parameters":{1:row,2:{"fields":{**new["fields"],"model_id":4}}}}):
            with self.subTest(after=after), self.assertRaises(t13.p2.CaptureError):
                t13.verify_copy(before,after,3,None,7)
        # A different typed parent sharing the numeric PK is not the new Part.
        collision = {"fields":{**new["fields"],"model_type_id":8}}
        t13.verify_copy({"parameters":{1:collision}},
                        {"parameters":{1:collision,2:new}},3,{1:"new"},7)
        with self.assertRaises(t13.p2.CaptureError):
            t13.verify_copy({"parameters":{1:new}},{"parameters":{1:new}},3,None,7)
        with self.assertRaises(t13.p2.CaptureError):
            t13.verify_copy(before,{"parameters":{1:row,2:new}},3,{},7)
    def test_reviewed_inventory_rejects_drift(self):
        lock = t13.p2.read_json(t13.ROOT / "docs/compatibility/task13-upstream-observations.json")
        statuses = lock["statuses"]
        errors = lock["error_fields"]
        self.assertEqual(170, len(statuses))
        self.assertEqual(24, len(errors))
        t13.verify_observed_inventory(lock, statuses, errors)
        case = "t13-parameter-normalized-1-duplicate"
        for candidate, fields in (
            ({**statuses, case:201},errors),
            ({k:v for k,v in statuses.items() if k != case},errors),
            ({**statuses,"t13-unreviewed":200},errors),
            (statuses,{**errors,case:["detail"]}),
            (statuses,{k:v for k,v in errors.items() if k != case}),
        ):
            with self.subTest(case=case), self.assertRaises(t13.p2.CaptureError):
                t13.verify_observed_inventory(lock,candidate,fields)

    def test_query_bounds(self):
        with self.assertRaises(t13.p2.CaptureError):
            t13.query(t13.P,token="secret")
        with self.assertRaises(t13.p2.CaptureError):
            t13.detail(t13.P,9007199254740992)
        self.assertEqual(t13.query(t13.P,model_type="part",model_id=2),
                         "/api/parameter/?model_type=part&model_id=2")
