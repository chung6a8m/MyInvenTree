# Task 8 — supplemental capture and compatibility gate

Base: Task 7 merge `cfacc61c53aa99c096455793f899aa445093d10a`; upstream `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924`.

## Source audit and capture stage

Pinned [ApiEndpoints](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/lib/enums/ApiEndpoints.tsx), [Api](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/lib/functions/Api.tsx), [states](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/states.tsx), [App](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/App.tsx), and [metadata](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/metadata.py) establish the known startup GET paths and trace-end POST; metadata actions are filtered by actual method/actor/object permission. PATCH consumes PUT metadata in React; OPTIONS does not authorize a mutation.

The new isolated capture workflow observes server info, auth config, combined user-me, global/user settings, status, icons, trace end, Part detail read/HEAD/missing object and OPTIONS under anonymous/restricted/admin contexts, plus body/context/dependent negative cases. Uses a real login on the normal instance and the already audited TESTING-mode driver oracle for dependent metadata. Part snapshots must remain equal across OPTIONS; no Part write or label-print POST. No upstream changes or MFA override. It records scrubbed review candidates, not new strict fixtures. Unknown text and all setting values are withheld: source audit/review of the required public values is necessary before implementation. No raw payload logs or artifacts. Candidate names are exploratory, not acceptance denominator changes.

## Test-first and acceptance

- The existing reviewed `auth-bootstrap-01` supplies the anonymous public shape for the first HTTP contract test. CI runs the compatibility project in Debug/Release.
- Remaining supplemental candidates must be reviewed before their corresponding endpoints are implemented. Capture is not parity. No changes to the 11 P0 fixtures; no endpoint or workflow promoted to Verified.
- Actual React startup and unknown optional requests still require Task 9 browser acceptance.

## Initial implementation: public server info

`GET /api/` is already observed in the reviewed P0 fixture, so the initial adapter implements only this public projection before supplemental capture review. It returns the captured keys and client protocol baseline 570, truthful MyInvenTree product/version/instance, and explicitly disables unsupported worker, plugin, email, registration, SSO, password-reset and CORS capabilities. Privileged diagnostics stay null; stale cookies must not force persistence. It uses Task 7's configured origin/TLS policy and no-store response. The upstream anonymous capture's InvenTree name/version, enabled password reset, worker/pending task counts, debug flag and permissive CORS are not copied. These are proposed differences, not owner-approved parity. Pinned logo/splash paths require static assets in Task 9. Only GET is wired in this initial adapter; HEAD/OPTIONS, slash/method error handling, authenticated server-info shape and actual frontend bootstrap injection are open.

The method-specific metadata interface defines a closed endpoint/action context, trusted route resource id and untrusted JSON form state; it does not register a provider or expose any route before the remaining live captures have been reviewed. No Catalog or label write surface is added.

Local build/test not available in this environment (no .NET SDK/Docker or GitHub network from shell); use the PR's real GitHub Actions evidence, not a local-pass claim. First test-only commit: [2b8078c](https://github.com/chung6a8m/MyInvenTree/commit/2b8078c1e015dafb71538c047e274dbe0616bafe). RED and capture runs started, results pending when this adapter was authored.

## Reviewed observations and partial collection adapter

