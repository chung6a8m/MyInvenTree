"""Apply the explicit Task 9 P1 scope overlay to a freshly verified Git archive.

Exact-anchor replacements intentionally fail closed when the pinned source changes.
The upstream checkout and original lockfile remain untouched.
"""
import shutil
import sys
from pathlib import Path

frontend = Path(sys.argv[1]).resolve()
overlay = Path(__file__).resolve().parents[1] / "src/MyInvenTree.Web/overlays"

def replace(path, old, new, count=1):
    file = frontend / path
    source = file.read_text(encoding="utf-8")
    if source.count(old) != count:
        raise RuntimeError(f"Unexpected pinned source anchor in {path}")
    file.write_text(source.replace(old, new), encoding="utf-8")

# Only P1's imported bundle uses the overlay; the original router/source remains in
# the archive provenance. Actual app shell/auth/modal/form machinery is unchanged.
shutil.copyfile(overlay / "P1MetadataPage.tsx", frontend / "src/pages/part/P1MetadataPage.tsx")
replace("src/router.tsx", "lazy(() => import('./pages/part/CategoryDetail'))",
        "lazy(() => import('./pages/part/P1MetadataPage'))")

form = "src/components/forms/ApiForm.tsx"
# P1's representative label OPTIONS endpoint requires the captured form context
# on the initial request too; the upstream DependentField sends subsequent values.
replace(form, "return api.options(url).then((response: any) => {",
        "return api.options(url, url.split('?')[0].endsWith('/api/label/print/') ? { data: props.initialData } : undefined).then((response: any) => {")
# The read-only integration permits interactive preview but NEVER sends a form
# mutation, including when invoked by Enter, Ctrl+Enter, or other submit handlers.
replace(form, "const submitForm: SubmitHandler<FieldValues> = async (data) => {",
        "const submitForm: SubmitHandler<FieldValues> = async (data) => {\n    if ((props.method || 'GET').toUpperCase() !== 'GET') return; // P1 metadata only")
replace(form, "if (!isLoading && (!props.fetchInitialData || isDirty)) {",
        "if ((props.method || 'GET').toUpperCase() === 'GET' && !isLoading && (!props.fetchInitialData || isDirty)) {", count=2)
replace(form, "disabled={isLoading || (props.fetchInitialData && !isDirty)}",
        "disabled={(props.method || 'GET').toUpperCase() !== 'GET' || isLoading || (props.fetchInitialData && !isDirty)}")
replace(form, "{props.preFormContent}",
        "{(props.method || 'GET').toUpperCase() !== 'GET' && <Alert color='blue'>Metadata preview only. Saving is unavailable in P1.</Alert>}\n                {props.preFormContent}")

# The real PartDetail edit modal is retained. Hide unrelated mutation actions
# (including PrintingActions and their hotkeys) instead of pretending that the
# API supports them. Category, stock and pricing workflows remain outside P1.
part = "src/pages/part/PartDetail.tsx"
replace(part, "  const partActions = useMemo(() => {\n    return [", "  const partActions = useMemo(() => {\n    const unsupportedActions = [")
replace(part, "    ];\n  }, [id, part, user, stockAdjustActions.menuActions]);",
        "    ];\n    return unsupportedActions.filter(() => false); // P1 metadata-only build\n  }, [id, part, user, stockAdjustActions.menuActions]);")

# The upstream details panel substitutes zero for absent stock aggregates.
# No stock value is known in P1, so render only persisted scalar fields and
# never expose unrelated panels or images as editable.
replace(part, "endpoint: ApiEndpoints.bom_validate,\n    pk: id,",
        "endpoint: ApiEndpoints.bom_validate,\n    disabled: true, // P1 has no BOM\n    pk: id,")
replace(part, "endpoint: ApiEndpoints.part_requirements,\n      pk: id,",
        "endpoint: ApiEndpoints.part_requirements,\n      disabled: true, // P1 has no inventory aggregates\n      pk: id,")
replace(part, "modelId: part?.pk\n  });",
        "modelId: undefined // P1 has no attachment/parameter counters\n  });")
replace(part, "            allowImageEdit\n", "            allowImageEdit={false}\n")
replace(part, "badges={badges}", "badges={partRequirementsQuery.isSuccess ? badges : []}")
replace(part, "panels={partPanels}", "panels={partPanels.filter(panel => panel.name === 'details')}")
replace(part, "fields: partFields,",
        "fields: Object.fromEntries(Object.entries(partFields).filter(([key]) => ['name', 'IPN', 'description', 'revision', 'keywords', 'units', 'link', 'component', 'assembly', 'is_template', 'testable', 'trackable', 'purchaseable', 'salable', 'virtual', 'consumable', 'minimum_stock', 'maximum_stock', 'active'].includes(key))),")

details = "src/pages/part/PartDetailsPanel.tsx"
replace(details, "disabled: !instance?.pk,", "disabled: true, // P1 metadata only", count=2)
replace(details, "model_id: instance?.pk\n  });", "model_id: undefined // P1 has no parameters\n  });")
replace(details, "  if (!instance?.pk) return <Skeleton />;",
        """  if (!instance?.pk) return <Skeleton />;
  const scalarFields = new Set(['name', 'IPN', 'description', 'revision', 'units',
    'keywords', 'link', 'minimum_stock', 'maximum_stock', 'active', 'locked',
    'is_template', 'assembly', 'component', 'testable', 'trackable', 'purchaseable',
    'salable', 'virtual', 'consumable', 'creation_date', 'default_expiry']);
  const persistedOnly = (fields: DetailsField[]) =>
    fields.filter(field => typeof field.name === 'string' && scalarFields.has(field.name));""")
replace(details, "{ fields: tr, item: data },\n        { fields: bl, item: data },\n        { fields: br, item: data },",
        "{ fields: persistedOnly(tr), item: instance },\n        { fields: persistedOnly(bl), item: instance },\n        { fields: persistedOnly(br), item: instance },")
replace(details, "<DetailsTable fields={tl} item={data} />", "<DetailsTable fields={persistedOnly(tl)} item={instance} />")
replace(details, "<TagsList tags={instance.tags} />", "<TagsList tags={instance.tags} />\n        <p>Only persisted Part fields are displayed. Inventory, related records and pricing are unavailable in P1.</p>")

# Notifications are not implemented: no pretend zero/unread state or periodic
# requests to an unsupported route. Keep its affordance visibly unavailable.
header = "src/components/nav/Header.tsx"
replace(header, "enabled: isLoggedIn() && visibility === 'visible',",
        "enabled: false, // P1 notification service is unavailable")
replace(header, "onClick={openNotificationDrawer}\n                  variant='transparent'",
        "onClick={openNotificationDrawer}\n                  disabled\n                  variant='transparent'")
replace(header, "label={t\x60Notifications\x60}", "label='Notifications unavailable in P1'")
