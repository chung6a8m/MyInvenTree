import assert from 'node:assert/strict';
import { chromium } from '@playwright/test';

const origin = 'http://127.0.0.1:4173';
const kestrel = 'http://127.0.0.1:8000';
const password = process.env.P0_SPIKE_PASSWORD;
assert.ok(password && password.length >= 24, 'Runner-local test credentials required');
const machine1 = '00000000-0000-4000-8000-000000000001';
const machine2 = '00000000-0000-4000-8000-000000000002';
const browser = await chromium.launch({ headless: true });
let failures = 0;
const results = [];
const check = async (name, fn) => {
  try {
    await fn();
    results.push({ name, result: 'works' });
    console.log('WORKS ' + name);
  } catch (error) {
    failures++;
    results.push({ name, result: 'fails' });
    // Do not log arbitrary error messages, credential-bearing browser traces,
    // cookies, screenshots or response bodies.
    console.log('FAILS ' + name + ' (' + error.name + ')');
  }
};
const fresh = () => browser.newContext({ locale: 'en-US', viewport: { width: 1440, height: 900 } });
async function request(page, path, method = 'GET', body, csrf = true) {
  return page.evaluate(async ({ path, method, body, csrf }) => {
    const headers = { Accept: 'application/json' };
    const token = document.cookie.split('; ').find(s => s.startsWith('csrftoken='))?.split('=')[1];
    if (csrf && token) headers['X-CSRFToken'] = token;
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const res = await fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
    const contentType = res.headers.get('content-type') || '';
    return { status: res.status, body: contentType.includes('application/json') ? await res.json() : null };
  }, { path, method, body, csrf });
}
const status = (actual, expected, context = 'HTTP') => {
  if (actual.status !== expected)
    console.log('STATUS ' + context + ' expected=' + expected + ' actual=' + actual.status);
  assert.equal(actual.status, expected);
};

