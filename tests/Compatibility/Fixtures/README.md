# P0 — Contract fixtures

Baseline: InvenTree 1.7.6 @ 0a803ef22a736a479439a73d4776ed26abb59924.

**Capture status: 11/11 reviewed; strict fixture gate PASS.** [Run 49246374644](https://github.com/chung6a8m/MyInvenTree/actions/runs/49246374644): 11 captured cases, pending 0; validator tests 18/18 passed. Bootstrap và anonymous session đã capture trong [Run 49237968573](https://github.com/chung6a8m/MyInvenTree/actions/runs/49237968573) (artifact 16728442127), trước khi flow thất bại ở login. Six more fixtures were reviewed from [Run 49243609669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49243609669), artifact 16730546931, and checksum-promoted in commit 0b3eb1cf7757bfb514824de8e97b057f1ad97982. Roles candidate from the first attempt was rejected because the previous scrubber redacted permission-model names. Corrected path-aware redaction recaptured all 116 permission-model keys in [Run 49244682946](https://github.com/chung6a8m/MyInvenTree/actions/runs/49244682946), artifact 16731317966; reviewed and committed in `7650add4ee7e47c6cc2b49194e3878d7923a38b5`. Paired dependent OPTIONS: [Run 49245135824](https://github.com/chung6a8m/MyInvenTree/actions/runs/49245135824), artifact 16730764599, commit `7ffd645fda6a54480a9f13906f1f081d881c9dd7`. Successful login and subsequent session GET: [Run 49245352637](https://github.com/chung6a8m/MyInvenTree/actions/runs/49245352637), artifact 16731911285. Candidate review was performed by the implementing assistant, not independent human approval. Test synthetic chỉ tồn tại trong temp dir của unit tests; không dùng làm bằng chứng parity.

## Quy trình thu thập

1. Clone/checkout baseline theo [UPSTREAM.md](../../../UPSTREAM.md), chạy `bash scripts/verify-upstream.sh` và kiểm tra worktree sạch. Dùng database, media, user và dữ liệu tổng hợp cách ly; không dùng production. Chạy backend và React theo [hướng dẫn tại pinned source](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/CONTRIBUTING.md). Giữ local loopback; không bật truy cập Internet.
2. Trong browser DevTools Network, ghi request/response thực của từng case dưới đây, export HAR with content vào thư mục ignored `.upstream/` (giới hạn quyền truy cập; HAR có thể chứa secret). Dùng HAR riêng cho mỗi role/tiền điều kiện. Không upload HAR hoặc đưa vào CI artifacts.
3. Chọn index (zero-based) của exchange phù hợp, chạy từ repo root (Node 22):
   ```sh
   node scripts/import-contract-har.mjs .upstream/capture.har 0 auth-bootstrap-01 anonymous 'clean isolated database; en locale' p0-local-run-001
   ```
   Importer chỉ nhận JSON hoặc response rỗng có nội dung HAR; không tự suy đoán response. Nếu browser bỏ body, export lại hoặc capture thủ công theo schema. Candidate nằm ở `.upstream/contract-candidates/<group>/<case-id>.json`, không overwrite. Source ID là định danh môi trường capture, không chứa hostname riêng, credentials hay user data. Kiểm tra server thực sự chạy từ checkout đã xác minh — kiểm tra SHA của clone không tự xác minh runtime.
4. Review candidate với exchange gốc: kiểm tra role, preconditions, status, method, query, header, body và domain assertions (login/logout/session state); bổ sung review.reviewer, review.notes (source/reproduction, redaction, volatile values, accepted differences), review.status = Captured. Importer redact các key credential đã biết; phải kiểm tra thủ công cả token dạng lạ, user/email, URLs nội bộ, IDs/timestamps, cookie flags và header bị bỏ. Giữ semantic fields, không bỏ quantity/permission/status. Các thay thế phải được ghi lại. Nếu cần thêm header có ý nghĩa, capture thủ công; không commit cookie values. Không dùng dấu placeholder cho response chưa quan sát.
5. Copy **chỉ** candidate đã review vào `boot-auth/` hoặc `part-form/` với tên case ID. Xóa raw HAR an toàn sau review. Chạy validator strict; cập nhật từng dòng matrix khi có fixture review và link evidence. Không đánh dấu Verified cho .NET trước khi có test parity.

## Case IDs (11/11 đã capture)

| ID | Method / audit route | Tiền điều kiện |
|---|---|---|
| auth-bootstrap-01 | GET /api/ | Anonymous server info |
| auth-session-anonymous-01 | GET /api/auth/v1/auth/session | Anonymous session state |
| auth-login-01 | POST /api/auth/v1/auth/login | Synthetic valid account, session + CSRF if used |
| auth-session-01 | GET /api/auth/v1/auth/session | Authenticated session state |
| auth-roles-01 | GET /api/user/me/roles/ | Authenticated role permissions |
| auth-logout-01 | DELETE /api/auth/v1/auth/session | Active session; verify next session state |
| auth-expired-01 | GET /api/auth/v1/auth/session | Expired/revoked session |
| part-form-options-01 | OPTIONS /api/part/ | Role with Part add permission |
| part-form-edit-options-01 | OPTIONS /api/part/1/ (synthetic Part ID) | Existing synthetic Part, edit role |
| part-form-dependent-01 | OPTIONS /api/label/print/ (Part label form; representative server-dependent metadata) | Two upstream synthetic test machines; changed machine changes driver_options child metadata; no actual printing |
| part-form-permission-01 | OPTIONS /api/part/ | Restricted role; capture actual missing action or error |

Routes fixed only where pinned router confirms them. Auth login/session/logout are confirmed by React ApiEndpoints, auth.tsx, UserState.tsx and upstream TestAuth. DependentField.tsx sends OPTIONS with current form values and extracts POST metadata. A real Part field using this mechanism is not yet identified in the audited Part serializer; the pinned label machine plugin uses DependentField, but is not evidence for Part. For the P0 generic metadata proof, use the actual Part label dialog at `/api/label/print/`: `driver_options` depends on `machine`, from upstream builtin label plugin. This is a representative wire contract, not a claim that Part create/edit uses server-driven DependentField or that label printing is in P1 delivery. The two observed exchanges are retained together (`comparison` and primary `request`/`expected`). Both observed responses returned 200 and default label changed from 12 to 24. Do not manufacture an OPTIONS body.

Audit sources:
- [Root API router](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/urls.py)
- [User router](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/users/api.py)
- [Part API and router](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/api.py)
- [PartOptionsAPITest](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/test_api.py#L673) — source audit, not live response.
- [ApiForm.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/components/forms/ApiForm.tsx#L85-L106)

## Automated live HTTP candidate capture (GitHub Actions)

The separate `Capture upstream contracts` workflow checks out the exact upstream SHA, installs its dependencies using the upstream QC setup commands, migrates an isolated SQLite database, seeds two synthetic users and a Part, and starts the actual Django HTTP server bound to loopback. It runs `scripts/capture-p0-http.py` to exercise ten known cases (including browser-session login, logout, stale revoked session, Part create/edit metadata and a restricted role). It exports only scrubbed candidates after validator preflight; raw HAR, database, passwords, cookies and server logs are not uploaded. The workflow does not auto-commit or self-approve fixtures. Review the candidate artifact against its run evidence and promote individually as above. This is backend wire capture, not a browser E2E test. Dependent field capture is attempted in a separate TESTING-mode upstream HTTP instance using the pinned test label printer driver (`plugin/testing/label_machines.py`); no hardware or print POST. Both original and changed machine selections must return 200 and different child label defaults. The paired responses were reviewed and committed. Run 49242944072 reproduced HTTP 500 for login despite a CSRF header and verified synthetic email. Safe stack trace from run 49244682946 identified users/models.py create_or_update_user_profile on last_login update: profile missing after management-shell seed. Seed now creates UserProfile via get_or_create; upstream source unchanged; Run 49245352637 confirmed successful login (200) and subsequent authenticated session (200), both with password method. It later returned 401 at Part detail; previous independent seeded-session capture of that case is 200. The full live run was not green. Independent authenticated cases may use a server-side Django session seeded in the isolated database; each affected fixture must explicitly state this precondition, never claim a successful login. Login is a required separate case and is now captured. The seeded session file is runner-local, mode 0600 and not uploaded. The Part form source audit confirms category/default_location and initial_stock.location dependency is client-side in PartForms.tsx; this does not prove generic server-driven OPTIONS dependency.

Source audit: [ApiEndpoints](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/lib/enums/ApiEndpoints.tsx), [auth.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/functions/auth.tsx), [UserState](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/UserState.tsx), [DependentField](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/components/forms/fields/DependentField.tsx).

## Validation

```sh
node --test tests/scripts/verify-contract-fixtures.test.mjs
node scripts/verify-contract-fixtures.mjs --allow-pending
node scripts/verify-contract-fixtures.mjs
```

Strict mode requires all case IDs; pending mode only relaxes missing cases and **does not** relax baseline, structure, review or credential validation. Only reviewed real captures are fixtures. Credential fields may be null or exactly `[REDACTED]`; authorization/cookie values must be redacted. The checker is defense-in-depth, not a complete secret scanner and not proof of genuine runtime provenance. Strict completeness CI intentionally fails if any case is missing. The validator also checks successful login and paired dependent metadata change. Cookie values are scrubbed; cookie attributes were not retained by the importer and must be audited in Task 3. The capture workflow is separate from the fixture gate; a complete green single-run recapture is not claimed. See [contracts](../../../docs/compatibility/contracts.md) and [matrix](../../../docs/compatibility/matrix.md).

## Review follow-up — PR #2

The committed fixture gate now checks case semantics (baseline bootstrap, successful password login/session, anonymous/logout/revocation, superuser Part permissions, audited Part collection/detail routes, writable form metadata, authenticated permission denial, and paired dependent request context) in addition to JSON structure and credential scanning. These checks do not authenticate fixture provenance or prove .NET parity.

The live harness deliberately separates actual HTTP login/session and the post-login roles/Part OPTIONS diagnostic from the independent seeded-session captures. A 401 on Part detail after real login is still a failing diagnostic, even if all independent candidates are produced; no seeded session is substituted for a successful login or permission-denial evidence. Restricted OPTIONS 401 is not accepted as authorization denial. Raw HAR uses an exclusive temporary mode-0600 file and only that file is removed. See [failed head capture before review](https://github.com/chung6a8m/MyInvenTree/actions/runs/49246513475). Root cause of the login-to-Part 401 remains open until confirmed by a green real-flow run; cookie attributes and browser E2E remain Task 3 work.

### Live capture blocker follow-up

[Run 49247896002](https://github.com/chung6a8m/MyInvenTree/actions/runs/49247896002) reproduced the real HTTP login-to-Part detail 401 on the reviewed harness, but collected all 11 independent case IDs, including the paired dependent OPTIONS. The original real-flow diagnostic remains mandatory; no success is inferred from seeded sessions. The follow-up traces only booleans, fixed auth-error categories and read-only session-row presence in the isolated SQLite database; no raw cookie, session identifier, credential or arbitrary response message is logged. After a failed primary flow it checks the original session again and compares a fresh real login with the pinned React startup sequence, including detail-first and detail-after-collection. Probe outcomes do not override the failed primary flow. No upstream code or MFA settings are changed.

Additional source audit for Task 3: the pinned React [auth.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/functions/auth.tsx) calls `MfaSetupOk` (`GET /auth/`), and [UserState.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/UserState.tsx) loads `GET /api/user/me/?roles=true`, rather than the separate roles endpoint alone. Retain the existing roles fixture as observed API evidence; the actual bootstrap routes must also be checked in the React spike. The new probes are diagnostics, not new committed contract fixtures or proof of browser parity.
