import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, mkdirSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { CASES, BASELINE, REDACTED } from '../../scripts/verify-contract-fixtures.mjs';

const cli = fileURLToPath(new URL('../../scripts/verify-contract-fixtures.mjs', import.meta.url));
function fixture(id = 'auth-bootstrap-01') {
  const [, method, route] = CASES[id];
  const f = {case_id:id, upstream:{...BASELINE}, source:'synthetic-unit-test-only',
    captured_at:'2026-12-14T00:00:00Z', role:'synthetic', preconditions:'test only',
    request:{method,url:route || '/api/test-only/',headers:{},body:null},
    expected:{status:200,headers:{},body:id === 'auth-roles-01' ? {permissions:{accesstoken:['view'],idtoken:['add'],refreshtoken:[]}} : {}}, domain_assertions:[],
    review:{status:'Captured',reviewer:'synthetic-test',notes:'test only'}};
  if (id === 'auth-login-01') f.expected.body = {meta:{is_authenticated:true}};
  if (id === 'part-form-dependent-01') {
    const body = machine => ({plugin:'synthetic',template:1,items:[1],machine});
    const metadata = value => ({actions:{POST:{driver_options:{type:'dependent field',depends_on:['machine'],child:{children:{label:{default:value}}}}}}});
    f.request.body=body('machine-b');
    f.expected.body=metadata('24');
    f.comparison={captured_at:f.captured_at,request:{...f.request,body:body('machine-a')},expected:{...f.expected,body:metadata('12')}};
  }
  return f;
}
function run(t, change, strict = false, all = false) {
  const root = mkdtempSync(join(tmpdir(), 'contract-test-'));
  t.after(() => rmSync(root,{recursive:true,force:true}));
  const cases = all ? Object.keys(CASES) : ['auth-bootstrap-01'];
  for (const id of cases) {
    const f = fixture(id);
    if (id === 'auth-bootstrap-01') change(f);
    const dir = join(root, CASES[id][0]);
    mkdirSync(dir,{recursive:true});
    writeFileSync(join(dir,id+'.json'), JSON.stringify(f));
  }
  const result = spawnSync(process.execPath,[cli,'--root',root,...(strict?[]:['--allow-pending'])],{encoding:'utf8'});
  assert.ifError(result.error);
  return result;
}
test('valid fixture and explicit pending mode',t => {
  const r=run(t,f=>{f.request.headers.Authorization=REDACTED;});
  assert.equal(r.status,0); assert.match(r.stdout,/pending 10/);
});
test('strict mode rejects missing coverage',t=>{
  const r=run(t,()=>{},true); assert.equal(r.status,1); assert.match(r.stderr,/missing required cases/);
});
test('strict mode passes complete synthetic suite',t=>assert.equal(run(t,()=>{},true,true).status,0));
for (const [name,change,pattern] of [
  ['wrong SHA', f=>{f.upstream.sha='0'.repeat(40)}, /baseline mismatch/],
  ['wrong tag', f=>{f.upstream.tag='latest'}, /baseline mismatch/],
  ['missing field', f=>{delete f.expected.body}, /missing expected body/],
  ['nested token string', f=>{f.expected.body={log:['Authorization: Token fake-test-secret']}}, /credential/],
  ['authorization header', f=>{f.request.headers.Authorization='Token fake-test-secret'}, /credential/],
  ['cookie header', f=>{f.expected.headers['Set-Cookie']='sessionid=fake-test-secret'}, /credential/],
  ['password', f=>{f.request.body={password:'fake-test-secret'}}, /credential/],
  ['encoded query token', f=>{f.request.url='/api/?access%5Ftoken=fake-test-secret'}, /credential/],
  ['external URL', f=>{f.request.url='https://example.test/api/'}, /relative API URL/],
  ['missing review', f=>{f.review.status='Pending review'}, /capture review/],
  ['placeholder', f=>{f.source='<environment>'}, /placeholder/],
  ['wrong audited path', f=>{f.request.url='/api/part/'}, /audited route/]
]) {
  test(name,t=>{const r=run(t,change); assert.equal(r.status,1); assert.match(r.stderr,pattern); assert.doesNotMatch(r.stderr,/fake-test-secret/);});
}

test('credential-shaped permission model names are allowed only as permission arrays', t => {
  assert.equal(run(t,()=>{},true,true).status,0);
  const root=mkdtempSync(join(tmpdir(),'role-contract-test-'));
  t.after(()=>rmSync(root,{recursive:true,force:true}));
  const dir=join(root,'boot-auth');
  mkdirSync(dir,{recursive:true});
  const f=fixture('auth-roles-01');
  const p=join(dir,'auth-roles-01.json');
  for (const invalid of [REDACTED,'fake-test-secret',['view','fake-test-secret']]) {
    f.expected.body.permissions.accesstoken=invalid;
    writeFileSync(p,JSON.stringify(f));
    const result=spawnSync(process.execPath,[cli,'--root',root,'--allow-pending'],{encoding:'utf8'});
    assert.equal(result.status,1);
    assert.match(result.stderr,/permission map/);
    assert.doesNotMatch(result.stderr,/fake-test-secret/);
  }
});

test('paired dependent evidence is required and must actually change child metadata', t => {
  const root=mkdtempSync(join(tmpdir(),'dependent-contract-test-'));
  t.after(()=>rmSync(root,{recursive:true,force:true}));
  const dir=join(root,'part-form');
  mkdirSync(dir,{recursive:true});
  const p=join(dir,'part-form-dependent-01.json');
  const changes=[
    [f=>delete f.comparison,/missing paired dependent/],
    [f=>{f.comparison.request.body.machine=f.request.body.machine},/parent did not change/],
    [f=>{f.comparison.expected.body=f.expected.body},/child metadata did not change/],
    [f=>{f.comparison.request.headers.Authorization='Token fake-test-secret'},/credential/]
  ];
  for (const [change, pattern] of changes) {
    const f=fixture('part-form-dependent-01'); change(f);
    writeFileSync(p,JSON.stringify(f));
    const result=spawnSync(process.execPath,[cli,'--root',root,'--allow-pending'],{encoding:'utf8'});
    assert.equal(result.status,1);
    assert.match(result.stderr,pattern);
    assert.doesNotMatch(result.stderr,/fake-test-secret/);
  }
});
test('login fixture must represent successful authentication', t => {
  const root=mkdtempSync(join(tmpdir(),'login-contract-test-'));
  t.after(()=>rmSync(root,{recursive:true,force:true}));
  const dir=join(root,'boot-auth');
  mkdirSync(dir,{recursive:true});
  const f=fixture('auth-login-01');
  f.expected.status=500; f.expected.body={};
  writeFileSync(join(dir,'auth-login-01.json'),JSON.stringify(f));
  const result=spawnSync(process.execPath,[cli,'--root',root,'--allow-pending'],{encoding:'utf8'});
  assert.equal(result.status,1);
  assert.match(result.stderr,/login capture must show successful/);
});
