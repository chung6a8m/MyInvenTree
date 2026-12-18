#!/usr/bin/env python3
"""Apply the bounded Task 15 sourcing UI to the pinned InvenTree 1.7.6 frontend."""
from pathlib import Path
import re
import shutil

ROOT = Path(__file__).resolve().parents[1]
FRONTEND = ROOT / ".upstream" / "inventree" / "src" / "frontend" / "src"
OVERLAYS = ROOT / "src" / "MyInvenTree.Web" / "overlays"

def require_replace(source: str, old: str, new: str, count: int = 1, label: str = "pinned source") -> str:
    actual = source.count(old)
    if actual != count:
        raise SystemExit(f"Task 15 expected {count} occurrence(s) of {label}; found {actual}.")
    return source.replace(old, new)

def patch_file(relative_path: str, transform) -> None:
    path = FRONTEND / relative_path
    if not path.is_file():
        raise SystemExit(f"Task 15 expected upstream source is missing: {path}")
    before = path.read_text(encoding="utf-8")
    after = transform(before)
    if after == before:
        raise SystemExit(f"Task 15 made no change to {relative_path}; pinned source may have drifted.")
    path.write_text(after, encoding="utf-8")

# P1's deny-by-default form guard remains in force. Enable only the two Task 15
# sourced collection/detail endpoints, not any purchasing, stock, or other writes.
def patch_sourcing_form_guard(source: str) -> str:
    source = require_replace(
        source,
        "if (method === 'POST') return path === '/api/part/category/' || path === '/api/part/' || path === '/api/company/';",
        "if (method === 'POST') return path === '/api/part/category/' || path === '/api/part/' || path === '/api/company/' || path === '/api/company/part/manufacturer/' || path === '/api/company/part/';",
        label="Task 12/14 POST allow-list"
    )
    return require_replace(
        source,
        "new RegExp('^/api/(?:part/(?:category/)?|company/)[1-9][0-9]*/# router target after apply-task9-overlays.py has installed Task14CompanyDetail.
company_panel = OVERLAYS / "Task15CompanySourcingPanels.tsx"
if not company_panel.is_file():
    raise SystemExit(f"Missing Task 15 overlay: {company_panel}")
shutil.copyfile(company_panel, FRONTEND / "pages/company/Task15CompanySourcingPanels.tsx")

def patch_manufacturer_table(source: str) -> str:
    source, n = re.subn(r"^\s*TagsFilter\(\{[^}]*\}\),?\s*\n", "", source, flags=re.M)
    if n != 1:
        raise SystemExit("Task 15 expected one ManufacturerPart tags filter.")
    source = source.replace("RowDuplicateAction,\n", "")
    source = source.replace("import { TagsFilter } from '../../components/tables/Filter';\n", "")
    source, n = re.subn(r"  const duplicateManufacturerPartFields =[\s\S]*?(?=  const deleteManufacturerPart =)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate form.")
    source, n = re.subn(r"\s*RowDuplicateAction\(\{[\s\S]*?\}\),\n", "\n", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate action.")
    source = source.replace("      {duplicateManufacturerPart.modal}\n", "")
    source = source.replace("user.hasAddRole(UserRoles.purchase_order) &&\n      user.hasAddRole(UserRoles.part)",
        "user.hasAddPermission(ModelType.manufacturerpart) &&\n      user.hasViewPermission(ModelType.part)")
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", "(record as any).permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", "(record as any).permissions?.delete")
    source = source.replace("import { UserRoles } from '@lib/enums/Roles';\n", "")
    if "TagsFilter" in source or "RowDuplicateAction" in source or "duplicateManufacturerPart" in source:
        raise SystemExit("Unsupported ManufacturerPart UI affordance remains.")
    return source

def patch_supplier_table(source: str) -> str:
    source, n = re.subn(r"^\s*TagsFilter\(\{[^}]*\}\),?\s*\n", "", source, flags=re.M)
    if n != 1:
        raise SystemExit("Task 15 expected one SupplierPart tags filter.")
    source, n = re.subn(r"      DecimalColumn\(\{\s*accessor: 'in_stock',[\s\S]*?      \}\),\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart in-stock column.")
    source, n = re.subn(r"      DecimalColumn\(\{\s*accessor: 'on_order',[\s\S]*?      \}\),\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart on-order column.")
    source, n = re.subn(r"      \{\n        accessor: 'available',[\s\S]*?      \}\n(?=    \];)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart availability column.")
    source = source.replace("      NoteColumn({}),\n", "")
    for field in ("has_stock", "on_order"):
        # The final filter has no trailing comma in pinned upstream.
        end = r",\n" if field == "has_stock" else r"\n(?=    \];)"
        source, n = re.subn(rf"      \{{\n        name: '{field}',[\s\S]*?      \}}" + end, "", source)
        if n != 1:
            raise SystemExit(f"Task 15 could not remove the SupplierPart {field} filter.")
    source, n = re.subn(r"  const supplierPlugins = usePluginsWithMixin\('supplier'\);\n  const importPartWizard = ImportPartWizard\(\{\n    partId: partId\n  \}\);\n\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove supplier import workflow state.")
    source, n = re.subn(r"      <ActionButton[\s\S]*?      />\n(?=    \];)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove supplier import action.")
    source, n = re.subn(r"  const duplicateSupplierPartFields =[\s\S]*?(?=  const deleteSupplierPart =)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate form.")
    source, n = re.subn(r"\s*RowDuplicateAction\(\{[\s\S]*?\}\),\n", "\n", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate action.")
    source = source.replace("      {duplicateSupplierPart.modal}\n", "")
    source = source.replace("      {importPartWizard.wizard}\n", "")
    source = source.replace("  RowDuplicateAction,\n", "")
    source = source.replace("  }, [user, partId, supplierPlugins]);",
                            "  }, [user, partId, addSupplierPart]);")
    source = source.replace("hidden={!user.hasAddRole(UserRoles.purchase_order)}",
        "hidden={!user.hasAddPermission(ModelType.supplierpart) || !user.hasViewPermission(ModelType.part)}")
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", "(record as any).permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", "(record as any).permissions?.delete")
    for import_line in (
        "import { ActionButton } from '@lib/components/ActionButton';\n",
        "import { UserRoles } from '@lib/enums/Roles';\n",
        "import { IconPackageImport } from '@tabler/icons-react';\n",
        "import ImportPartWizard from '../../components/wizards/ImportPartWizard';\n",
        "import { usePluginsWithMixin } from '../../hooks/UsePlugins';\n",
        "import { TagsFilter } from '../../components/tables/Filter';\n",
    ):
        source = source.replace(import_line, "")
    source = source.replace("  DecimalColumn,\n", "").replace("  NoteColumn,\n", "")
    if any(token in source for token in ("TagsFilter", "RowDuplicateAction", "duplicateSupplierPart", "ImportPartWizard", "supplierPlugins", "in_stock", "on_order", "available", "has_stock", "NoteColumn", "DecimalColumn")):
        raise SystemExit("Unsupported SupplierPart UI affordance remains.")
    return source

patch_file("tables/purchasing/ManufacturerPartTable.tsx", patch_manufacturer_table)
patch_file("tables/purchasing/SupplierPartTable.tsx", patch_supplier_table)

def patch_company_forms(source: str) -> str:
    source = source.replace("      tags: TagsField({}),\n", "")
    source = source.replace("      note: {\n        icon: <IconNote />\n      },\n", "")
    source, n = re.subn(r"      duplicate: DuplicateField\(\{\n        originalId: duplicateSupplierPartId,[\s\S]*?      \}\)\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate field.")
    source, n = re.subn(r"      duplicate: DuplicateField\(\{\n        originalId: duplicateManufacturerPartId,[\s\S]*?      \}\)\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate field.")
    source = source.replace("    if (!duplicateSupplierPartId) {\n      delete fields.duplicate;\n    }\n\n", "")
    source = source.replace("    if (!duplicateManufacturerPartId) {\n      delete fields.duplicate;\n    }\n\n", "")
    source = source.replace("  duplicateSupplierPartId\n", "")
    source = source.replace("  duplicateManufacturerPartId\n", "")
    source = source.replace("  duplicateSupplierPartId?: number | null;\n", "")
    source = source.replace("  duplicateManufacturerPartId\n", "")
    source = source.replace("  duplicateManufacturerPartId?: number | null;\n", "")
    source = source.replace("}: {\n  manufacturerId?: number;\n  manufacturerPartId?: number;\n  partId?: number;\n} = {}) {", "}: {\n  manufacturerId?: number;\n  manufacturerPartId?: number;\n  partId?: number;\n}) {")
    source = source.replace("export function useManufacturerPartFields({\n}: {\n} = {}) {", "export function useManufacturerPartFields() {")
    source = source.replace("    duplicateSupplierPartId\n", "")
    source = source.replace("  }, [duplicateManufacturerPartId]);", "  }, []);")
    source = source.replace("import { DuplicateField, TagsField } from './CommonFields';\n", "")
    source = source.replace("  IconNote,\n", "")
    if any(token in source for token in ("TagsField", "DuplicateField", "IconNote", "duplicateSupplierPartId", "duplicateManufacturerPartId", "copy_parameters", "copy_notes")):
        raise SystemExit("Unsupported sourcing form metadata remains.")
    return source

patch_file("forms/CompanyForms.tsx", patch_company_forms)

def patch_part_detail(source: str) -> str:
    old_hidden = "!part.purchaseable || !user.hasViewVisible(UserRoles.purchase_order)"
    new_hidden = "!part.purchaseable || (!user.hasViewPermission(ModelType.manufacturerpart) && !user.hasViewPermission(ModelType.supplierpart))"
    if source.count(old_hidden) != 2:
        raise SystemExit("Task 15 expected the pinned Suppliers and Purchase Orders visibility gates.")
    source = source.replace(old_hidden, new_hidden, 1)
    old_panels = "panels={partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')))}"
    new_panels = "panels={partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')) || (panel.name === 'suppliers' && part.purchaseable && (user.hasViewPermission(ModelType.manufacturerpart) || user.hasViewPermission(ModelType.supplierpart))))}"
    return require_replace(source, old_panels, new_panels, label="Task 13 Part panel allow-list")

patch_file("pages/part/PartDetail.tsx", patch_part_detail)
print("Task 15 React sourcing overlays applied.")
).test(path);",
        "new RegExp('^/api/(?:part/(?:category/)?|company/(?:part/(?:manufacturer/)?)?)[1-9][0-9]*/# router target after apply-task9-overlays.py has installed Task14CompanyDetail.
company_panel = OVERLAYS / "Task15CompanySourcingPanels.tsx"
if not company_panel.is_file():
    raise SystemExit(f"Missing Task 15 overlay: {company_panel}")
shutil.copyfile(company_panel, FRONTEND / "pages/company/Task15CompanySourcingPanels.tsx")

def patch_manufacturer_table(source: str) -> str:
    source, n = re.subn(r"^\s*TagsFilter\(\{[^}]*\}\),?\s*\n", "", source, flags=re.M)
    if n != 1:
        raise SystemExit("Task 15 expected one ManufacturerPart tags filter.")
    source = source.replace("RowDuplicateAction,\n", "")
    source = source.replace("import { TagsFilter } from '../../components/tables/Filter';\n", "")
    source, n = re.subn(r"  const duplicateManufacturerPartFields =[\s\S]*?(?=  const deleteManufacturerPart =)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate form.")
    source, n = re.subn(r"\s*RowDuplicateAction\(\{[\s\S]*?\}\),\n", "\n", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate action.")
    source = source.replace("      {duplicateManufacturerPart.modal}\n", "")
    source = source.replace("user.hasAddRole(UserRoles.purchase_order) &&\n      user.hasAddRole(UserRoles.part)",
        "user.hasAddPermission(ModelType.manufacturerpart) &&\n      user.hasViewPermission(ModelType.part)")
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", "(record as any).permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", "(record as any).permissions?.delete")
    source = source.replace("import { UserRoles } from '@lib/enums/Roles';\n", "")
    if "TagsFilter" in source or "RowDuplicateAction" in source or "duplicateManufacturerPart" in source:
        raise SystemExit("Unsupported ManufacturerPart UI affordance remains.")
    return source

def patch_supplier_table(source: str) -> str:
    source, n = re.subn(r"^\s*TagsFilter\(\{[^}]*\}\),?\s*\n", "", source, flags=re.M)
    if n != 1:
        raise SystemExit("Task 15 expected one SupplierPart tags filter.")
    source, n = re.subn(r"      DecimalColumn\(\{\s*accessor: 'in_stock',[\s\S]*?      \}\),\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart in-stock column.")
    source, n = re.subn(r"      DecimalColumn\(\{\s*accessor: 'on_order',[\s\S]*?      \}\),\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart on-order column.")
    source, n = re.subn(r"      \{\n        accessor: 'available',[\s\S]*?      \}\n(?=    \];)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart availability column.")
    source = source.replace("      NoteColumn({}),\n", "")
    for field in ("has_stock", "on_order"):
        # The final filter has no trailing comma in pinned upstream.
        end = r",\n" if field == "has_stock" else r"\n(?=    \];)"
        source, n = re.subn(rf"      \{{\n        name: '{field}',[\s\S]*?      \}}" + end, "", source)
        if n != 1:
            raise SystemExit(f"Task 15 could not remove the SupplierPart {field} filter.")
    source, n = re.subn(r"  const supplierPlugins = usePluginsWithMixin\('supplier'\);\n  const importPartWizard = ImportPartWizard\(\{\n    partId: partId\n  \}\);\n\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove supplier import workflow state.")
    source, n = re.subn(r"      <ActionButton[\s\S]*?      />\n(?=    \];)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove supplier import action.")
    source, n = re.subn(r"  const duplicateSupplierPartFields =[\s\S]*?(?=  const deleteSupplierPart =)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate form.")
    source, n = re.subn(r"\s*RowDuplicateAction\(\{[\s\S]*?\}\),\n", "\n", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate action.")
    source = source.replace("      {duplicateSupplierPart.modal}\n", "")
    source = source.replace("      {importPartWizard.wizard}\n", "")
    source = source.replace("  RowDuplicateAction,\n", "")
    source = source.replace("  }, [user, partId, supplierPlugins]);",
                            "  }, [user, partId, addSupplierPart]);")
    source = source.replace("hidden={!user.hasAddRole(UserRoles.purchase_order)}",
        "hidden={!user.hasAddPermission(ModelType.supplierpart) || !user.hasViewPermission(ModelType.part)}")
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", "(record as any).permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", "(record as any).permissions?.delete")
    for import_line in (
        "import { ActionButton } from '@lib/components/ActionButton';\n",
        "import { UserRoles } from '@lib/enums/Roles';\n",
        "import { IconPackageImport } from '@tabler/icons-react';\n",
        "import ImportPartWizard from '../../components/wizards/ImportPartWizard';\n",
        "import { usePluginsWithMixin } from '../../hooks/UsePlugins';\n",
        "import { TagsFilter } from '../../components/tables/Filter';\n",
    ):
        source = source.replace(import_line, "")
    source = source.replace("  DecimalColumn,\n", "").replace("  NoteColumn,\n", "")
    if any(token in source for token in ("TagsFilter", "RowDuplicateAction", "duplicateSupplierPart", "ImportPartWizard", "supplierPlugins", "in_stock", "on_order", "available", "has_stock", "NoteColumn", "DecimalColumn")):
        raise SystemExit("Unsupported SupplierPart UI affordance remains.")
    return source

patch_file("tables/purchasing/ManufacturerPartTable.tsx", patch_manufacturer_table)
patch_file("tables/purchasing/SupplierPartTable.tsx", patch_supplier_table)

def patch_company_forms(source: str) -> str:
    source = source.replace("      tags: TagsField({}),\n", "")
    source = source.replace("      note: {\n        icon: <IconNote />\n      },\n", "")
    source, n = re.subn(r"      duplicate: DuplicateField\(\{\n        originalId: duplicateSupplierPartId,[\s\S]*?      \}\)\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate field.")
    source, n = re.subn(r"      duplicate: DuplicateField\(\{\n        originalId: duplicateManufacturerPartId,[\s\S]*?      \}\)\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate field.")
    source = source.replace("    if (!duplicateSupplierPartId) {\n      delete fields.duplicate;\n    }\n\n", "")
    source = source.replace("    if (!duplicateManufacturerPartId) {\n      delete fields.duplicate;\n    }\n\n", "")
    source = source.replace("  duplicateSupplierPartId\n", "")
    source = source.replace("  duplicateManufacturerPartId\n", "")
    source = source.replace("  duplicateSupplierPartId?: number | null;\n", "")
    source = source.replace("  duplicateManufacturerPartId\n", "")
    source = source.replace("  duplicateManufacturerPartId?: number | null;\n", "")
    source = source.replace("}: {\n  manufacturerId?: number;\n  manufacturerPartId?: number;\n  partId?: number;\n} = {}) {", "}: {\n  manufacturerId?: number;\n  manufacturerPartId?: number;\n  partId?: number;\n}) {")
    source = source.replace("export function useManufacturerPartFields({\n}: {\n} = {}) {", "export function useManufacturerPartFields() {")
    source = source.replace("    duplicateSupplierPartId\n", "")
    source = source.replace("  }, [duplicateManufacturerPartId]);", "  }, []);")
    source = source.replace("import { DuplicateField, TagsField } from './CommonFields';\n", "")
    source = source.replace("  IconNote,\n", "")
    if any(token in source for token in ("TagsField", "DuplicateField", "IconNote", "duplicateSupplierPartId", "duplicateManufacturerPartId", "copy_parameters", "copy_notes")):
        raise SystemExit("Unsupported sourcing form metadata remains.")
    return source

patch_file("forms/CompanyForms.tsx", patch_company_forms)

def patch_part_detail(source: str) -> str:
    old_hidden = "!part.purchaseable || !user.hasViewVisible(UserRoles.purchase_order)"
    new_hidden = "!part.purchaseable || (!user.hasViewPermission(ModelType.manufacturerpart) && !user.hasViewPermission(ModelType.supplierpart))"
    if source.count(old_hidden) != 2:
        raise SystemExit("Task 15 expected the pinned Suppliers and Purchase Orders visibility gates.")
    source = source.replace(old_hidden, new_hidden, 1)
    old_panels = "panels={partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')))}"
    new_panels = "panels={partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')) || (panel.name === 'suppliers' && part.purchaseable && (user.hasViewPermission(ModelType.manufacturerpart) || user.hasViewPermission(ModelType.supplierpart))))}"
    return require_replace(source, old_panels, new_panels, label="Task 13 Part panel allow-list")

patch_file("pages/part/PartDetail.tsx", patch_part_detail)
print("Task 15 React sourcing overlays applied.")
).test(path);",
        label="Task 12/14 detail allow-list"
    )

patch_file("components/forms/ApiForm.tsx", patch_sourcing_form_guard)

# Task 14's Company detail overlay imports this component. Copy it beside the
# router target after apply-task9-overlays.py has installed Task14CompanyDetail.
company_panel = OVERLAYS / "Task15CompanySourcingPanels.tsx"
if not company_panel.is_file():
    raise SystemExit(f"Missing Task 15 overlay: {company_panel}")
shutil.copyfile(company_panel, FRONTEND / "pages/company/Task15CompanySourcingPanels.tsx")

def patch_manufacturer_table(source: str) -> str:
    source, n = re.subn(r"^\s*TagsFilter\(\{[^}]*\}\),?\s*\n", "", source, flags=re.M)
    if n != 1:
        raise SystemExit("Task 15 expected one ManufacturerPart tags filter.")
    source = source.replace("RowDuplicateAction,\n", "")
    source = source.replace("import { TagsFilter } from '../../components/tables/Filter';\n", "")
    source, n = re.subn(r"  const duplicateManufacturerPartFields =[\s\S]*?(?=  const deleteManufacturerPart =)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate form.")
    source, n = re.subn(r"\s*RowDuplicateAction\(\{[\s\S]*?\}\),\n", "\n", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate action.")
    source = source.replace("      {duplicateManufacturerPart.modal}\n", "")
    source = source.replace("user.hasAddRole(UserRoles.purchase_order) &&\n      user.hasAddRole(UserRoles.part)",
        "user.hasAddPermission(ModelType.manufacturerpart) &&\n      user.hasViewPermission(ModelType.part)")
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", "(record as any).permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", "(record as any).permissions?.delete")
    source = source.replace("import { UserRoles } from '@lib/enums/Roles';\n", "")
    if "TagsFilter" in source or "RowDuplicateAction" in source or "duplicateManufacturerPart" in source:
        raise SystemExit("Unsupported ManufacturerPart UI affordance remains.")
    return source

def patch_supplier_table(source: str) -> str:
    source, n = re.subn(r"^\s*TagsFilter\(\{[^}]*\}\),?\s*\n", "", source, flags=re.M)
    if n != 1:
        raise SystemExit("Task 15 expected one SupplierPart tags filter.")
    source, n = re.subn(r"      DecimalColumn\(\{\s*accessor: 'in_stock',[\s\S]*?      \}\),\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart in-stock column.")
    source, n = re.subn(r"      DecimalColumn\(\{\s*accessor: 'on_order',[\s\S]*?      \}\),\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart on-order column.")
    source, n = re.subn(r"      \{\n        accessor: 'available',[\s\S]*?      \}\n(?=    \];)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove the SupplierPart availability column.")
    source = source.replace("      NoteColumn({}),\n", "")
    for field in ("has_stock", "on_order"):
        # The final filter has no trailing comma in pinned upstream.
        end = r",\n" if field == "has_stock" else r"\n(?=    \];)"
        source, n = re.subn(rf"      \{{\n        name: '{field}',[\s\S]*?      \}}" + end, "", source)
        if n != 1:
            raise SystemExit(f"Task 15 could not remove the SupplierPart {field} filter.")
    source, n = re.subn(r"  const supplierPlugins = usePluginsWithMixin\('supplier'\);\n  const importPartWizard = ImportPartWizard\(\{\n    partId: partId\n  \}\);\n\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove supplier import workflow state.")
    source, n = re.subn(r"      <ActionButton[\s\S]*?      />\n(?=    \];)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove supplier import action.")
    source, n = re.subn(r"  const duplicateSupplierPartFields =[\s\S]*?(?=  const deleteSupplierPart =)", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate form.")
    source, n = re.subn(r"\s*RowDuplicateAction\(\{[\s\S]*?\}\),\n", "\n", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate action.")
    source = source.replace("      {duplicateSupplierPart.modal}\n", "")
    source = source.replace("      {importPartWizard.wizard}\n", "")
    source = source.replace("  RowDuplicateAction,\n", "")
    source = source.replace("  }, [user, partId, supplierPlugins]);",
                            "  }, [user, partId, addSupplierPart]);")
    source = source.replace("hidden={!user.hasAddRole(UserRoles.purchase_order)}",
        "hidden={!user.hasAddPermission(ModelType.supplierpart) || !user.hasViewPermission(ModelType.part)}")
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", "(record as any).permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", "(record as any).permissions?.delete")
    for import_line in (
        "import { ActionButton } from '@lib/components/ActionButton';\n",
        "import { UserRoles } from '@lib/enums/Roles';\n",
        "import { IconPackageImport } from '@tabler/icons-react';\n",
        "import ImportPartWizard from '../../components/wizards/ImportPartWizard';\n",
        "import { usePluginsWithMixin } from '../../hooks/UsePlugins';\n",
        "import { TagsFilter } from '../../components/tables/Filter';\n",
    ):
        source = source.replace(import_line, "")
    source = source.replace("  DecimalColumn,\n", "").replace("  NoteColumn,\n", "")
    if any(token in source for token in ("TagsFilter", "RowDuplicateAction", "duplicateSupplierPart", "ImportPartWizard", "supplierPlugins", "in_stock", "on_order", "available", "has_stock", "NoteColumn", "DecimalColumn")):
        raise SystemExit("Unsupported SupplierPart UI affordance remains.")
    return source

patch_file("tables/purchasing/ManufacturerPartTable.tsx", patch_manufacturer_table)
patch_file("tables/purchasing/SupplierPartTable.tsx", patch_supplier_table)

def patch_company_forms(source: str) -> str:
    source = source.replace("      tags: TagsField({}),\n", "")
    source = source.replace("      note: {\n        icon: <IconNote />\n      },\n", "")
    source, n = re.subn(r"      duplicate: DuplicateField\(\{\n        originalId: duplicateSupplierPartId,[\s\S]*?      \}\)\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove SupplierPart duplicate field.")
    source, n = re.subn(r"      duplicate: DuplicateField\(\{\n        originalId: duplicateManufacturerPartId,[\s\S]*?      \}\)\n", "", source)
    if n != 1:
        raise SystemExit("Task 15 could not remove ManufacturerPart duplicate field.")
    source = source.replace("    if (!duplicateSupplierPartId) {\n      delete fields.duplicate;\n    }\n\n", "")
    source = source.replace("    if (!duplicateManufacturerPartId) {\n      delete fields.duplicate;\n    }\n\n", "")
    source = source.replace("  duplicateSupplierPartId\n", "")
    source = source.replace("  duplicateManufacturerPartId\n", "")
    source = source.replace("  duplicateSupplierPartId?: number | null;\n", "")
    source = source.replace("  duplicateManufacturerPartId\n", "")
    source = source.replace("  duplicateManufacturerPartId?: number | null;\n", "")
    source = source.replace("}: {\n  manufacturerId?: number;\n  manufacturerPartId?: number;\n  partId?: number;\n} = {}) {", "}: {\n  manufacturerId?: number;\n  manufacturerPartId?: number;\n  partId?: number;\n}) {")
    source = source.replace("export function useManufacturerPartFields({\n}: {\n} = {}) {", "export function useManufacturerPartFields() {")
    source = source.replace("    duplicateSupplierPartId\n", "")
    source = source.replace("  }, [duplicateManufacturerPartId]);", "  }, []);")
    source = source.replace("import { DuplicateField, TagsField } from './CommonFields';\n", "")
    source = source.replace("  IconNote,\n", "")
    if any(token in source for token in ("TagsField", "DuplicateField", "IconNote", "duplicateSupplierPartId", "duplicateManufacturerPartId", "copy_parameters", "copy_notes")):
        raise SystemExit("Unsupported sourcing form metadata remains.")
    return source

patch_file("forms/CompanyForms.tsx", patch_company_forms)

def patch_part_detail(source: str) -> str:
    old_hidden = "!part.purchaseable || !user.hasViewVisible(UserRoles.purchase_order)"
    new_hidden = "!part.purchaseable || (!user.hasViewPermission(ModelType.manufacturerpart) && !user.hasViewPermission(ModelType.supplierpart))"
    if source.count(old_hidden) != 2:
        raise SystemExit("Task 15 expected the pinned Suppliers and Purchase Orders visibility gates.")
    source = source.replace(old_hidden, new_hidden, 1)
    old_panels = "panels={partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')))}"
    new_panels = "panels={partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')) || (panel.name === 'suppliers' && part.purchaseable && (user.hasViewPermission(ModelType.manufacturerpart) || user.hasViewPermission(ModelType.supplierpart))))}"
    return require_replace(source, old_panels, new_panels, label="Task 13 Part panel allow-list")

patch_file("pages/part/PartDetail.tsx", patch_part_detail)
print("Task 15 React sourcing overlays applied.")