// Browser context API requests share its cookie jar. Compare the actual
// Kestrel response with the Vite-proxied one (same host, different ports).
// Never print cookies, response bodies, or arbitrary exception messages.
async function compareOptions(ctx, path, expected, body) {
  const headers = { Accept: 'application/json' };
  const options = { method: 'OPTIONS', headers, ...(body === undefined ? {} : { data: body }) };
  const direct = await ctx.request.fetch(kestrel + path, options);
  const proxy = await ctx.request.fetch(origin + path, options);
  console.log('OPTIONS regression ' + path + ' expected=' + expected +
    ' direct=' + direct.status() + ' proxy=' + proxy.status());
  assert.equal(direct.status(), expected);
  assert.equal(proxy.status(), expected);
  assert.match(direct.headers()['content-type'] || '', /application\/json/);
  assert.match(proxy.headers()['content-type'] || '', /application\/json/);
  assert.deepEqual(await proxy.json(), await direct.json());
}
function observe(page, predicate, options) {
  const response = page.waitForResponse(predicate, options);
  // A locator may fail before the response is awaited. Prevent an unhandled
  // rejection without masking the rejection when this promise is awaited.
  response.catch(() => {});
  return response;
}
const wireLogin = async (page, username = 'p0-admin') => {
  status(await request(page, '/api/auth/v1/auth/session'), 401);
  const res = await request(page, '/api/auth/v1/auth/login', 'POST', { username, password });
  status(res, 200);
  assert.equal(res.body.meta.is_authenticated, true);
};
try {
  const wire = await fresh();
  const page = await wire.newPage();
  await page.goto(origin + '/p0-wire.html');
  await check('proxy regression: anonymous OPTIONS reaches Kestrel, no untrusted CORS grant', async () => {
    await compareOptions(wire, '/api/part/', 401);
    const preflight = await wire.request.fetch(origin + '/api/part/', {
      method: 'OPTIONS',
      headers: { Origin: 'https://untrusted.invalid', 'Access-Control-Request-Method': 'POST' }
    });
    assert.equal(preflight.status(), 401);
    assert.equal(preflight.headers()['access-control-allow-origin'], undefined);
    assert.equal(preflight.headers()['access-control-allow-credentials'], undefined);
  });
  await check('wire: anonymous bootstrap/session/protected OPTIONS', async () => {
    const info = await request(page, '/api/');
    status(info, 200);
    assert.equal(info.body.apiVersion, 570);
    const session = await request(page, '/api/auth/v1/auth/session');
    status(session, 401);
    assert.equal(session.body.meta.is_authenticated, false);
    status(await request(page, '/api/part/', 'OPTIONS'), 401);
    const csrfCookie = (await wire.cookies()).find(c => c.name === 'csrftoken');
    assert.ok(csrfCookie && !csrfCookie.httpOnly && csrfCookie.sameSite === 'Lax');
    assert.equal(csrfCookie.path, '/');
  });
  await check('wire: login rejects missing CSRF and invalid password', async () => {
    status(await request(page, '/api/auth/v1/auth/login', 'POST', { username: 'p0-admin', password }, false), 403);
    const csrfCookie = (await wire.cookies()).find(c => c.name === 'csrftoken');
    assert.ok(csrfCookie);
    const foreign = await wire.request.post(origin + '/api/auth/v1/auth/login', {
      headers: { Origin: 'https://untrusted.invalid', 'X-CSRFToken': csrfCookie.value },
      data: { username: 'p0-admin', password }
    });
    assert.equal(foreign.status(), 403);
    status(await request(page, '/api/auth/v1/auth/login', 'POST', { username: 'p0-admin', password: 'invalid-test-value' }), 400);
    status(await request(page, '/api/auth/v1/auth/session'), 401);
  });
  await check('wire: real cookie login/session/roles and React auxiliary routes', async () => {
    await wireLogin(page);
    const session = await request(page, '/api/auth/v1/auth/session');
    status(session, 200);
    assert.equal(session.body.meta.is_authenticated, true);
    const roles = await request(page, '/api/user/me/roles/');
    status(roles, 200);
    assert.equal(roles.body.is_superuser, true);
    const user = await request(page, '/api/user/me/?roles=true');
    status(user, 200);
    assert.equal(user.body.pk, 1);
    status(await request(page, '/auth/'), 200);
    const cookie = (await wire.cookies()).find(c => c.name === 'sessionid');
    assert.ok(cookie && cookie.httpOnly && cookie.sameSite === 'Lax' && cookie.path === '/' && !cookie.secure);
    assert.ok(cookie.expires * 1000 > Date.now());
    assert.equal(await page.evaluate(() => document.cookie.includes('sessionid=')), false);
    const csrfCookie = (await wire.cookies()).find(c => c.name === 'csrftoken');
    assert.ok(csrfCookie && !csrfCookie.httpOnly && csrfCookie.sameSite === 'Lax');
    assert.equal(csrfCookie.path, '/');
  });
  await check('proxy regression: authenticated collection/detail and dependent OPTIONS JSON', async () => {
    await compareOptions(wire, '/api/part/', 200);
    await compareOptions(wire, '/api/part/1/', 200);
    const body = { plugin: 'inventreelabelmachine', template: 1, items: [1], machine: machine1 };
    await compareOptions(wire, '/api/label/print/', 200, body);
    await compareOptions(wire, '/api/label/print/', 200, { ...body, machine: machine2 });
  });
  await check('wire: create/edit OPTIONS and dependent OPTIONS body', async () => {
    const create = await request(page, '/api/part/', 'OPTIONS');
    status(create, 200);
    assert.equal(create.body.actions.POST.name.required, true);
    const edit = await request(page, '/api/part/1/', 'OPTIONS');
    status(edit, 200);
    assert.ok(edit.body.actions.PUT.name);
    assert.equal(edit.body.actions.PATCH, undefined);
    status(await request(page, '/api/part/1/'), 200);
    const body = { plugin: 'inventreelabelmachine', template: 1, items: [1], machine: machine1 };
    const first = await request(page, '/api/label/print/', 'OPTIONS', body);
    const second = await request(page, '/api/label/print/', 'OPTIONS', { ...body, machine: machine2 });
    for (const response of [first, second]) status(response, 200);
    const media = r => r.body.actions.POST.driver_options.child.children.label.default;
    assert.equal(media(first), '12');
    assert.equal(media(second), '24');
    status(await request(page, '/api/label/print/', 'OPTIONS', { ...body, machine: 'unknown' }), 400);
    status(await request(page, '/api/not-implemented/'), 404);
  });
  await check('wire: logout CSRF, revocation and stale-cookie replay', async () => {
    const cookie = (await wire.cookies()).find(c => c.name === 'sessionid');
    assert.ok(cookie);
    status(await request(page, '/api/auth/v1/auth/session', 'DELETE', undefined, false), 403);
    status(await request(page, '/api/auth/v1/auth/session'), 200);
    const logout = await request(page, '/api/auth/v1/auth/session', 'DELETE');
    status(logout, 401);
    assert.equal(logout.body.meta.is_authenticated, false);
    await wire.addCookies([cookie]);
    status(await request(page, '/api/auth/v1/auth/session'), 401);
    status(await request(page, '/api/part/', 'OPTIONS'), 401);
  });
  await wire.close();

  await check('wire: authenticated restricted actor gets 403, not 401', async () => {
    const ctx = await fresh();
    try {
      const p = await ctx.newPage();
      await p.goto(origin + '/p0-wire.html');
      await wireLogin(p, 'p0-restricted');
      status(await request(p, '/api/auth/v1/auth/session'), 200);
      await compareOptions(ctx, '/api/part/', 403);
      await compareOptions(ctx, '/api/label/print/', 403, { machine: machine2 });
      status(await request(p, '/api/part/', 'OPTIONS'), 403);
      status(await request(p, '/api/label/print/', 'OPTIONS', { machine: machine2 }), 403);
    } finally { await ctx.close(); }
  });

  // Actual pinned app login and actual upstream form components, no Playwright
  // route interception or replacement responses. Full Part navigation is not claimed.
  const ui = await fresh();
  const uiPage = await ui.newPage();
  uiPage.setDefaultTimeout(45000);
  uiPage.on('response', r => {
    const path = new URL(r.url()).pathname;
    if (path.startsWith('/api/') || path === '/auth/') {
      // Only the method, HTTP status and known route, no headers/body/query.
      if (/^\/(api\/(auth\/v1\/(auth\/(login|session)|config)|user\/me\/(roles\/)?|part\/(1\/)?|label\/print\/|settings\/(global|user)\/|generic\/status\/|icons\/)?|auth\/)$/u.test(path))
        console.log('REACT HTTP ' + r.request().method() + ' ' + path + ' ' + r.status());
      else if (r.status() >= 400) console.log('REACT HTTP unsupported route ' + r.status());
    }
  });
  let loggedIn = false;
  await check('React: anonymous SPA renders login and server-info request', async () => {
    const serverInfo = observe(uiPage, r => new URL(r.url()).pathname === '/api/' && r.status() === 200, { timeout: 90000 });
    await uiPage.goto(origin + '/web/login', { timeout: 90000 });
    await uiPage.getByLabel('login-username').waitFor({ timeout: 90000 });
    await uiPage.getByLabel('login-password').waitFor();
    await serverInfo;
  });
  await check('React: actual login UI calls Kestrel and loads authenticated user', async () => {
    await uiPage.getByLabel('login-username').fill('p0-admin');
    await uiPage.getByLabel('login-password').fill(password);
    const login = observe(uiPage, r => new URL(r.url()).pathname === '/api/auth/v1/auth/login' && r.request().method() === 'POST', { timeout: 60000 });
    const user = observe(uiPage, r => new URL(r.url()).pathname === '/api/user/me/' && new URL(r.url()).searchParams.get('roles') === 'true', { timeout: 60000 });
    await uiPage.getByRole('button', { name: /^Log in$/i }).click();
    assert.equal((await login).status(), 200);
    assert.equal((await user).status(), 200);
    await uiPage.waitForURL(/\/web(\/home)?\/?(?:[?#].*)?$/, { timeout: 60000 });
    loggedIn = true;
  });
  if (loggedIn) {
    await check('React: upstream OptionsApiForm renders POST fields and PATCH/GET edit fields', async () => {
      await uiPage.evaluate(async () => {
        // Vite serves this test-only module from the pinned checkout.
        const { mountProbe } = await import('/p0-form-harness.tsx');
        mountProbe();
      });
      const probe = uiPage.locator('#p0-probe');
      const options = path => observe(uiPage, r => new URL(r.url()).pathname === path && r.request().method() === 'OPTIONS' && r.status() === 200);
      const create = options('/api/part/');
      await probe.getByRole('button', { name: 'Probe create form' }).click();
      await create;
      await probe.getByLabel('text-field-name').waitFor();
      const edit = options('/api/part/1/');
      const get = observe(uiPage, r => new URL(r.url()).pathname === '/api/part/1/' && r.request().method() === 'GET' && r.status() === 200);
      await probe.getByRole('button', { name: 'Probe edit form' }).click();
      await edit;
      await get;
      const name = probe.getByLabel('text-field-name');
      await name.waitFor();
      await uiPage.waitForFunction(() => Array.from(document.querySelectorAll('#p0-probe input')).some(i => i.value === 'P0 synthetic part'));
    });
    await check('React: upstream DependentField sends changed machine and renders child', async () => {
      const probe = uiPage.locator('#p0-probe');
      const first = observe(uiPage, r => new URL(r.url()).pathname === '/api/label/print/' && r.request().method() === 'OPTIONS' && r.status() === 200);
      await probe.getByRole('button', { name: 'Probe dependent form' }).click();
      await first;
      await probe.getByLabel('choice-field-driver_options.label').waitFor();
      const changed = observe(uiPage, r => {
        if (new URL(r.url()).pathname !== '/api/label/print/' || r.request().method() !== 'OPTIONS') return false;
        try { return r.request().postDataJSON()?.machine === machine2; } catch { return false; }
      });
      await probe.getByLabel('text-field-machine').fill(machine2);
      const res = await changed;
      assert.equal(res.status(), 200);
      assert.equal((await res.json()).actions.POST.driver_options.child.children.label.default, '24');
      await probe.getByLabel('choice-field-driver_options.label').waitFor();
    });
    await check('React: logout UI and revoked browser session', async () => {
      const cookie = (await ui.cookies()).find(c => c.name === 'sessionid');
      assert.ok(cookie);
      await uiPage.goto(origin + '/web/logout');
      await uiPage.waitForURL('**/web/login');
      await uiPage.getByLabel('login-username').waitFor();
      await ui.addCookies([cookie]);
      status(await request(uiPage, '/api/auth/v1/auth/session'), 401);
    });
  } else {
    for (const name of ['React: create/edit form', 'React: dependent form', 'React: logout'])
      results.push({ name, result: 'unknown (login failed)' });
  }
  await ui.close();
} finally {
  await browser.close();
  console.log(JSON.stringify({ results, failures }, null, 2));
}
if (failures) process.exitCode = 1;
