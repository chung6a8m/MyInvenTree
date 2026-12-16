import { expect, test, type Page } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';

const password = process.env.TASK9_TEST_PASSWORD;
if (!password || password.length < 32) throw new Error('Random runner-only test password required');
const machineA = '00000000-0000-4000-8000-000000000001';
const machineB = '00000000-0000-4000-8000-000000000002';
const partName = 'Task 9 persisted part';
const partDescription = 'Persisted in PostgreSQL, not a fixture response';

test.beforeEach(async ({ page }) => {
  // Discovery only: report paths, methods and statuses, never queries, headers,
  // cookies, request/response bodies, screenshots or storage state.
  page.on('response', response => {
    const url = new URL(response.url());
    if (url.origin !== new URL(page.url()).origin) return;
    if (/^\/(?:api|auth|static|media)\/[a-zA-Z0-9_./-]*$/.test(url.pathname))
      console.log('TASK9 HTTP', response.request().method(), url.pathname, response.status());
  });
});

function responseFor(page: Page, path: string, method = 'GET') {
  const pending = page.waitForResponse(r =>
    new URL(r.url()).pathname === path && r.request().method() === method,
    { timeout: 30000 });
  pending.catch(() => {});
  return pending;
}

async function openLogin(page: Page) {
  const server = responseFor(page, '/api/');
  await page.goto('/web/login');
  await expect(page.getByLabel('login-username')).toBeVisible();
  await expect(page.getByLabel('login-password')).toBeVisible();
  const info = await server;
  expect(info.status()).toBe(200);
  expect((await info.json()).apiVersion).toBe(570);
}

