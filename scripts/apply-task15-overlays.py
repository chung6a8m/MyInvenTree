#!/usr/bin/env python3
"""Apply bounded Task 15 sourcing overlays to the pinned InvenTree 1.7.6 frontend."""
from pathlib import Path
import re
import shutil
import sys

ROOT = Path(__file__).resolve().parents[1]
FRONTEND = ROOT / ".upstream" / "inventree" / "src" / "frontend" / "src"
OVERLAYS = ROOT / "src" / "MyInvenTree.Web" / "overlays"

def copy_overlay(source_name: str, target_name: str) -> None:
    source = OVERLAYS / source_name
    target = FRONTEND / target_name
    if not source.is_file():
        raise SystemExit(f"Missing Task 15 overlay: {source}")
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, target)

def patch_file(relative_path: str, transform) -> None:
    path = FRONTEND / relative_path
    if not path.is_file():
        raise SystemExit(f"Task 15 expected upstream source is missing: {path}")
    before = path.read_text(encoding="utf-8")
    after = transform(before)
    if after == before:
        raise SystemExit(f"Task 15 overlay did not change {relative_path}; pinned source may have drifted.")
    path.write_text(after, encoding="utf-8")

copy_overlay("Task15PartSupplierDetail.tsx", "pages/part/PartSupplierDetail.tsx")
copy_overlay("Task15ManufacturerPartDetail.tsx", "pages/company/ManufacturerPartDetail.tsx")
copy_overlay("Task15SupplierPartDetail.tsx", "pages/company/SupplierPartDetail.tsx")

def patch_table(source: str, resource: str) -> str:
    model = "manufacturerpart" if resource == "manufacturer" else "supplierpart"
    source = re.sub(r"^\s*import\s+.*\bTagsFilter\b.*;\s*\n", "", source, flags=re.M)
    source = re.sub(r"^\s*<TagsFilter\b[\s\S]*?\/>\s*\n", "", source, flags=re.M)
    source = re.sub(r"^\s*tags:\s*[^,\n]+,?\s*\n", "", source, flags=re.M)
    source = re.sub(r"^\s*import\s+.*\bNoteColumn\b.*;\s*\n", "", source, flags=re.M)
    source = re.sub(r"^\s*<NoteColumn\b[^>]*/>\s*\n", "", source, flags=re.M)
    source = re.sub(r"^\s*<DecimalColumn\b(?=[^>]*(?:accessor|field)=['\"](?:in_stock|on_order)['\"])[^>]*/>\s*\n", "", source, flags=re.M)
    source = re.sub(r"^\s*<\w+Column\b(?=[^>]*(?:accessor|field)=['\"](?:available|in_stock|on_order)['\"])[^>]*/>\s*\n", "", source, flags=re.M)
    source = re.sub(r"^\s*.*(?:has_stock|on_order|in_stock|available).*[,]\s*\n", "", source, flags=re.M)

    source = source.replace("user.hasAddRole(UserRoles.purchase_order)", f"user.hasAddPermission(ModelType.{model})")
    source = source.replace("user.hasAddRole(UserRoles.part)", "user.hasViewPermission(ModelType.part)")
    source = source.replace("user.hasViewRole(UserRoles.purchase_order)", f"user.hasViewPermission(ModelType.{model})")

    action_match = re.search(r"rowActions\s*=\s*\{\s*\(\s*(\w+)\s*\)\s*=>", source)
    row = action_match.group(1) if action_match else "record"
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", f"({row} as any).permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", f"({row} as any).permissions?.delete")
    source = source.replace("user.hasChangeRole(UserRoles.part)", "user.hasChangePermission(ModelType.part)")
    source = source.replace("user.hasDeleteRole(UserRoles.part)", "user.hasDeletePermission(ModelType.part)")

    if "ModelType." in source and "from '@lib/enums/ModelType'" not in source:
        source = "import { ModelType } from '@lib/enums/ModelType';\n" + source
    if "UserRoles" not in source:
        source = re.sub(r"^\s*import\s+.*\bUserRoles\b.*;\s*\n", "", source, flags=re.M)
    if "NoteColumn" not in source:
        source = re.sub(r"^\s*import\s+.*\bNoteColumn\b.*;\s*\n", "", source, flags=re.M)
    if "TagsFilter" not in source:
        source = re.sub(r"^\s*import\s+.*\bTagsFilter\b.*;\s*\n", "", source, flags=re.M)
    return source

patch_file("tables/purchasing/ManufacturerPartTable.tsx", lambda s: patch_table(s, "manufacturer"))
patch_file("tables/purchasing/SupplierPartTable.tsx", lambda s: patch_table(s, "supplier"))

def patch_part_detail(source: str) -> str:
    source, hidden_count = re.subn(
        r"hidden:\s*!part\.purchaseable\s*\|\|\s*!user\.hasViewRole\(UserRoles\.purchase_order\)",
        "hidden: !part.purchaseable || (!user.hasViewPermission(ModelType.manufacturerpart) && !user.hasViewPermission(ModelType.supplierpart))",
        source
    )
    if hidden_count == 0:
        raise SystemExit("Task 15 could not locate the purchase-order role gate on the Part supplier panel.")
    # Preserve the P1 details/parameters allow-list while explicitly admitting the Task 15 supplier panel.
    needle = "partPanels.filter("
    start = source.find(needle)
    if start < 0:
        raise SystemExit("Task 15 could not locate the P1 Part panel allow-list.")
    open_paren = source.find("(", start)
    depth = 0
    end = -1
    for index in range(open_paren, len(source)):
        if source[index] == "(":
            depth += 1
        elif source[index] == ")":
            depth -= 1
            if depth == 0:
                end = index
                break
    if end < 0:
        raise SystemExit("Task 15 could not parse the Part panel allow-list.")
    old_call = source[start:end + 1]
    if "task13CanView" not in old_call or "'details'" not in old_call:
        raise SystemExit("Unexpected Part panel allow-list; review the pinned upstream overlay.")
    replacement = (
        "partPanels.filter(panel => panel.name === 'details' || "
        "(panel.name === 'parameters' && task13CanView(user.user, 'value')) || "
        "((panel.name === 'suppliers' || panel.name === 'supplier' || panel.name === 'supplier_parts') && "
        "(user.hasViewPermission(ModelType.manufacturerpart) || user.hasViewPermission(ModelType.supplierpart))))"
    )
    source = source[:start] + replacement + source[end + 1:]
    return source

patch_file("pages/part/PartDetail.tsx", patch_part_detail)
print("Task 15 React sourcing overlays applied.")
