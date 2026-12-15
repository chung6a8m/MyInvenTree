"""Extra Task 11 fixtures; run only on a fresh disposable oracle DB."""
import json
import os
from pathlib import Path
from part.models import Part, PartCategory

def seed():
    root = Path(os.environ["RUNNER_TEMP"]).resolve()
    assert Path(os.environ["INVENTREE_DB_NAME"]).resolve().parent == root
    assert not PartCategory.objects.filter(name__startswith="T11 ").exists()
    assert not Part.objects.filter(name__startswith="T11 ").exists()
    assert PartCategory._meta.db_table == "part_partcategory"
    assert Part._meta.db_table == "part_part"
    ids = {}
    def category(name, parent=None):
        return PartCategory.objects.create(name=name, description="T11 synthetic", parent=parent)
    # Each flag combination gets an independent subtree and two unreferenced Parts.
    for key in ("00", "01", "10", "11"):
        outer = category("T11 " + key + " outer")
        victim = category("T11 " + key + " victim", outer)
        child = category("T11 " + key + " child", victim)
        grand = category("T11 " + key + " grand", child)
        direct = Part.objects.create(name="T11 " + key + " direct", description="T11 synthetic", category=victim)
        nested = Part.objects.create(name="T11 " + key + " nested", description="T11 synthetic", category=grand)
        ids[key] = dict(outer=outer.pk, victim=victim.pk, child=child.pk, grand=grand.pk,
                        direct=direct.pk, nested=nested.pk)
    outer = category("T11 queries")
    other = category("T11 alternate")
    child = category("T11 child", outer)
    grand = category("T11 grand", child)
    empty = category("T11 empty", outer)
    ids["query"] = dict(outer=outer.pk, other=other.pk, child=child.pk, grand=grand.pk, empty=empty.pk)
    (root / "task11-ids.json").write_text(json.dumps(ids), encoding="utf-8")
    print("Task 11 synthetic fixtures ready.", flush=True)

seed()
