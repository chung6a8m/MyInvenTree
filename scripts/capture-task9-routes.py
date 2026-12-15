"""Task 9 discovery: capture routes seen in the first real Chromium run.

Reuse the reviewed Task 8 synthetic upstream runner and scrubber. These are
HTTP discovery candidates, not fixtures or proof of parity. No raw body/log.
"""
import os
import importlib.util
import json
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
    # Review artifact 16831687353 established these outcomes for the exact
    # synthetic routes and actors. They remain out-of-scope .NET endpoints.
    for role, name in [("superuser", "p0-admin"), ("restricted", "p0-restricted"), ("anonymous", None)]:
        client = core.client()
        if name:
            task8.login(core, client, name)
        for case, route in routes:
            expected = 401 if role == "anonymous" else (403 if role == "restricted" and case.startswith("part-") else 200)
            task8.observe(core, "task9-" + role + "-" + case, client, role, "GET", route, expected=expected)
        if name:
            task8.observe(core, "task9-" + role + "-session-retained", client, role, "GET", core.SESSION, expected=200)
    print("Task 9 discovery: 21 route observations and two session checks captured.")
    # Exact safe projection of selected public values, plus media/slash/HEAD
    # observations using the same manifest as the actual .NET browser runner.
    spec = importlib.util.spec_from_file_location("task9_projection", Path(__file__).with_name("task9-contract-projection.py"))
    projector = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(projector)
    client = core.client()
    task8.login(core, client, "p0-admin")
    payload = {"settings": {}, "http": []}
    for kind in projector.MANIFEST["settings"]:
        response, _ = core.exchange(client, "GET", "/api/settings/" + kind + "/")
        task8.require(response.status_code == 200, "public-settings")
        payload["settings"][kind] = response.json()
    response, _ = core.exchange(client, "GET", "/api/generic/status/")
    task8.require(response.status_code == 200, "public-status")
    payload["statuses"] = response.json()
    for probe in projector.MANIFEST["probes"]:
        route = probe["path"].replace("{part}", str(core.PART))
        headers = {"Accept": probe["accept"]}
        if probe.get("content_type"):
            headers["Content-Type"] = probe["content_type"]
        response = client.request(probe["method"], core.BASE + route, headers=headers,
                                  data=probe.get("body"), timeout=30, allow_redirects=False)
        payload["http"].append({
            "id": probe["id"], "status": response.status_code,
            "content_type": response.headers.get("Content-Type", ""),
            "allow": response.headers.get("Allow", ""),
            "redirect": "Location" in response.headers, "empty": not response.content
        })
    output = task8.ROOT / ".upstream/task9-public-projections"
    output.mkdir(parents=True, exist_ok=True, mode=0o700)
    projected = projector.project(payload)
    projected["host"] = "upstream"
    projected["source"] = "github-actions-" + os.environ["GITHUB_RUN_ID"]
    serialized = json.dumps(projected, sort_keys=True, indent=2, allow_nan=False) + "\n"
    for secret in [core.PASSWORD, *[c.value for c in client.cookies]]:
        if secret and len(secret) >= 16 and secret in serialized:
            raise ValueError("credential-detected")
    (output / "upstream.json").write_text(serialized, encoding="utf-8")
    print("Task 9 public projection: 51 settings, 87 status entries, 22 HTTP probes.")

if __name__ == "__main__":
    try:
        main()
    except Exception:
        raise SystemExit("Task 9 discovery incomplete; only scrubbed candidates retained.")
