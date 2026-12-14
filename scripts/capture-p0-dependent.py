"""Live representative server-dependent OPTIONS, using upstream's own test drivers.

No label is printed and no external hardware is contacted. The selected Part
is synthetic, and this does not imply label printing is part of P1 delivery.
"""
import importlib
import importlib.util
import json
import os
from pathlib import Path
import sys
from uuid import UUID

TMP = Path(os.environ["RUNNER_TEMP"])
CASE = "part-form-dependent-01"
MACHINE_A = "00000000-0000-4000-8000-000000000001"
MACHINE_B = "00000000-0000-4000-8000-000000000002"

def write_private(name, data):
    path = TMP / name
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(fd, "w") as stream:
        json.dump(data, stream)

def serve():
    import django
    django.setup()
    from django.apps import apps
    from django.conf import settings
    from django.contrib.auth import get_user_model, SESSION_KEY, BACKEND_SESSION_KEY, HASH_SESSION_KEY
    from django.core.management import call_command
    from machine.models import MachineConfig
    from machine.registry import registry as machines
    from plugin.registry import registry as plugins
    from report.models import LabelTemplate

    assert settings.TESTING and settings.PLUGINS_ENABLED
    plugins.reload_plugins(collect=True)
    plugins.set_plugin_state("label-printer-test-plugin", True)
    plugins.set_plugin_state("inventreelabelmachine", True)
    plugins.reload_plugins()
    assert plugins.get_plugin("inventreelabelmachine", active=True)
    machines.initialize(main=True)
    assert machines.get_driver_instance("test-label-printer-options")
    for ident, label, name in [(MACHINE_A, "12", "P0 test label A"), (MACHINE_B, "24", "P0 test label B")]:
        obj = MachineConfig.objects.create(id=UUID(ident), name=name, machine_type="label-printer", driver="test-label-printer-options", active=True)
        machine = machines.get_machine(obj.pk)
        assert machine is not None
        machine.set_setting("LABEL", "D", label)

    apps.get_app_config("report").create_default_labels()
    template = LabelTemplate.objects.filter(enabled=True, model_type="part").order_by("pk").first()
    assert template is not None
    user = get_user_model().objects.get(username="p0-admin")
    store = importlib.import_module(settings.SESSION_ENGINE).SessionStore()
    store[SESSION_KEY] = str(user.pk)
    store[BACKEND_SESSION_KEY] = "django.contrib.auth.backends.ModelBackend"
    store[HASH_SESSION_KEY] = user.get_session_auth_hash()
    store.create()
    write_private("p0-sessions.json", {"cookie_name": settings.SESSION_COOKIE_NAME, "admin": store.session_key})
    write_private("p0-dependent.json", {"template": template.pk})
    call_command("runserver", "127.0.0.1:8001", use_reloader=False)

def capture():
    spec = importlib.util.spec_from_file_location("capture_core", Path(__file__).with_name("capture-p0-http.py"))
    core = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(core)
    core.BASE = "http://127.0.0.1:8001"
    s = core.seeded_client("admin")
    res, _ = core.exchange(s, "GET", core.SESSION)
    core.require(res.status_code == 200 and core.auth_state(res, True), "dependent seeded session")
    template = json.loads((TMP / "p0-dependent.json").read_text())["template"]
    before = {"plugin": "inventreelabelmachine", "template": template, "items": [core.PART], "machine": MACHINE_A}
    after = {**before, "machine": MACHINE_B}
    route = "/api/label/print/"
    a, ea = core.exchange(s, "OPTIONS", route, before)
    b, eb = core.exchange(s, "OPTIONS", route, after)

    def default(response):
        core.require(response.status_code == 200, "dependent OPTIONS response")
        field = response.json()["actions"]["POST"]["driver_options"]
        core.require(field["type"] == "dependent field" and field["depends_on"] == ["machine"], "dependent metadata field")
        return str(field["child"]["children"]["label"]["default"])

    core.require(default(a) == "12" and default(b) == "24", "dependent machine selection changes label default")
    pre = "Separate pinned upstream TESTING-mode HTTP instance; upstream test label printer driver; two synthetic machines with LABEL defaults 12 and 24; existing synthetic Part; server-side seeded superuser; no actual printing"
    # Preserve both actual scrubbed exchanges in a single case, with the changed
    # parent request in the primary fixture and original parent as comparison.
    core.save(CASE, "superuser", pre, ea)
    target = core.ROOT / ".upstream" / "contract-candidates" / "part-form" / (CASE + ".json")
    first = json.loads(target.read_text())
    target.unlink()
    core.save(CASE, "superuser", pre, eb, ["Changing machine A to machine B changes driver_options child label default from 12 to 24", "Both OPTIONS requests returned 200; no print POST sent"])
    result = json.loads(target.read_text())
    result["comparison"] = {k: first[k] for k in ("captured_at", "request", "expected")}
    target.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n")
    print("Verified real dependent OPTIONS with changed parent and preserved both scrubbed exchanges.")

if __name__ == "__main__":
    if sys.argv[1:] == ["serve"]:
        serve()
    elif sys.argv[1:] == ["capture"]:
        try:
            capture()
        except Exception:
            raise SystemExit("Dependent capture failed; no raw values printed.")
    else:
        raise SystemExit("Usage: capture-p0-dependent.py serve|capture")
