"""Task 14 Company-only oracle seed. Run inside isolated upstream manage.py shell."""
import json
import os
from pathlib import Path
from django.contrib.auth.models import Group
from users.models import RuleSet
from company.models import Company

root = Path(os.environ["RUNNER_TEMP"]).resolve()
db = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
assert db.parent == root and db.is_file(), "Runner-only SQLite database required"
assert Company._meta.db_table == "company_company", "Source pin/schema drift"
assert not Company.objects.filter(name__startswith="T14 ").exists(), "Non-isolated seed"

# Extend only synthetic upstream actors; never change production permissions.
RuleSet.objects.update_or_create(group=Group.objects.get(name="p2-editor"), name="company",
    defaults=dict(can_view=True, can_add=True, can_change=True, can_delete=True))
RuleSet.objects.update_or_create(group=Group.objects.get(name="p2-readonly"), name="company",
    defaults=dict(can_view=True, can_add=False, can_change=False, can_delete=False))

ids = {
    "existing": Company.objects.get(name="P2 company").pk,
}
for key, fields in (
    ("supplier", dict(name="T14 supplier", email="supplier@example.invalid", is_supplier=True,
                     is_manufacturer=False, is_customer=False)),
    ("manufacturer", dict(name="T14 manufacturer", email="manufacturer@example.invalid", is_supplier=False,
                         is_manufacturer=True, is_customer=False)),
    ("customer", dict(name="T14 customer", email="customer@example.invalid", is_supplier=False,
                     is_manufacturer=False, is_customer=True)),
    ("inactive", dict(name="T14 inactive", email="inactive@example.invalid", active=False,
                     is_supplier=False, is_manufacturer=False, is_customer=False)),
):
    ids[key] = Company.objects.create(description="T14 synthetic", **fields).pk
assert len(set(ids.values())) == len(ids), "Invalid synthetic IDs"
(root / "task14-ids.json").write_text(json.dumps(ids, sort_keys=True), encoding="utf-8")
print("Task 14 Company oracle seed ready.", flush=True)