The first capture [49357752881](https://github.com/chung6a8m/MyInvenTree/actions/runs/49357752881) and hardened recapture [49358201743](https://github.com/chung6a8m/MyInvenTree/actions/runs/49358201743) both passed. The first scrubbed artifact 16793726062 was inspected (47 JSON candidates). Observed: anonymous settings/status 401, icons 200, authenticated/restricted settings and status 200; Part detail GET 200, HEAD 200, nonexistent ID and missing slash GET 404; restricted Part GET/OPTIONS 403; anonymous Part GET/OPTIONS 401. Collection OPTIONS returns GET/POST/PUT; detail GET/PUT/DELETE, nonexistent object GET/DELETE without PUT. Unknown collection-independent context is ignored, not a permission grant. Dependent label machine change 200/200 with different defaults; missing machine and unknown form field 200, unknown machine 400. Session-retention and no-Part-mutation capture assertions passed. All settings values and unknown text intentionally scrubbed; not a source of actual public configuration or icon content. No candidate promoted as canonical fixture.

Bootstrap test-first evidence: [RED 49357752665](https://github.com/chung6a8m/MyInvenTree/actions/runs/49357752665), both profiles expected 200 but got 500 on the previously unmapped route; all 32 existing tests passed. [GREEN 49358201669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49358201669) passed both Debug and Release including bootstrap HTTP test and existing foundations; [baseline 49358201738](https://github.com/chung6a8m/MyInvenTree/actions/runs/49358201738) passed.

The concrete collection provider builds 22 selected scalar descriptors (not fixture replay), requires actual scoped actor plus collection view and method-specific grant, ignores irrelevant form fields, accepts bounded JSON object bodies, and returns only permitted actions. OPTIONS is read-only; actual HTTP Allow lists OPTIONS only, renders/parses advertise JSON only. This is intentionally incomplete: not all 64 upstream fields, nested relations, detail read/metadata, dependent label metadata or auxiliary startup projections. No implied Part write support. Contract test uses real PostgreSQL, actual password sessions, tests selected fixture fields, reader and forbidden role, unknown/forged context, invalid body and unchanged sessions/grants. This additional implementation/test commit requires its own CI verification; no full fixture parity claim. Proposed divergences remain open to owner review.

## Continuation — production metadata and startup adapters (2026-12-15)

The initial partial implementation above is historical. The current implementation is no longer limited to 22 fields.

| Surface | Implemented contract and test evidence |
| --- | --- |
| Part collection | GET/POST/PUT metadata actions filtered by scoped grants; all 64 fields recursively compared to the captured schema. |
| Part detail | Persisted scalar read model and EF migration `20261214183100_CatalogPartRead`; GET and HEAD, 404 for missing Part or missing trailing slash; exact object-level permission. GET/PUT metadata contain 60 fields; DELETE descriptor only where granted. Missing authorized object omits PUT. |
| Dependent label metadata | Real configured metadata profiles; nested machine-dependent choices/defaults, 12 → 24 in the synthetic configuration; reject unknown machine, unauthorized Part, missing grant, anonymous actor; no print execution. |
| No mutation | PostgreSQL-backed HTTP test hashes a projection of sessions, grants and Part rows before and after the complete form/metadata sequence. |
| Startup | Public server info; authenticated global/user settings and status; anonymous icon catalogue; disabled-tracing acknowledgement with existing origin/CSRF validation. Auth config and combined user-me are implemented by Task 7. |

The .NET tests compare all four original form fixtures without changing canonical fixture files. The original importer rounded `9223372036854775807` to `9223372036854776000`; the supplemental live capture confirms the exact signed 64-bit maximum. Test normalization is limited to the known nested `max_value` locations, and the synthetic detail ID is replaced explicitly for the persisted object. The metadata provider builds fresh schema objects from typed field definitions and configured profile values. Fixture files are test oracles only.

CI history:
- [49362052868](https://github.com/chung6a8m/MyInvenTree/actions/runs/49362052868): Debug/Release PASS after fixing the test snapshot serialization and integer precision comparison.
- [49362503412](https://github.com/chung6a8m/MyInvenTree/actions/runs/49362503412): Debug/Release PASS with persisted Part read, migration and object-scoped options.
- [49362893344](https://github.com/chung6a8m/MyInvenTree/actions/runs/49362893344): build failure from duplicate test local variable; fixed in `643766a`.
- [49363364894](https://github.com/chung6a8m/MyInvenTree/actions/runs/49363364894): schema comparison detected nested email read-only mismatch; fixed in `af528e1`.
- [49364181951](https://github.com/chung6a8m/MyInvenTree/actions/runs/49364181951): Debug/Release PASS on `af528e1fd4844f7404ba6d886569296be13abf0a`, including full nested metadata, dependent metadata and startup settings/status/trace tests.
- `13864b4931bf78d366f42ada7f65006007b55bd7`: added pinned icon assets, real public catalogue and three allowlisted static asset formats. [Foundation CI 49364753558](https://github.com/chung6a8m/MyInvenTree/actions/runs/49364753558) PASS: 35/35 tests in each Debug/Release profile, 0 failures, 0 skips, including 3 compatibility test methods per profile. Actual asset preparation, build, Compose/EF migration, persistence, permissions, authentication and compatibility steps all succeeded.

### Source audit and deployment prerequisites

- Global/user setting vocabulary: pinned `common/setting/system.py`, `common/setting/user.py`, `common/api.py`, `common/serializers.py` and frontend `forms/PartForms.tsx`. The supplemental capture confirms list/field structure, not redacted setting values.
- Status catalogue: pinned status enums in build, order, stock, label printer, and importer; all 11 captured class groups are present (including the empty MachineStatus group).
- Icon catalogue: pinned `common/icons.py` and `InvenTree/static/tabler-icons/`. Supplemental anonymous response has one package and 4,744 icons. Prepare assets using `bash scripts/import-task8-icons.sh` from the repository root after cloning/validating the exact upstream checkout. The script verifies five original blob hashes and includes the MIT license. CI prepares the assets before build; the service does not download anything at runtime. Missing assets fail closed (503); an unrecognized asset path returns 404. See [third-party notices](../../THIRD_PARTY_NOTICES.md).
- Label metadata settings are intentionally empty by default. For an authorized metadata-only test configure `Compatibility:LabelMetadata:TemplateIds` and `Compatibility:LabelMetadata:Profiles` (Id, Name, MediaWidths, DefaultWidth) and grant `label_metadata:view` plus `part:view` for every selected Part. Invalid configuration fails startup validation. This does not enable label printing or plugin support.

### Explicit proposed divergences and remaining gate

These are implementation decisions, not accepted divergences. Owner review is required before promoting status.

1. Public server info identifies MyInvenTree and hides privileged runtime diagnostics; unsupported capabilities are disabled. Only actual HTTP methods appear in Allow; OPTIONS metadata describes authorized schema actions, not availability of write handlers. JSON only; root OPTIONS and unsupported HTTP/media/redirect parity are not asserted beyond tested paths.
2. Global settings expose 34 allowlisted display/capability values, not the 166 captured settings. User settings expose 17 current-actor display defaults, not 46 persisted settings; no update endpoints. No arbitrary configuration, private values, environment enumeration, or other-user settings. Defaults for unsupported capabilities are intentionally false. Status codes are vocabulary, not implemented business transitions or custom status persistence.
3. Part detail stores selected edit fields; no fabricated stock, price or allocation values and no Part create/update/delete handlers. Related descriptors do not imply relation lookup/CRUD availability. P2/P3 own those data and domain contracts.
4. Explicit object grants are narrower than an upstream superuser wildcard. The dependent endpoint requires configured profiles and per-item authorization, does not register label/print POST, does not load plugins or contact hardware.
5. Trace acknowledgement uses the upstream disabled-tracing branch; Task 7 origin/CSRF checks are not relaxed. Icon package excludes plugin packs. React's actual bootstrap, logo/splash delivery, URL integration and browser flow remain Task 9.
6. No new canonical fixture is promoted, no workflow or endpoint is marked Verified. Supplemental captures remain reviewed observations; exact startup-wide parity and all explicit divergences remain open until owner review and selected React browser acceptance.

PR #8 remains Draft, no merge by this implementation pass.

## PR #8 review round 1 — 2026-12-15 UTC+07

Reviewed the Task 8 code and existing scope, including pinned `InvenTree/metadata.py`, `InvenTree/helpers.py`, `InvenTree/api.py`, `common/api.py`, setting dictionaries/serializers and React `SettingItem.tsx`. Findings addressed in this review commit (CI confirmation pending):

- **Authorization consistency:** Part detail binds a positive long but the prior authorization requirement evaluated the raw route string. Canonicalize the typed ID for the opt-in requirement before permission evaluation, so a grant for an alias cannot unlock another object; GET/HEAD and OPTIONS agree. Existing string resource IDs retain their original semantics. Regression tests cover canonical and padded IDs and an alias-only grant.
- **OPTIONS context:** pinned `str2bool` accepts case-insensitive true spellings and Django `QueryDict.get` selects the final value. Match those semantics and test positive/negative/repeated values. Add supplemental upstream probes for capitalized/numeric context; do not change canonical fixtures.
- **Honest read-only preferences:** React `SettingItem` guards editing/toggling with `read_only`. Return it for the 17 default user preferences too; this is a deliberate additive schema difference from upstream's user-settings serializer (no write endpoint). Test every returned preference.
- **Trace limit:** apply the same 16 KiB body bound to known and unknown-length requests without parsing or recording bytes. Test the boundary and oversized requests with valid origin/CSRF.
- **Negative write evidence:** the previous label POST could be rejected solely due to missing CSRF. Exercise valid-CSRF deferred Part, label, and setting writes, assert rejection rather than a generic non-success, retain the persistence snapshot. The Task 7 fallback may reject a synthetic method-not-allowed endpoint with 403; exact unimplemented-method error parity is not claimed.
- **Capture evidence:** assert already reviewed role/route and machine outcomes instead of accepting any non-5xx response; record actual sent CSRF header presence. Add three root OPTIONS observations (anonymous/restricted/superuser) before considering a root handler. New candidates remain supplemental and must be reviewed; no guessed root response.

The 34 global/17 user keys all exist in the pinned dictionaries (source audit); disabled unsupported capabilities and no persisted user settings remain explicit scoped differences. Root OPTIONS, full media/method/redirect negotiation, supplemental response values, and actual pinned React browser/TLS acceptance remain open. The prior foundation CI on code `13864b4` is successful, but does not validate this review commit. No owner sign-off, parity promotion, new canonical fixture, business write, or main merge is asserted.
