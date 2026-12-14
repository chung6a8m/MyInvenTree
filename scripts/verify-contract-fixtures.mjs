import { readdirSync, readFileSync } from 'node:fs';
import { join, basename, resolve, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

export const BASELINE = Object.freeze({tag: '1.7.6', sha: '0a803ef22a736a479439a73d4776ed26abb59924'});
export const ROOT = fileURLToPath(new URL('../tests/Compatibility/Fixtures/', import.meta.url));
export const CASES = Object.freeze({
  'auth-bootstrap-01': ['boot-auth', 'GET', '/api/'],
  'auth-session-anonymous-01': ['boot-auth', 'GET', '/api/auth/v1/auth/session'],
  'auth-login-01': ['boot-auth', 'POST', '/api/auth/v1/auth/login'],
  'auth-session-01': ['boot-auth', 'GET', '/api/auth/v1/auth/session'],
  'auth-roles-01': ['boot-auth', 'GET', '/api/user/me/roles/'],
  'auth-logout-01': ['boot-auth', 'DELETE', '/api/auth/v1/auth/session'],
  'auth-expired-01': ['boot-auth', 'GET', '/api/auth/v1/auth/session'],
  'part-form-options-01': ['part-form', 'OPTIONS', '/api/part/'],
  'part-form-edit-options-01': ['part-form', 'OPTIONS'],
  'part-form-dependent-01': ['part-form', 'OPTIONS', '/api/label/print/'],
  'part-form-permission-01': ['part-form', 'OPTIONS', '/api/part/'],
});
export const REDACTED = '[REDACTED]';
const object = v => v !== null && typeof v === 'object' && !Array.isArray(v);
const nonempty = v => typeof v === 'string' && v.trim().length > 0 && !/^<.*>$/.test(v);
const has = (v, k) => Object.hasOwn(v, k);
export const sensitive = k => /^(?:authorization|proxyauthorization|cookie|setcookie|password[12]?|passwd|secret|clientsecret|apikey|privatekey|token|accesstoken|refreshtoken|idtoken|csrftoken|xcsrftoken|sessionid|sessiontoken|xsessiontoken|xapikey|otp|credentials?)$/i.test(k.replace(/[^a-z0-9]/gi, ''));

function fail(message) { throw new Error(message); }
function check(condition, message) { if (!condition) fail(message); }
// Permission map keys can coincide with credential field names. The exception
// is restricted to a known roles response path and exact permission verbs.
export const isPermissionList = v => Array.isArray(v) && v.every(x => ['add','change','delete','view'].includes(x));
function scan(value, path = [], roleMap = false) {
  if (typeof value === 'string') {
    check(!/authorization\s*:\s*(?:token|bearer|basic)\s+(?!\[REDACTED\])[\w+./=-]+|^(?:token|bearer|basic)\s+(?!\[REDACTED\])(?=[\w+./=-]*\d|[\w+./=-]{20,})[\w+./=-]+$/i.test(value), 'credential-like string');
    check(!/\beyJ[\w-]+\.[\w-]+\.[\w-]+\b|-----BEGIN [A-Z ]*PRIVATE KEY-----|\b(?:gh[pousr]_|github_pat_|sk_live_)[a-z0-9_]+/i.test(value), 'credential-like string');
    check(!/(?:password|passwd|api[_-]?key|access[_-]?token|sessionid|csrftoken|secret)\s*[=:]\s*(?!\[REDACTED\])[\w+./=-]{3,}/i.test(value), 'credential-like string');
    check(!/^<[^>]+>$/.test(value), 'template placeholder');
  } else if (Array.isArray(value)) {
    value.forEach((v,i) => scan(v, [...path, String(i)], roleMap));
  } else if (object(value)) {
    for (const [k, v] of Object.entries(value)) {
      const permissionEntry = roleMap && path.join('/') === 'expected/body/permissions';
      if (permissionEntry) check(isPermissionList(v), 'permission map must retain permission verbs, not redacted values');
      else if (sensitive(k)) check(v === REDACTED || v === null, 'unredacted credential field');
      scan(v, [...path, k], roleMap);
    }
  }
}
function headers(v) {
  check(object(v), 'headers must be an object');
  const names = new Set();
  for (const [k, val] of Object.entries(v)) {
    check(/^[!#$%&'*+.^_\x60|~0-9a-z-]+$/i.test(k) && typeof val === 'string' && !/[\r\n]/.test(val), 'invalid header');
    check(!names.has(k.toLowerCase()), 'duplicate header');
    names.add(k.toLowerCase());
  }
}
export function validateFixture(f, file, root = ROOT) {
  check(object(f), 'fixture must be an object');
  scan(f, [], f.case_id === 'auth-roles-01');
  for (const k of ['case_id','source','captured_at','role','preconditions']) check(nonempty(f[k]), 'missing or empty ' + k);
  check(/^[a-z0-9]+(?:-[a-z0-9]+)+$/.test(f.case_id) && has(CASES, f.case_id), 'unknown case_id');
  const [folder, method, path] = CASES[f.case_id];
  check(relative(root, file) === join(folder, f.case_id + '.json'), 'case path mismatch');
  check(object(f.upstream) && f.upstream.tag === BASELINE.tag && f.upstream.sha === BASELINE.sha, 'upstream baseline mismatch');
  check(/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,3})?(?:Z|[+-]\d\d:\d\d)$/.test(f.captured_at) && Number.isFinite(Date.parse(f.captured_at)), 'invalid captured_at');
  check(object(f.request) && f.request.method === method, 'missing or incorrect request method');
  const url = f.request.url;
  check(typeof url === 'string' && url.startsWith('/api/') && !url.startsWith('//') && !/[\s\\#]/.test(url), 'request URL must be relative API URL');
  let parsed;
  try { parsed = new URL(url, 'http://localhost'); } catch { fail('invalid request URL'); }
  check(parsed.origin === 'http://localhost' && parsed.pathname.startsWith('/api/'), 'invalid API URL');
  if (path) check(parsed.pathname === path, 'incorrect audited route');
  else if (f.case_id === 'part-form-edit-options-01') check(/^\/api\/part\/[1-9]\d*\/$/.test(parsed.pathname), 'incorrect audited Part detail route');
  check(url.split('?')[0] === parsed.pathname, 'noncanonical API path');
  for (const [k, v] of parsed.searchParams) {
    if (sensitive(k)) check(v === REDACTED, 'unredacted credential in URL');
    scan(v);
  }
  headers(f.request.headers);
  check(has(f.request, 'body'), 'missing request body');
  check(object(f.expected) && Number.isInteger(f.expected.status) && f.expected.status >= 100 && f.expected.status <= 599, 'invalid expected status');
  headers(f.expected.headers);
  check(has(f.expected, 'body'), 'missing expected body');
  validateObservedExchange(f);
  check(Array.isArray(f.domain_assertions) && f.domain_assertions.every(nonempty), 'invalid domain_assertions');
  check(object(f.review) && f.review.status === 'Captured' && nonempty(f.review.reviewer) && nonempty(f.review.notes), 'missing capture review');
  return f.case_id;
}
// Validate the observed pinned case, not just the JSON envelope. This also
// runs during HAR preflight; paired evidence is validated only at commit gate.
function validateObservedExchange(f) {
  const {status, body} = f.expected;
  const action = name => body?.actions?.[name];
  const cookie = Object.entries(f.request.headers).some(([k,v]) => k.toLowerCase() === 'cookie' && v === REDACTED);
  switch (f.case_id) {
    case 'auth-bootstrap-01':
      check(status === 200 && body?.version === BASELINE.tag && Number.isInteger(body.apiVersion)
        && object(body.settings), 'bootstrap capture must contain baseline server info');
      break;
    case 'auth-login-01':
    case 'auth-session-01':
      check(status === 200 && body?.status === 200 && body?.meta?.is_authenticated === true
        && object(body.data?.user) && nonempty(body.data.user.username)
        && Array.isArray(body.data.methods) && body.data.methods.some(m => m?.method === 'password'),
        f.case_id === 'auth-login-01' ? 'login capture must show successful password authentication' : 'session capture must show successful password authentication');
      if (f.case_id === 'auth-login-01') check(object(f.request.body) && nonempty(f.request.body.username)
        && f.request.body.password === REDACTED && f.request.body.username === body.data.user.username,
        'login request must contain matching user and redacted password');
      check(cookie, 'authenticated exchange lacks redacted cookie');
      break;
    case 'auth-session-anonymous-01':
    case 'auth-logout-01':
    case 'auth-expired-01':
      check(status === 401 && body?.status === 401 && body?.meta?.is_authenticated === false,
        'anonymous/logout/revoked session must be unauthenticated');
      if (f.case_id !== 'auth-session-anonymous-01') check(cookie, 'logout/revoked exchange lacks prior redacted cookie');
      break;
    case 'auth-roles-01':
      check(status === 200 && body?.is_superuser === true && object(body.roles) && object(body.permissions)
        && Object.values(body.roles).every(isPermissionList)
        && Object.values(body.permissions).every(isPermissionList)
        && ['add','change','view'].every(p => body.roles.part?.includes(p) && body.permissions.part?.includes(p)),
        'roles capture must contain superuser Part permissions map');
      break;
    case 'part-form-options-01':
    case 'part-form-edit-options-01': {
      const metadata = action(f.case_id === 'part-form-options-01' ? 'POST' : 'PUT');
      check(status === 200 && body?.model === 'part' && object(metadata)
        && metadata.name?.type === 'string' && metadata.name.required === true
        && metadata.name.read_only === false && metadata.category?.type === 'related field',
        'Part OPTIONS capture must contain writable Part form metadata');
      break;
    }
    case 'part-form-permission-01':
      check((status === 403 && nonempty(body?.detail))
        || (status === 200 && object(body?.actions) && !has(body.actions,'POST')),
        'restricted Part OPTIONS must demonstrate denied POST permission, not failed authentication');
      check(cookie, 'restricted OPTIONS lacks redacted cookie');
      break;
    case 'part-form-dependent-01':
      check(status === 200 && action('POST')?.driver_options?.type === 'dependent field',
        'dependent OPTIONS must contain dependent field metadata');
      break;
  }
}

function validateCommittedEvidence(f) {
  if (f.case_id !== 'part-form-dependent-01') return;
  const before = f.comparison;
  check(object(before) && object(before.request) && object(before.expected), 'missing paired dependent comparison');
  check(nonempty(before.captured_at) && Number.isFinite(Date.parse(before.captured_at))
    && Date.parse(before.captured_at) <= Date.parse(f.captured_at), 'invalid paired capture time');
  check(before.request.method === 'OPTIONS' && before.request.url === f.request.url,
    'paired dependent request route/method mismatch');
  headers(before.request.headers);
  headers(before.expected.headers);
  const a = before.request.body, b = f.request.body;
  check(object(a) && object(b) && nonempty(a.machine) && nonempty(b.machine) && a.machine !== b.machine,
    'paired dependent parent did not change');
  check(nonempty(a.plugin) && Number.isInteger(a.template) && a.template > 0
    && Array.isArray(a.items) && a.items.length > 0 && a.items.every(id => Number.isInteger(id) && id > 0)
    && a.plugin === b.plugin && a.template === b.template
    && JSON.stringify(a.items) === JSON.stringify(b.items)
    && Object.keys(a).length === Object.keys(b).length
    && Object.entries(a).every(([k,val]) => k === 'machine' || JSON.stringify(val) === JSON.stringify(b[k])),
    'paired dependent request context changed');
  check(before.expected.status === 200 && f.expected.status === 200, 'paired dependent response not successful');
  const first = before.expected.body?.actions?.POST?.driver_options;
  const second = f.expected.body?.actions?.POST?.driver_options;
  check(first?.type === 'dependent field' && second?.type === 'dependent field'
    && Array.isArray(first.depends_on) && Array.isArray(second.depends_on)
    && first.depends_on.includes('machine') && second.depends_on.includes('machine'),
    'paired response lacks dependent field metadata');
  const oldDefault = first.child?.children?.label?.default;
  const newDefault = second.child?.children?.label?.default;
  check(nonempty(oldDefault) && nonempty(newDefault) && oldDefault !== newDefault,
    'paired dependent child metadata did not change');
}
export function verify(root = ROOT, {allowPending = false} = {}) {
  const seen = new Set();
  function walk(dir) {
    for (const entry of readdirSync(dir, {withFileTypes: true})) {
      const file = join(dir, entry.name);
      if (entry.isSymbolicLink()) fail('symlinks are not permitted in fixtures');
      if (entry.isDirectory()) { walk(file); continue; }
      if (!entry.isFile()) fail('unexpected fixture entry');
      if (entry.name === 'README.md') continue;
      check(entry.name.endsWith('.json'), 'unexpected file in fixtures');
      let f;
      try { f = JSON.parse(readFileSync(file, 'utf8')); } catch { fail('invalid fixture JSON: ' + basename(file)); }
      try {
        const id = validateFixture(f, file, root);
        validateCommittedEvidence(f);
        check(!seen.has(id), 'duplicate case_id');
        seen.add(id);
      } catch (error) { fail(basename(file) + ': ' + error.message); }
    }
  }
  walk(root);
  const missing = Object.keys(CASES).filter(id => !seen.has(id));
  if (missing.length && !allowPending) fail('missing required cases: ' + missing.join(', '));
  return {captured: seen.size, missing};
}
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const args = process.argv.slice(2);
    let root = ROOT, allowPending = false;
    while (args.length) {
      const flag = args.shift();
      if (flag === '--root' && args.length) root = resolve(args.shift());
      else if (flag === '--allow-pending') allowPending = true;
      else fail('usage: node scripts/verify-contract-fixtures.mjs [--root DIR] [--allow-pending]');
    }
    const result = verify(root, {allowPending});
    console.log('Validated ' + result.captured + ' captured case(s); pending ' + result.missing.length);
    if (result.missing.length) console.log('PENDING (not capture-complete): ' + result.missing.join(', '));
  } catch (error) {
    console.error('FAIL: ' + error.message);
    process.exitCode = 1;
  }
}
