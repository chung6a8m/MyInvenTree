# Task 10 — discovery gap closure register and supplemental evidence

Status: in progress; owner review package prepared, not approved. First-slice 61 cases remain the unchanged manifest and reviewed round-2 evidence. The supplemental runners add a separate discovery inventory, not a silent change to those 61 cases or the P0 canonical fixtures. P2 acceptance denominator remains unfrozen pending technical review and owner approval. Refer to [D-P2-01–05](p2-decisions.md).

## Task 10 required entry evidence (proposed freeze after review)

| Group / stable IDs | Count | Evidence / status |
|---|---:|---|
| Original p2-* in scripts/p2-contract-manifest.json | 61 | [Round 2](p2-round2-evidence.md) reviewed; keep unchanged |
| p2s-meta-{cat,part,template,category-param,param,company,manufacturer,supplier,attachment}-{collection,detail} | 18 | bounded actual OPTIONS field projection; PASS and independently reviewed on 2717340 (below) |
| p2s-actor-{same 9 families}-{readonly,restricted}-{list,detail,options} | 54 | actual HTTP actor variants; PASS and independently reviewed on 2717340 |
| p2s-category-{page-text,invalid-parent,descendant-cycle,structural-with-part,move,restore} | 6 | exact selected Category text and move/negative outcomes; PASS and independently reviewed on 2717340 |
| p2s-media-{part,company,manufacturerpart,supplierpart} | 4 | actual multipart, direct file bytes, metadata/ACL and delete; 4/4 PASS and independently reviewed on 69d879f (below) |
| p2s-session-expired | 1 | isolated five-second TTL with real login, wall-clock wait and expired server row observed; 1/1 PASS and independently reviewed on 69d879f (below) |
| p2b-login + eleven named selected read panels + p2b-category-create-form | 13 | actual pinned unmodified React/Chromium, no mocks or form submit, bounded API route inventory; runner committed, verification pending |
| **Total proposed Task 10 discovery observations** | **157** | 61 original + 96 supplemental; not total P2 acceptance case count |

Browser panel IDs: category-list, category-parts, category-templates, part-details, part-parameters, part-attachments, company-details, company-supplied, company-manufactured, manufacturer-details, supplier-details. Collect same-origin source-declared routes/method/status and allowlisted query names only, no raw URLs with query values, credentials, cookies, body, HAR, screenshot or browser storage. Unknown paths/keys are marked/countable, not treated as support. Actual full upstream UI may request deferred capabilities; those calls are inventory, not scope authorization. A finite observation window is not every possible route. Browser stage is read/form-open discovery, not P2 workflow acceptance or write parity.

Additional gate: strict P0 11/11 unchanged, all P1 Debug/Release tests, sanitizer/validator tests, exact pinned source and artifact SHA-256, technical review of every required group on latest executable head, detailed D-P2-01–05 owner dispositions, planning basis, approval and merge authorization. No gate checkbox completion based on unexecuted script. Historical independent RED limitation is explicitly retained; new regression tests are mandatory, no future waiver.

## Supplemental metadata/actor/category evidence (2026-12-15 UTC+07)

