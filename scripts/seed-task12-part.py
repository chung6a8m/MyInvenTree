"""Seed Task 12 oracle only on the isolated runner database, before login."""
import json
import os
from pathlib import Path
from django.contrib.auth.models import Group
from common.models import InvenTreeSetting as S
from part.models import Part, PartCategory
from users.models import RuleSet

root = Path(os.environ["RUNNER_TEMP"]).resolve()
assert Path(os.environ["INVENTREE_DB_NAME"]).resolve().parent == root
assert Part._meta.db_table == "part_part"
assert not Part.objects.filter(name__startswith="T12 ").exists()
policy = os.environ["TASK12_IPN_POLICY"]
assert policy in ("default", "unique")
keys = ("PART_ALLOW_DUPLICATE_IPN", "PART_ALLOW_EDIT_IPN", "PART_IPN_REGEX",
        "PART_ENABLE_REVISION", "PART_REVISION_ASSEMBLY_ONLY", "PART_ENABLE_LOCKING", "PART_NAME_FORMAT")
for key in keys:
    S.get_setting_object(key, create=True, cache=False)
    assert S.get_setting(key, cache=False) == S.get_setting_default(key)
if policy == "unique":
    S.set_setting("PART_ALLOW_DUPLICATE_IPN", False)
settings = {key: S.get_setting(key, cache=False) for key in keys}
assert settings["PART_ALLOW_DUPLICATE_IPN"] is (policy == "default")
RuleSet.objects.update_or_create(group=Group.objects.get(name="p2-editor"), name="part",
    defaults={"can_view": True, "can_add": True, "can_change": True, "can_delete": True})
parent = PartCategory.objects.create(name="T12 root")
child = PartCategory.objects.create(name="T12 child", parent=parent)
structural = PartCategory.objects.create(name="T12 structural", structural=True)
alternate = PartCategory.objects.create(name="T12 alternate")
part = Part.objects.create(name="T12 baseline", IPN="T12-BASE", revision="A", category=child)
template = Part.objects.create(name="T12 template", is_template=True, category=parent)
ids = dict(root=parent.pk, child=child.pk, structural=structural.pk, alternate=alternate.pk,
           baseline=part.pk, template=template.pk)
(root / "task12-ids.json").write_text(json.dumps(ids), encoding="utf-8")
(root / "task12-settings.json").write_text(json.dumps(settings), encoding="utf-8")
print("Task 12 synthetic fixtures ready.", flush=True)
