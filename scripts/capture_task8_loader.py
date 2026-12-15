"""Load the existing reviewed Task 8 capture module without renaming it."""
import importlib.util
from pathlib import Path
def load():
    spec = importlib.util.spec_from_file_location("task8_capture", Path(__file__).with_name("capture-task8-compatibility.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module
