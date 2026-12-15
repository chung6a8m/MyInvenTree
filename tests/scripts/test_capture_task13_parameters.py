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
        row = {"fields":{"template_id":1,"model_id":2,"data":"old"}}
        new = {"fields":{"template_id":1,"model_id":3,"data":"new"}}
        before = {"parameters":{1:row}}
        t13.verify_copy(before,{"parameters":{1:row,2:new}},3,{1:"new"})
        with self.assertRaises(t13.p2.CaptureError):
            t13.verify_copy(before,{"parameters":{1:row,2:new,3:new}},3,{1:"new"})
        with self.assertRaises(t13.p2.CaptureError):
            t13.verify_copy(before,{"parameters":{2:new}},3,{1:"new"})
    def test_query_bounds(self):
        with self.assertRaises(t13.p2.CaptureError):
            t13.query(t13.P,token="secret")
        with self.assertRaises(t13.p2.CaptureError):
            t13.detail(t13.P,9007199254740992)
        self.assertEqual(t13.query(t13.P,model_type="part",model_id=2),
                         "/api/parameter/?model_type=part&model_id=2")
