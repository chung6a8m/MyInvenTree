"""Disposable owning-task fixtures, never executed against production."""
import json
import os
from pathlib import Path
from django.contrib.auth.models import Group
from django.contrib.contenttypes.models import ContentType
from common.models import ParameterTemplate, Parameter
from part.models import Part, PartCategory, PartCategoryParameterTemplate
from users.models import RuleSet

root = Path(os.environ["RUNNER_TEMP"]).resolve()
assert Path(os.environ["INVENTREE_DB_NAME"]).resolve().parent == root
assert not Part.objects.filter(name__startswith="T13 ").exists()
RuleSet.objects.update_or_create(group=Group.objects.get(name="p2-editor"), name="part",
    defaults=dict(can_view=True, can_add=True, can_change=True, can_delete=True))
ct = ContentType.objects.get_for_model(Part)
parent = PartCategory.objects.create(name="T13 root")
child = PartCategory.objects.create(name="T13 child", parent=parent)
grand = PartCategory.objects.create(name="T13 grand", parent=child)
other = PartCategory.objects.create(name="T13 other")
first = Part.objects.create(name="T13 first", category=child)
second = Part.objects.create(name="T13 second", category=other)
templates = {}
for key, fields in (
    ("text", {}), ("choice", {"choices": "red,blue"}),
    ("checkbox", {"checkbox": True}), ("length", {"units": "mm"}),
    ("unique", {"unique": 1}), ("global", {"unique": 2}),
    ("ancestor", {}), ("override", {}), ("disabled", {"enabled": False}),
    ("blank", {}), ("delete", {}),
):
    templates[key] = ParameterTemplate.objects.create(name="T13 " + key, model_type=ct, **fields)
for category, key, value in (
    (parent, "ancestor", "root only"), (parent, "override", "root value"),
    (child, "override", "child value"), (child, "unique", "skip me"),
    (child, "global", "skip me"), (child, "disabled", "disabled value"),
    (child, "blank", ""), (other, "delete", "delete probe"),
):
    PartCategoryParameterTemplate.objects.create(category=category, template=templates[key], default_value=value)
Parameter.objects.create(model_type=ct, model_id=second.pk, template=templates["delete"], data="delete probe")
ids = dict(root=parent.pk, child=child.pk, grand=grand.pk, other=other.pk,
           first=first.pk, second=second.pk, templates={k:v.pk for k,v in templates.items()})
(root / "task13-ids.json").write_text(json.dumps(ids), encoding="utf-8")
print("Task 13 synthetic fixtures ready.", flush=True)
