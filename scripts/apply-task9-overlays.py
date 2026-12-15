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
# Preserve the edit modal and persisted scalar fields; suppress unsupported
# panel navigation and image-edit actions in a separate reviewed change if needed.