async function login(page: Page, username = 'task9-editor', alreadyOpen = false) {
  if (!alreadyOpen) await openLogin(page);
  const loginResponse = responseFor(page, '/api/auth/v1/auth/login', 'POST');
  const profile = responseFor(page, '/api/user/me/');
  const global = responseFor(page, '/api/settings/global/');
  const user = responseFor(page, '/api/settings/user/');
  await page.getByLabel('login-username').fill(username);
  await page.getByLabel('login-password').fill(password!);
  await page.getByRole('button', { name: /^Log in$/i }).click();
  expect((await loginResponse).status()).toBe(200);
  const me = await profile;
  expect(me.status()).toBe(200);
  const actor = await me.json();
  expect(actor.username).toBe(username);
  expect(actor.is_superuser).toBe(false);
  expect(actor.is_staff).toBe(false);
  expect(Boolean(actor.roles?.part?.includes('view'))).toBe(['task9-editor', 'task12-reader', 'task13-editor', 'task13-reader'].includes(username));
  expect(Boolean(actor.roles?.company?.includes('view'))).toBe(username === 'task9-editor');
  expect((await global).status()).toBe(200);
  expect((await user).status()).toBe(200);
  await expect(page.getByRole('tab', { name: 'Dashboard' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'navigation-menu' })).toBeVisible();
  await expect(page.getByLabel('open-notifications')).toBeDisabled();
  await page.waitForURL(/\/web(?:\/home)?\/?(?:[?#].*)?$/);
}

async function wire(page: Page, path: string, method = 'GET', body?: unknown,
                    csrf: 'valid' | 'missing' | 'invalid' = 'valid') {
  return page.evaluate(async ({ path, method, body, csrf }) => {
    const headers: Record<string, string> = { Accept: 'application/json' };
    const token = document.cookie.split('; ').find(x => x.startsWith('csrftoken='))?.split('=')[1];
    if (csrf === 'valid' && token) headers['X-CSRFToken'] = token;
    if (csrf === 'invalid') headers['X-CSRFToken'] = 'invalid-test-value';
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const response = await fetch(path, { method, headers,
      body: body === undefined ? undefined : JSON.stringify(body), redirect: 'manual' });
    const data = response.headers.get('content-type')?.includes('application/json')
      ? await response.json() : null;
    return { status: response.status, data };
  }, { path, method, body, csrf });
}

// Same public projection code and probe inventory as pinned upstream capture.
// The raw data stays in memory/stdin; only bounded public values/digests and
// HTTP metadata leave the test. BrowserContext requests share real cookies.
async function capturePublicProjection(page: Page, settings: unknown, statuses: unknown) {
  const projector = process.env.TASK9_PROJECTOR;
  const output = process.env.TASK9_PROJECTION_OUTPUT;
  if (!projector || !output) throw new Error('Task 9 projection paths required');
  const cases = JSON.parse(execFileSync('python3', [projector, 'cases'], { encoding: 'utf8' }));
  const http = [];
  for (const probe of cases) {
    const headers: Record<string, string> = { Accept: probe.accept };
    if (probe.content_type) headers['Content-Type'] = probe.content_type;
    const response = await page.context().request.fetch(
      new URL(probe.path.replace('{part}', '42'), page.url()).toString(),
      { method: probe.method, headers, data: probe.body, maxRedirects: 0 });
    try {
      const h = response.headers();
      http.push({ id: probe.id, status: response.status(), content_type: h['content-type'] || '',
        allow: h.allow || '', redirect: 'location' in h, empty: (await response.body()).length === 0 });
    } finally { await response.dispose(); }
  }
  try {
    const sanitized = execFileSync('python3', [projector, 'project'], {
      input: JSON.stringify({ settings, statuses, http }), encoding: 'utf8', stdio: ['pipe', 'pipe', 'pipe']
    });
    const projected = JSON.parse(sanitized);
    projected.host = 'dotnet';
    projected.source = process.env.GITHUB_RUN_ID ? 'github-actions-' + process.env.GITHUB_RUN_ID : 'local-run';
    writeFileSync(output, JSON.stringify(projected, null, 2) + '\n', { mode: 0o600 });
  } catch {
    throw new Error('Public contract projection failed; no raw response printed');
  }
}

test('anonymous SPA, protected OPTIONS and missing/invalid CSRF', async ({ page }) => {
  await openLogin(page);
  expect((await wire(page, '/api/auth/v1/auth/session')).status).toBe(401);
  expect((await wire(page, '/api/part/', 'OPTIONS')).status).toBe(401);
  const credentials = { username: 'task9-editor', password };
  expect((await wire(page, '/api/auth/v1/auth/login', 'POST', credentials, 'missing')).status).toBe(403);
  expect((await wire(page, '/api/auth/v1/auth/login', 'POST', credentials, 'invalid')).status).toBe(403);
  expect((await wire(page, '/api/auth/v1/auth/session')).status).toBe(401);
});

test('actual login, secure session and minimum read-only bootstrap settings', async ({ page, context }) => {
  await openLogin(page);
  expect((await wire(page, '/api/auth/v1/auth/session')).status).toBe(401);
  const anonymous = (await context.cookies()).find(c => c.name === 'sessionid');
  expect(Boolean(anonymous)).toBe(true);
  await login(page, 'task9-editor', true);
  const session = (await context.cookies()).find(c => c.name === 'sessionid');
  const csrf = (await context.cookies()).find(c => c.name === 'csrftoken');
  expect(Boolean(session?.httpOnly && session.secure && session.sameSite === 'Lax' &&
    session.path === '/' && session.expires > Date.now() / 1000)).toBe(true);
  expect(Boolean(csrf && !csrf.httpOnly && csrf.secure && csrf.sameSite === 'Lax')).toBe(true);
  expect(Boolean(session && anonymous && session.value !== anonymous.value)).toBe(true);
  expect(await page.evaluate(() => document.cookie.includes('sessionid='))).toBe(false);
  const global = await wire(page, '/api/settings/global/');
  const user = await wire(page, '/api/settings/user/');
  expect(global.status).toBe(200);
  expect(user.status).toBe(200);
  expect(global.data.length > 0 && global.data.every((s: any) => s.read_only === true)).toBe(true);
  expect(user.data.length > 0 && user.data.every((s: any) => s.read_only === true)).toBe(true);
  expect(global.data.find((s: any) => s.key === 'LABEL_ENABLE')?.value).toBe(false);
  expect(global.data.find((s: any) => s.key === 'PART_ENABLE_REVISION')?.value).toBe(true);
  const statuses = await wire(page, '/api/generic/status/');
  expect(statuses.status).toBe(200);
  await capturePublicProjection(page, { global: global.data, user: user.data }, statuses.data);
  expect((await wire(page, '/api/icons/')).status).toBe(200);
  await page.getByRole('tab', { name: 'Parts', exact: true }).click();
  await expect(page.getByLabel('toggle-setting-LABEL_ENABLE')).toBeDisabled();
  await expect(page.getByLabel('toggle-setting-PART_ENABLE_REVISION')).toBeDisabled();
  await expect(page.getByLabel('toggle-setting-STICKY_HEADER')).toBeDisabled();
  await expect(page.getByLabel('edit-setting-DATE_DISPLAY_FORMAT')).toBeDisabled();
});

test('actual Part create, search, edit and reload with scoped POST/PUT metadata', async ({ page }) => {
  await login(page);
  // The pinned upstream first-use nudge has autoClose:false and covers the
  // modal Submit button at this viewport. Dismiss it through the real UI,
  // not a forced click, style injection, fixture, or longer timeout.
  const dismissTour = page.getByRole('button', { name: 'Dismiss permanently', exact: true });
  await expect(dismissTour).toBeVisible();
  await dismissTour.click();
  await expect(page.getByText('First Use Tour available', { exact: true })).toHaveCount(0);
  await page.getByRole('tab', { name: 'Parts', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Parts — Catalog' })).toBeVisible();
  await expect(page.getByRole('row').filter({ has: page.getByText(partName, { exact: true }) })).toBeVisible();
  const options = responseFor(page, '/api/part/', 'OPTIONS');
  await page.getByRole('button', { name: 'Create Part', exact: true }).click();
  const metadata = await options;
  expect(metadata.status()).toBe(200);
  const actions = (await metadata.json()).actions;
  expect(actions.POST.name.required).toBe(true);
  expect(actions.POST.copy_category_parameters.default).toBe(false);
  expect(actions.PUT).toBeUndefined();
  expect(actions.POST.initial_stock).toBeUndefined();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('text-field-name', { exact: true }).fill('Task12 browser created');
  await dialog.getByLabel('text-field-description', { exact: true }).fill('Task12 persisted from React');
  const createdResponse = responseFor(page, '/api/part/', 'POST');
  await dialog.getByRole('button', { name: 'Submit', exact: true }).click();
  const created = await createdResponse;
  expect(created.status()).toBe(201);
  expect(created.request().postDataJSON().copy_category_parameters).toBe(false);
  const row = await created.json();
  expect(row.pk).toBeGreaterThan(42);
  expect(row.name).toBe('Task12 browser created');
  expect(row.description).toBe('Task12 persisted from React');
  await expect(dialog).toHaveCount(0);
  const search = page.waitForResponse(r => {
    const url = new URL(r.url());
    return url.pathname === '/api/part/' && r.request().method() === 'GET' &&
      url.searchParams.get('search') === 'Task12 browser created';
  });
  await page.getByLabel('table-search-input').fill('Task12 browser created');
  const searched = await search;
  expect(searched.status()).toBe(200);
  expect((await searched.json()).results.map((p: any) => p.pk)).toEqual([row.pk]);
  await page.getByRole('row').filter({ has: page.getByText('Task12 browser created', { exact: true }) }).click();
  await expect(page.getByLabel('task12-edit-part')).toBeVisible();
  await expect(page.getByLabel('task12-delete-part')).toHaveCount(0);
  await page.getByLabel('task12-edit-part').click();
  const edit = page.getByRole('dialog');
  await expect(edit.getByLabel('text-field-description', { exact: true })).toHaveValue('Task12 persisted from React');
  await edit.getByLabel('text-field-name', { exact: true }).fill('Task12 browser renamed');
  const updatedResponse = responseFor(page, '/api/part/' + row.pk + '/', 'PATCH');
  await edit.getByRole('button', { name: 'Submit', exact: true }).click();
  const updated = await updatedResponse;
  expect(updated.status()).toBe(200);
  expect(updated.request().postDataJSON().name).toBe('Task12 browser renamed');
  await page.reload();
  await expect(page.getByText('Task12 browser renamed', { exact: true }).first()).toBeVisible();
  const persisted = await wire(page, '/api/part/' + row.pk + '/');
  expect(persisted.status).toBe(200);
  expect(persisted.data.name).toBe('Task12 browser renamed');
  expect(persisted.data).not.toHaveProperty('in_stock');
  // Independent DB read (test utility only), not a response echo.
  const seedDll = process.env.TASK9_SEED_DLL;
  if (!seedDll) throw new Error('Isolated test verifier is required');
  execFileSync('dotnet', [seedDll, 'verify-task12', String(row.pk)], { stdio: 'pipe' });
});

test('actual legacy Part edit fields and unsupported mutations remain denied', async ({ page }) => {
  await login(page);
  await page.goto('/web/part/42/details');
  await expect(page.getByText(partDescription, { exact: true }).first()).toBeVisible();
  await expect(page.getByText('Only persisted Part fields are displayed. Inventory, related records and pricing are unavailable in Task 12.')).toBeVisible();
  await expect(page.getByText('In Stock', { exact: true })).toHaveCount(0);
  await expect(page.getByLabel('task12-edit-part')).toBeVisible();
  const options = responseFor(page, '/api/part/42/', 'OPTIONS');
  const get = responseFor(page, '/api/part/42/');
  await page.getByLabel('task12-edit-part').click();
  const metadata = await options;
  expect(metadata.status()).toBe(200);
  const actions = (await metadata.json()).actions;
  expect(Boolean(actions.PUT.name && actions.GET.name && !actions.PATCH)).toBe(true);
  expect((await (await get).json()).name).toBe(partName);
  await expect(page.getByLabel('text-field-name', { exact: true })).toHaveValue(partName);
  await expect(page.getByLabel('text-field-description', { exact: true })).toHaveValue(partDescription);
  await expect(page.getByLabel('tree-field-default_location')).toHaveCount(0);
  await expect(page.getByLabel('boolean-field-copy_category_parameters')).toHaveCount(0);
  expect((await wire(page, '/api/part/42/', 'PATCH', { name: 'Must not save', variant_of: 1 })).status).toBe(400);
  expect((await wire(page, '/api/part/', 'POST', { name: 'Must not create', initial_stock: { quantity: 1 } })).status).toBe(400);
  expect((await wire(page, '/api/part/42/')).data.name).toBe(partName);
});

test('actual React dependent control changes child metadata, printing still denied', async ({ page }) => {
  await login(page);
  await page.getByRole('tab', { name: 'Parts', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Parts — Catalog' })).toBeVisible();
  await page.getByLabel('Part ID', { exact: true }).fill('42');
  await page.getByLabel('Metadata template ID', { exact: true }).fill('1');
  const initialOptions = responseFor(page, '/api/label/print/', 'OPTIONS');
  await page.getByRole('button', { name: 'Preview label options' }).click();
  const initial = await initialOptions;
  expect(initial.status()).toBe(200);
  expect((await initial.json()).actions.POST.driver_options.child.children.label.default).toBe('12');
  await expect(page.getByLabel('choice-field-driver_options.label')).toBeVisible();
  await expect(page.getByLabel('choice-field-driver_options.label')).toHaveValue('12mm');
  const changed = page.waitForResponse(r => {
    if (new URL(r.url()).pathname !== '/api/label/print/' || r.request().method() !== 'OPTIONS') return false;
    try { return r.request().postDataJSON()?.machine === machineB; } catch { return false; }
  });
  changed.catch(() => {});
  await page.getByLabel('choice-field-machine').click();
  await page.getByRole('option', { name: 'Task 9 synthetic label 2', exact: true }).click();
  const updated = await changed;
  expect(updated.status()).toBe(200);
  expect((await updated.json()).actions.POST.driver_options.child.children.label.default).toBe('24');
  await expect(page.getByLabel('choice-field-driver_options.label')).toBeVisible();
  await expect(page.getByLabel('choice-field-driver_options.label')).toHaveValue('24mm');
  await expect(page.getByLabel('choice-field-machine')).toHaveValue('Task 9 synthetic label 2');
  await expect(page.getByRole('button', { name: 'Print (unavailable)' })).toBeDisabled();
  const body = { plugin: 'inventreelabelmachine', template: 1, items: [42], machine: machineA };
  const first = await wire(page, '/api/label/print/', 'OPTIONS', body);
  const second = await wire(page, '/api/label/print/', 'OPTIONS', { ...body, machine: machineB });
  expect(first.status).toBe(200);
  expect(second.status).toBe(200);
  expect(first.data.actions.POST.driver_options.child.children.label.default).toBe('12');
  expect(second.data.actions.POST.driver_options.child.children.label.default).toBe('24');
  expect((await wire(page, '/api/label/print/', 'OPTIONS', { ...body, machine: 'unknown' })).status).toBe(400);
  // No mutation route can acknowledge printing success in P1.
  expect([403, 404, 405].includes((await wire(page, '/api/label/print/', 'POST', body)).status)).toBe(true);
  expect((await wire(page, '/api/part/42/')).data.name).toBe(partName);
});

test('restricted authenticated browser cannot view Part metadata or edit values', async ({ page }) => {
  await login(page, 'task9-restricted');
  expect((await wire(page, '/api/auth/v1/auth/session')).status).toBe(200);
  expect((await wire(page, '/api/part/', 'OPTIONS')).status).toBe(403);
  expect((await wire(page, '/api/company/')).status).toBe(403);
  expect((await wire(page, '/api/company/', 'OPTIONS')).status).toBe(403);
  expect((await wire(page, '/api/part/42/')).status).toBe(403);
  expect((await wire(page, '/api/label/print/', 'OPTIONS')).status).toBe(403);
  await expect(page.getByRole('tab', { name: 'Parts', exact: true })).not.toBeVisible();
  await page.goto('/web/part/category/index/parts');
  await expect(page.getByText('Part metadata is not available to this account.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Create Part', exact: true })).toHaveCount(0);
});

test('actual logout revokes the old browser cookie; missing CSRF cannot revoke', async ({ page, context }) => {
  await login(page);
  const old = (await context.cookies()).find(c => c.name === 'sessionid');
  expect(Boolean(old)).toBe(true);
  expect((await wire(page, '/api/auth/v1/auth/session', 'DELETE', undefined, 'missing')).status).toBe(403);
  expect((await wire(page, '/api/auth/v1/auth/session')).status).toBe(200);
  const logout = responseFor(page, '/api/auth/v1/auth/session', 'DELETE');
  await page.goto('/web/logout');
  expect((await logout).status()).toBe(401);
  await page.waitForURL('**/web/login');
  await expect(page.getByLabel('login-username')).toBeVisible();
  await context.addCookies([old!]);
  expect((await wire(page, '/api/auth/v1/auth/session')).status).toBe(401);
  expect((await wire(page, '/api/part/', 'OPTIONS')).status).toBe(401);
});

test('expired persisted session differs from logout and cannot authorize', async ({ page }) => {
  await login(page, 'task9-expired');
  const seedDll = process.env.TASK9_SEED_DLL;
  if (!seedDll) throw new Error('Isolated test seed utility is required');
  // Expire only the dedicated synthetic account in the isolated DB, preserving
  // the browser's original cookie. Never expose a test-time HTTP endpoint.
  execFileSync('dotnet', [seedDll, 'expire'], { stdio: 'pipe' });
  expect((await wire(page, '/api/auth/v1/auth/session')).status).toBe(401);
  expect((await wire(page, '/api/part/', 'OPTIONS')).status).toBe(401);
});

test('Task 14 actual Company create, edit, reload and scoped metadata', async ({ page }) => {
  await login(page);
  await page.goto('/web/company/');
  await expect(page.getByRole('heading', { name: 'Companies', exact: true })).toBeVisible();
  await expect(page.getByText('Task14 browser seed', { exact: true })).toBeVisible();

  const collectionOptions = responseFor(page, '/api/company/', 'OPTIONS');
  await page.getByLabel('action-button-add-company').click();
  const metadata = await collectionOptions;
  expect(metadata.status()).toBe(200);
  const actions = (await metadata.json()).actions;
  expect(actions.POST.name.required).toBe(true);
  expect(actions.POST.currency.default).toBe('USD');
  expect(actions.POST.duplicate).toBeUndefined();
  expect(actions.POST.tags).toBeUndefined();

  const name = 'Task14 browser created';
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('text-field-name', { exact: true }).fill(name);
  await dialog.getByLabel('text-field-description', { exact: true }).fill('Task14 persisted from React');
  const createdResponse = responseFor(page, '/api/company/', 'POST');
  await dialog.getByRole('button', { name: 'Submit', exact: true }).click();
  const created = await createdResponse;
  expect(created.status()).toBe(201);
  const row = await created.json();
  expect(row.pk).toBeGreaterThan(1);
  expect(row.name).toBe(name);
  expect(row.currency).toBe('USD');
  await expect(page.getByRole('heading', { name: 'Company: ' + name, exact: true })).toBeVisible();
  await expect(page.getByLabel('task14-edit-company')).toBeVisible();
  await expect(page.getByLabel('task14-delete-company')).toHaveCount(0);

  await page.goto('/web/company/');
  await expect(page.getByRole('heading', { name: 'Companies', exact: true })).toBeVisible();
  const companySearch = page.waitForResponse(response => {
    const url = new URL(response.url());
    return url.pathname === '/api/company/' && url.searchParams.get('search') === name;
  });
  await page.getByLabel('table-search-input').fill(name);
  const searched = await companySearch;
  expect(searched.status()).toBe(200);
  const searchResult = await searched.json();
  expect(searchResult.count).toBe(1);
  expect(searchResult.results.map((company: any) => company.pk)).toEqual([row.pk]);
  await page.getByRole('row').filter({ has: page.getByText(name, { exact: true }) }).click();
  await expect(page.getByLabel('task14-edit-company')).toBeVisible();

  await page.getByLabel('task14-edit-company').click();
  const edit = page.getByRole('dialog');
  await expect(edit.getByLabel('text-field-description', { exact: true })).toHaveValue('Task14 persisted from React');
  await edit.getByLabel('text-field-description', { exact: true }).fill('Task14 browser updated');
  const patch = responseFor(page, '/api/company/' + row.pk + '/', 'PATCH');
  await edit.getByRole('button', { name: 'Submit', exact: true }).click();
  const updated = await patch;
  expect(updated.status()).toBe(200);
  expect((await updated.json()).description).toBe('Task14 browser updated');
  await page.reload();
  await expect(page.getByText('Description: Task14 browser updated', { exact: true })).toBeVisible();
  const persisted = await wire(page, '/api/company/' + row.pk + '/');
  expect(persisted.status).toBe(200);
  expect(persisted.data.name).toBe(name);
  expect(persisted.data.description).toBe('Task14 browser updated');

  const seedDll = process.env.TASK9_SEED_DLL;
  if (!seedDll) throw new Error('Isolated Task 14 verifier is required');
  execFileSync('dotnet', [seedDll, 'verify-task14', String(row.pk)], { stdio: 'pipe' });
});

test('Task 14 Company UI and API deny an account without Company view grants', async ({ page }) => {
  await login(page, 'task9-restricted');
  await page.goto('/web/company/');
  await expect(page.getByText('Company catalog is not available to this account.', { exact: true })).toBeVisible();
  await expect(page.getByTestId('task14-company-index')).toHaveCount(0);
  expect((await wire(page, '/api/company/')).status).toBe(403);
  expect((await wire(page, '/api/company/', 'OPTIONS')).status).toBe(403);
});

const categoryRoute = '/api/part/category/';
const categoryPage = (pk: number) => '/web/part/category/' + pk + '/details';

test.describe('Task 11 Category acceptance', () => {
  test.beforeAll(async () => {
    // The preceding eight P1 scenarios share this runner's source IP and can
    // consume nine of ten login permits. Allow the real one-minute fixed
    // window to replenish before the two additional logins. No retries,
    // forwarded-IP spoofing, or relaxed production configuration.
    await new Promise<void>(resolve => setTimeout(resolve, 61000));
  });

test('Task 11 actual Category create, edit, move, reload and empty delete', async ({ page }) => {
  await login(page, 'task11-editor');
  await page.getByRole('tab', { name: 'Parts', exact: true }).click();
  await expect(page.getByRole('row').filter({ has: page.getByText('Task11 visible root', { exact: true }) })).toBeVisible();
  const existing = await wire(page, categoryRoute);
  expect(existing.status).toBe(200);
  const destination = existing.data.find((row: any) => row.name === 'Task11 destination').pk;
  const deletable = existing.data.find((row: any) => row.name === 'Task11 deletable').pk;
  const createOptions = responseFor(page, categoryRoute, 'OPTIONS');
  await page.getByLabel('action-button-add-part-category').click();
  expect((await createOptions).status()).toBe(200);
  const createDialog = page.getByRole('dialog');
  await expect(createDialog.getByLabel('tree-field-default_location')).toHaveCount(0);
  await expect(createDialog.getByLabel('boolean-field-starred')).toHaveCount(0);
  await createDialog.getByLabel('text-field-name', { exact: true }).fill('Task11 browser created');
  const createdResponse = responseFor(page, categoryRoute, 'POST');
  await createDialog.getByRole('button', { name: 'Submit', exact: true }).click();
  const created = await createdResponse;
  expect(created.status()).toBe(201);
  const pk = (await created.json()).pk;
  await page.goto(categoryPage(pk));
  await expect(page.getByLabel('task11-edit-category')).toBeVisible();
  await expect(page.getByLabel('task11-delete-category')).toHaveCount(0);
  await page.getByLabel('task11-edit-category').click();
  const edit = page.getByRole('dialog');
  await expect(edit.getByLabel('tree-field-default_location')).toHaveCount(0);
  await expect(edit.getByLabel('boolean-field-starred')).toHaveCount(0);
  await edit.getByLabel('text-field-name', { exact: true }).fill('Task11 browser renamed');
  const parentField = edit.getByLabel('tree-field-parent');
  const treeResponse = responseFor(page, categoryRoute + 'tree/');
  await parentField.click();
  // Validate the actual TreeField request, not a separate test-only API call.
  const tree = await treeResponse;
  expect(tree.status()).toBe(200);
  const candidates = await tree.json();
  expect(Array.isArray(candidates)).toBe(true);
  expect(candidates.some((node: any) => node.pk === destination && node.name === 'Task11 destination')).toBe(true);

  // Pinned Mantine 9.7.3 renders TreeSelectOption as a Combobox.Option
  // within a portalled listbox; the custom node renderer has a labelled
  // chevron, so its computed accessible name need not equal the bare name.
  // Scope to the visible dropdown and click the exact rendered label, not
  // a same-name breadcrumb or table row. No forced clicks or API fallback.
  const destinationLabel = page.locator('[role="listbox"]:visible')
    .locator('[role="option"]').getByText('Task11 destination', { exact: true });
  try {
    await expect(destinationLabel).toBeVisible();
    await destinationLabel.click();
    await expect(parentField).toHaveValue('Task11 destination');
  } catch (error) {
    // Bounded diagnostics for synthetic tree UI only; no DOM snapshots,
    // raw request/response payloads, cookies, credentials or storage state.
    const dropdowns = await page.locator('[role="listbox"]').evaluateAll(boxes =>
      boxes.slice(0, 8).map(box => ({
        visible: box.getClientRects().length > 0 && getComputedStyle(box).visibility !== 'hidden',
        options: box.querySelectorAll('[role="option"]').length,
        hiddenFromAccessibility: !!box.closest('[aria-hidden="true"],[inert]'),
        destinationPresent: Array.from(box.querySelectorAll('[role="option"]'))
          .some(option => option.textContent?.includes('Task11 destination'))
      }))
    );
    console.log('TASK11 TREE DIAGNOSTIC', JSON.stringify({ dropdowns }));
    throw error;
  }
  const editedResponse = responseFor(page, categoryRoute + pk + '/', 'PATCH');
  await edit.getByRole('button', { name: 'Submit', exact: true }).click();
  const edited = await editedResponse;
  expect(edited.status()).toBe(200);
  expect(edited.request().postDataJSON()?.parent).toBe(destination);
  await page.reload();
  await expect(page.getByText('Task11 browser renamed', { exact: true }).first()).toBeVisible();
  const persisted = await wire(page, categoryRoute + pk + '/');
  expect(persisted.status).toBe(200);
  expect(persisted.data.parent).toBe(destination);
  expect(persisted.data.pathstring).toBe('Task11 destination/Task11 browser renamed');
  await page.goto(categoryPage(deletable));
  await page.getByLabel('task11-delete-category').click();
  const deletedResponse = responseFor(page, categoryRoute + deletable + '/', 'DELETE');
  await page.getByRole('dialog').getByRole('button', { name: 'Delete', exact: true }).click();
  expect((await deletedResponse).status()).toBe(204);
  expect((await wire(page, categoryRoute + deletable + '/')).status).toBe(404);
});

test('Task 11 actual reader UI and server deny hidden and unauthorized mutations', async ({ page }) => {
  await login(page, 'task11-reader');
  await page.getByRole('tab', { name: 'Parts', exact: true }).click();
  await expect(page.getByRole('row').filter({ has: page.getByText('Task11 visible root', { exact: true }) })).toBeVisible();
  await expect(page.getByText('Task11 hidden root', { exact: true })).toHaveCount(0);
  await expect(page.getByLabel('action-button-add-part-category')).toHaveCount(0);
  const rows = await wire(page, categoryRoute);
  expect(rows.status).toBe(200);
  expect(rows.data.map((r: any) => r.name)).toEqual(['Task11 visible root']);
  const pk = rows.data[0].pk;
  await page.goto(categoryPage(pk));
  await expect(page.getByText('Task11 visible root', { exact: true }).first()).toBeVisible();
  await expect(page.getByLabel('task11-edit-category')).toHaveCount(0);
  await expect(page.getByLabel('task11-delete-category')).toHaveCount(0);
  expect((await wire(page, categoryRoute + pk + '/', 'PATCH', { name: 'Denied' })).status).toBe(403);
  expect((await wire(page, categoryRoute, 'POST', { name: 'Denied' })).status).toBe(403);
  expect((await wire(page, categoryRoute + pk + '/')).data.name).toBe('Task11 visible root');
});

});

test('Task 12 actual readonly Part UI and server deny writes', async ({ page }) => {
  await login(page, 'task12-reader');
  await page.getByRole('tab', { name: 'Parts', exact: true }).click();
  await expect(page.getByRole('row').filter({ has: page.getByText(partName, { exact: true }) })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Create Part', exact: true })).toHaveCount(0);
  const visible = await wire(page, '/api/part/?limit=25');
  expect(visible.status).toBe(200);
  expect(visible.data.count).toBe(1);
  expect(visible.data.results.map((p: any) => p.pk)).toEqual([42]);
  await page.getByRole('row').filter({ has: page.getByText(partName, { exact: true }) }).click();
  await expect(page.getByText(partDescription, { exact: true }).first()).toBeVisible();
  await expect(page.getByLabel('task12-edit-part')).toHaveCount(0);
  await expect(page.getByLabel('task12-delete-part')).toHaveCount(0);
  const options = await wire(page, '/api/part/42/', 'OPTIONS');
  expect(Object.keys(options.data.actions)).toEqual(['GET']);
  expect((await wire(page, '/api/part/', 'POST', { name: 'Reader forbidden' })).status).toBe(403);
  expect((await wire(page, '/api/part/42/', 'PATCH', { name: 'Reader forbidden' })).status).toBe(403);
  expect((await wire(page, '/api/part/42/', 'DELETE')).status).toBe(403);
  expect((await wire(page, '/api/part/42/')).data.name).toBe(partName);
});

test.describe('Task 13 Parameters acceptance', () => {
  test.beforeAll(async () => {
    // Keep the genuine one-minute login rate limiter, no test bypass.
    await new Promise<void>(resolve => setTimeout(resolve, 61000));
  });

  test('Task 13 actual React template default and inherited Parameter save reload', async ({ page }) => {
    test.setTimeout(150000);
    await login(page, 'task13-editor');
    await page.goto('/web/part/category/index/parameter_templates');
    const templates = page.getByTestId('task13-template-panel');
    await templates.getByRole('button', { name: 'Create template', exact: true }).click();
    const templateForm = templates.getByTestId('task13-template-form');
    await expect(templateForm, 'Create template must render its writable OPTIONS form').toBeVisible({ timeout: 10000 });
    const name = templateForm.getByRole('textbox', { name: 'Name', exact: true });
    await expect(name, 'Required Name has a stable accessible name').toBeVisible({ timeout: 10000 });
    await expect(name).toHaveJSProperty('required', true);
    await name.fill('Task13 browser length');
    await templateForm.getByRole('textbox', { name: 'Units', exact: true }).fill('mm');
    const createdTemplate = responseFor(page, '/api/parameter/template/', 'POST');
    await templates.getByRole('button', { name: 'Save parameters' }).click();
    const templateResponse = await createdTemplate;
    expect(templateResponse.status()).toBe(201);
    const template = (await templateResponse.json()).pk;
    await expect(templates.getByText('Task13 browser length', { exact: true })).toBeVisible();

    const categories = await wire(page, categoryRoute);
    expect(categories.status).toBe(200);
    const category = categories.data.find((r: any) => r.name === 'Task13 browser category').pk;
    await page.goto('/web/part/category/' + category + '/category_parameters');
    const assignments = page.getByTestId('task13-assignment-panel');
    await assignments.getByRole('button', { name: 'Create default', exact: true }).click();
    const assignmentForm = assignments.getByTestId('task13-assignment-form');
    await expect(assignmentForm).toBeVisible({ timeout: 10000 });
    await assignmentForm.getByLabel('Template', { exact: true }).selectOption(String(template));
    await assignmentForm.getByRole('textbox', { name: 'Default value', exact: true }).fill('1 cm');
    const assigned = responseFor(page, '/api/part/category/parameters/', 'POST');
    await assignments.getByRole('button', { name: 'Save parameters' }).click();
    expect((await assigned).status()).toBe(201);
    await page.reload();
    await expect(assignments.getByText('1 cm', { exact: true })).toBeVisible();

    // Use the actual pinned Part form. No direct API mutation substitutes for UI.
    await page.goto('/web/part/category/' + category + '/parts');
    await page.getByRole('button', { name: 'Create Part', exact: true }).click();
    const form = page.getByRole('dialog');
    await form.getByLabel('text-field-name', { exact: true }).fill('Task13 browser inherited part');
    const copy = form.getByLabel('boolean-field-copy_category_parameters');
    await expect(copy).toBeVisible();
    await copy.check();
    const createdPart = responseFor(page, '/api/part/', 'POST');
    await form.getByRole('button', { name: 'Submit', exact: true }).click();
    const partResponse = await createdPart;
    expect(partResponse.status()).toBe(201);
    expect(partResponse.request().postDataJSON().copy_category_parameters).toBe(true);
    const part = (await partResponse.json()).pk;
    await page.goto('/web/part/' + part + '/parameters');
    const parameters = page.getByTestId('task13-value-panel');
    await expect(parameters.getByText('1 cm', { exact: true })).toBeVisible();
    await expect(parameters.getByText('Normalized: 10 mm')).toBeVisible();
    await parameters.getByRole('button', { name: 'Select Task13 browser length' }).click();
    await expect(parameters.getByRole('button', { name: 'Edit selected' })).toBeVisible();
    await expect(parameters.getByRole('button', { name: 'Delete selected' })).toHaveCount(0);
    await parameters.getByRole('button', { name: 'Edit selected' }).click();
    const values = await wire(page, '/api/parameter/?model_type=part&model_id=' + part);
    expect(values.status).toBe(200);
    const pk = values.data.find((r: any) => r.template === template).pk;
    const editForm = parameters.getByTestId('task13-value-form');
    await expect(editForm).toBeVisible({ timeout: 10000 });
    const editData = editForm.getByRole('textbox', { name: 'Data', exact: true });
    await expect(editData).toHaveJSProperty('required', true);
    await editData.fill('1 kg');
    const rejected = responseFor(page, '/api/parameter/' + pk + '/', 'PATCH');
    await parameters.getByRole('button', { name: 'Save parameters' }).click();
    expect((await rejected).status()).toBe(400);
    await expect(parameters.getByText(/Invalid physical value or incompatible units/)).toBeVisible();
    expect((await wire(page, '/api/parameter/' + pk + '/')).data.data_numeric).toBe(10);
    await editData.fill('2 cm');
    const updated = responseFor(page, '/api/parameter/' + pk + '/', 'PATCH');
    await parameters.getByRole('button', { name: 'Save parameters' }).click();
    expect((await updated).status()).toBe(200);
    await page.reload();
    await expect(parameters.getByText('2 cm', { exact: true })).toBeVisible();
    await expect(parameters.getByText('Normalized: 20 mm')).toBeVisible();
    const seedDll = process.env.TASK9_SEED_DLL;
    if (!seedDll) throw new Error('Isolated seed utility is required');
    execFileSync('dotnet', [seedDll, 'verify-task13', String(part), String(template)], { stdio: 'pipe' });

    // Exercise a manual value on a different already-persisted authorized Part.
    await page.goto('/web/part/42/parameters');
    const manual = page.getByTestId('task13-value-panel');
    await manual.getByRole('button', { name: 'Create parameter', exact: true }).click();
    const manualForm = manual.getByTestId('task13-value-form');
    await expect(manualForm).toBeVisible({ timeout: 10000 });
    await manualForm.getByLabel('Template', { exact: true }).selectOption(String(template));
    const manualData = manualForm.getByRole('textbox', { name: 'Data', exact: true });
    await expect(manualData).toHaveJSProperty('required', true);
    await manualData.fill('3 cm');
    const manualResponse = responseFor(page, '/api/parameter/', 'POST');
    await manual.getByRole('button', { name: 'Save parameters' }).click();
    const manualCreated = await manualResponse;
    expect(manualCreated.status()).toBe(201);
    expect((await manualCreated.json()).data_numeric).toBe(30);
    await page.reload();
    await expect(manual.getByText('3 cm', { exact: true })).toBeVisible();
  });

  test('Task 13 actual React collection-only reader cannot see or mutate templates', async ({ page }) => {
    await login(page, 'task13-reader');
    await page.goto('/web/part/category/index/parameter_templates');
    const panel = page.getByTestId('task13-template-panel');
    await expect(panel).toBeVisible();
    await expect(panel.getByRole('button', { name: 'Create template' })).toHaveCount(0);
    const list = await wire(page, '/api/parameter/template/?limit=20');
    expect(list.status).toBe(200);
    expect(list.data.count).toBe(0);
    await expect(panel.getByText('Task13 browser length', { exact: true })).toHaveCount(0);
    expect((await wire(page, '/api/parameter/template/', 'POST', { name: 'Denied' })).status).toBe(403);
    await page.goto('/web/part/42/parameters');
    const parameters = page.getByTestId('task13-value-panel');
    await expect(parameters).toBeVisible();
    await expect(parameters.getByRole('button', { name: 'Create parameter' })).toHaveCount(0);
  });
});
