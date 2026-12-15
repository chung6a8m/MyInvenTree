"""Task 9 discovery: capture routes seen in the first real Chromium run.

Reuse the reviewed Task 8 synthetic upstream runner and scrubber. These are
HTTP discovery candidates, not fixtures or proof of parity. No raw body/log.
"""
import os
import subprocess
from pathlib import Path
import capture_task8_loader

def main():
    task8 = capture_task8_loader.load()
    task8.load_safe_text()
    source = task8.ROOT / ".upstream/inventree"
    task8.require(subprocess.check_output(["git", "-C", str(source), "rev-parse", "HEAD"], text=True).strip() == task8.PIN, "pinned-source")
    task8.require(not subprocess.check_output(["git", "-C", str(source), "status", "--porcelain"], text=True).strip(), "clean-source")
    core = task8.load_core()
    detail = "/api/part/" + str(core.PART) + "/"
    routes = [
        ("notifications", "/api/notifications/?read=false&limit=1"),
        ("part-bom-validate", detail + "bom-validate/"),
        ("part-requirements", detail + "requirements/"),
        ("instance-info", "/api/instance-info/?model_type=part&model_id=" + str(core.PART)),
        ("part-serial-numbers", detail + "serial-numbers/"),
        ("parameter", "/api/parameter/?model_type=part&model_id=" + str(core.PART) + "&limit=100"),
        ("tag", "/api/tag/?search=&limit=20"),
    ]
    for role, name in [("superuser", "p0-admin"), ("restricted", "p0-restricted"), ("anonymous", None)]:
        client = core.client()
        if name:
            task8.login(core, client, name)
        for case, route in routes:
            task8.observe(core, "task9-" + role + "-" + case, client, role, "GET", route)
        if name:
            task8.observe(core, "task9-" + role + "-session-retained", client, role, "GET", core.SESSION, expected=200)
    print("Task 9 discovery: 21 route observations and two session checks captured.")
if __name__ == "__main__":
    try:
        main()
    except Exception:
        raise SystemExit("Task 9 discovery incomplete; only scrubbed candidates retained.")