Executable [2717340](https://github.com/chung6a8m/MyInvenTree/commit/2717340fadb9bcd58426534f03b49d3499567694); [push run 49449724885](https://github.com/chung6a8m/MyInvenTree/actions/runs/49449724885) validate + capture PASS; CI log states 61 original candidates + 78 supplemental observations. Independently downloaded [artifact 16836748820](https://github.com/chung6a8m/MyInvenTree/actions/runs/49449724885/artifacts/16836748820) (47546 bytes), SHA-256 `b875fdefbbfaa1ed3dca855c3ff0e89e63a14a12eab8fe454282c2ae60e3f81b` matches GitHub metadata. ZIP contains 78 candidate JSONs plus index; recomputed all 78 hashes, all match; provenance identical to above push head/pin. Reviewed contents independently. Later full runs repeat these probes; no latest-head PASS assumed from intermediate success.

### Actor matrix (actual GET list / GET detail / OPTIONS detail status; options actions)

| Family | Read-only | Restricted |
|---|---|---|
| Category | 200/200/200; GET | 403/403/403 |
| Part | 200/200/200; GET | 403/403/403 |
| ParameterTemplate | 200/200/200; GET,DELETE | 200/200/200; GET,DELETE |
| CategoryParameterTemplate | 200/200/200; GET | 403/403/403 |
| Parameter | 200/200/200; GET,PUT,DELETE | 200/404/200; GET,DELETE |
| Company | 200/200/200; GET | 403/403/403 |
| ManufacturerPart | 200/200/200; GET | 403/403/403 |
| SupplierPart | 200/200/200; GET | 403/403/403 |
| Attachment | 200/200/200; GET,PUT,DELETE | 200/403/200; GET,PUT,DELETE |

Restricted Parameter and Attachment paged lists return count=0, while restricted template list count=1. These are real model-level/generic-permission differences. **OPTIONS action advertisement is not a grant, even for restricted actors.** These are read and metadata probes, not proof that advertised write methods succeed. D-P2-02 explicitly requires collection + exact object/parent permission for actual operation and metadata; deny restricted template/parameter/attachment actions and data absent matching grant; preserve approved scoped P1 behavior until reviewed stage delta. Later owning tasks must capture denied mutations separately and test target policy.

### Exact selected text and metadata (observed, not inferred)

- Category query count=3, results pk 3 path `P2 root/P2 child`, pk 2 path `P2 other`; next query cascade=true, search=P2, limit=2, offset=2, ordering=name; no previous.
- Invalid parent POST -> 400, parent error `Invalid pk "2147483647" - object does not exist.`; descendant cycle PATCH -> 400, parent error `Invalid choice`. Structural transition with existing direct Part -> 400, non_field_errors `You cannot make this part category structural because some parts are already assigned to it!`. Scoped before/after unchanged for all three.
- Move child pk 3 to category 2 -> 200, path `P2 other/P2 child`; restore to category 1 -> 200, original path. Final scoped snapshot equals starting snapshot. No concurrency or full column claim.
- Category POST: name string required, max_length 100; parent related field, model partcategory, pk_field pk, api_url /api/part/category/, nullable/optional; structural boolean default false. Default location is related /api/stock/location/ and remains deferred.
- Part POST: initial_stock/initial_supplier/duplicate nested object, copy_category_parameters boolean default true, revision_of/variant_of related to /api/part/. Do not enable unsupported side effects.
- SupplierPart: pack_quantity string max_length 25, allow_blank=true, optional; pack_quantity_native float, read_only=true, default 1; primary default false. Task 15 preserves raw text and precise native decimal internally; boundary representation reviewed.
- Attachment: attachment type file upload, model_type required choice, model_id integer, file_size read-only integer, link optional URL. Four selected parent labels retained; PartCategory absent. Actual upload must be independently proven.
- 16/78 observations contain remaining redaction markers (177 markers total), primarily selected metadata labels/unsupported choice values. This projection deliberately omits arbitrary help_text and unknown strings; not exact complete metadata. Source/field-specific safe captures needed at owning task; never replace missing text with fabricated values or loosen sanitizer broadly.

## Remaining resource-specific evidence (owning-task blockers, not removed from P2)

| Task | Mandatory capture/tests before enabling implementation |
|---|---|
| 11 | nonempty category delete/reparent upstream semantics including Part references and false/true flags; duplicate/null/case, slash/HEAD, related selection and tree/path/count ACL; .NET migration, explicit grant provisioning, atomic creator grants, revocation/concurrency/rollback, actual create/edit/move/delete browser. |
| 12 | complete Part create/update/delete and active/locked/IPN/name/revision/default/null behavior; copy options/initial_stock/initial_supplier rejection; paging/search/order/filter/select, unauthorized IDs and no stock side effects; actual persisted browser save/reload. |
| 13 | template/assignment/value mutations and read-only denied mutations; default inheritance/precedence and category-copy behavior, choice/checkbox/native numeric and units, uniqueness, parent ACL and exact field projections; unsupported selection lists/advanced units deferred only by approval. |
| 14 | Company CRUD and role transitions/contact scalar/currency requirements, linked constraints and safe delete, permission and actual UI. |
| 15 | Manufacturer/Supplier CRUD, MPN/SKU uniqueness/role/purchaseable/FK/Part match, pack conversion/primary concurrency, related authorization and pricing disposition, actual UI. |
| 16 | all four typed parent lifecycle cases and file ACL, invalid inputs/limits/CSRF/revoked/expired, filename/disposition/HEAD/range, target private storage recovery/quota and restore; upstream DEBUG file serving never waives target ACL. |
| 17 | full target browser journey including actual writes, regression, freeze final P2 denominator, migration/backup/restore, full evidence and owner acceptance. |

Source-only nonempty delete behavior is documented in pinned InvenTreeTree.handle_tree_delete: false flags may reparent children and Parts, target proposal rejects nonempty delete. Live nonempty destructive variant remains an explicit Task 11 pre-implementation blocker. Task 10 is design/discovery, not target implementation; owner must approve this allocation of remaining per-resource captures, not silently skip them.

## Current disposition

Supplemental read/meta/category review PASS on intermediate executable head. Remaining media/expiry/Chromium runs and final exact-head CI/artifact review pending. Full row hashing in media runner covers the ten synthetic domain tables during file lifecycle, not audit logs/settings/auth/file storage failure history. Expiry proof is deliberately accelerated by test-only TTL (no session-row modification, no logout); no manual expired-cookie replay/default production lifetime proof. P1 actual target expiry regression remains required. No P2 Captured canonical promotion, Verified workflow, owner approval or merge. Keep PR Draft and do not start Task 11.

## Same-executable-head review — HTTP, media, expiry (69d879f, 2026-12-15)

On executable [69d879f](https://github.com/chung6a8m/MyInvenTree/commit/69d879fe5db39b0f7596584c8917ee6c3e4f0307), push [49450046806](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450046806) validation and real HTTP/media/expiry steps PASS; browser step pending at this record. Strict canonical 11/11, original P2 tests 11/11, previous sanitizer 3/3, supplemental projection tests 3/3, media URL/state tests 2/2. PR [49450052774](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450052774) P0 fixtures PASS, [49450052675](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450052675) P0 spike PASS, [49450052692](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450052692) P1 foundation PASS, [49450052715](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450052715) P1 real React/.NET both profiles PASS: 36/36 .NET + 8/8 Chromium + 4/4 sanitizer each, zero failed/skipped/flaky. No target P2 implementation.

Independently downloaded actual four archives from push run 49450046806, computed ZIP SHA-256 and each JSON digest from bytes, checked provenance and exact case index. All 144/144 file hashes match. Comparing to earlier reviewed artifacts after excluding only top-level run provenance/time, original 61/61, supplemental 78/78 and media 4/4 are identical.

| Artifact | Entries | Verified SHA-256 |
|---|---:|---|
| [16837783004](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450046806/artifacts/16837783004) | 61 | `3c25f98636d576092873aefa26d44266607bb9beab081335e97267cb52a92fa8` |
| [16837748284](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450046806/artifacts/16837748284) | 78 | `5de4d6deb423798592b3b06ebefc1529c0bdf2ca34927e4af04aa9b6207f4748` |
| [16837663504](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450046806/artifacts/16837663504) | 4 | `f4a81852e0c1c2d4c4b30ec23305b2ec833b5ec7bb4b24ad9cfab9304dc52b31` |
| [16837748324](https://github.com/chung6a8m/MyInvenTree/actions/runs/49450046806/artifacts/16837748324) | 1 | `088541d93cbf24fd8450846382172a29f8be1283fdb479cf8a2e46d4962d0b35` |

### Actual attachment lifecycle and security divergence

Four supported parents (Part, Company, ManufacturerPart, SupplierPart) all passed multipart POST 201; exact 21-byte synthetic text file SHA-256 `7ea7b7f6c35b14a31c8d2c4698a35000064b340e30bb9da6847a4b93eb78b52a`; HEAD 200; DELETE 204; metadata and direct file after deletion both 404. Full row digests of ten domain tables equal before/after lifecycle (no audit/settings/session/file recovery claim). Actor results identical across four parents:

| Actor | Metadata detail | Direct file GET | Bytes |
|---|---:|---:|---|
| superuser | 200 | 200 | exact |
| readonly | 200 | 200 | exact |
| restricted | 403 | 200 | exact |
| anonymous | 401 | 401 | no fixture bytes |

**Security-enhancing divergence:** upstream DEBUG loopback file serving in this isolated configuration does not enforce the same linked-model ACL as attachment metadata. This does not establish behavior of all production proxies/configurations. Do not reproduce it: D-P2-04/D-P2-02 require exact attachment and typed parent authorization on download, HEAD and applicable range for every request. Restricted/missing grant must never get bytes. No raw file URL is exported. Earlier media artifact [16837148488](https://github.com/chung6a8m/MyInvenTree/actions/runs/49449819355/artifacts/16837148488) independently verified: ZIP SHA-256 `066234e2d5fa532cb2a5030c0f117a41c4406fab66f009b4e036d7436cf747ee`, 4/4 identical observations excluding run metadata.

### Natural session expiry

Actual login against separate CI-only settings with TTL 5s, pre-expiry Category GET 200, at least 7s elapsed, expired server session row observed with read-only aggregate check, next protected GET 401, scoped domain snapshot unchanged. No logout/session deletion or session record modification by probe. This is natural shortened TTL expiry, not manual expired-cookie replay or production default-duration proof. Distinct from previous revoked-session replay; preserve both target security tests.

### Current gate

144/157 proposed Task 10 observations independently reviewed on one executable head; browser group 13 remains pending. No P2 denominator frozen, no canonical fixture promotion, no owner approval/merge/Task 11. Keep Draft. Any subsequent browser findings require recorded disposition before Task 10 exit.
