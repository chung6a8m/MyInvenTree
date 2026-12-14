// Convert one selected, real loopback HAR exchange to a review candidate.
// Raw HAR must stay outside Git. Never print request/response values.
import { readFileSync, writeFileSync, mkdirSync, realpathSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { execFileSync } from 'node:child_process';
import { BASELINE, CASES, ROOT, REDACTED, sensitive, isPermissionList, validateFixture } from './verify-contract-fixtures.mjs';

const repo = fileURLToPath(new URL('../', import.meta.url));
const allowed = new Set(['accept','accept-language','content-type','allow','www-authenticate','vary','cache-control','location','authorization','cookie','set-cookie','x-csrftoken','x-session-token']);
function scrub(value, path = [], roleMap = false) {
  if (Array.isArray(value)) return value.map((v,i)=>scrub(v,[...path,String(i)],roleMap));
  if (value && typeof value === 'object') return Object.fromEntries(Object.entries(value).map(([k,v])=>{
    if (roleMap && path.join('/') === 'permissions') {
      if (!isPermissionList(v)) throw Error('invalid permission list');
      return [k,v];
    }
    return [k,sensitive(k)?REDACTED:scrub(v,[...path,k],roleMap)];
  }));
  return value;
}
function headers(items) {
  if (!Array.isArray(items)) throw Error('missing HAR headers');
  const out = Object.create(null);
  for (const {name,value} of items) {
    const key = name.toLowerCase();
    if (!allowed.has(key)) continue;
    if (sensitive(key)) out[key]=REDACTED;
    else if (Object.hasOwn(out,key)) out[key]+=', '+value;
    else out[key]=value;
  }
  return out;
}
function jsonBody(text, encoding, roleMap = false) {
  if (typeof text !== 'string') throw Error('HAR body missing; export with content');
  if (encoding && encoding !== 'base64') throw Error('unsupported HAR body encoding');
  if (encoding === 'base64') text=Buffer.from(text,'base64').toString('utf8');
  if (text === '') return null;
  try { return scrub(JSON.parse(text), [], roleMap); } catch { throw Error('only JSON or empty bodies are supported'); }
}
try {
  const [har,index,id,role,preconditions,source,...extra]=process.argv.slice(2);
  if (!har || !/^\d+$/.test(index || '') || !Object.hasOwn(CASES,id || '') || !role || !preconditions || !source || extra.length)
    throw Error('usage: node scripts/import-contract-har.mjs HAR ENTRY_INDEX CASE_ID ROLE PRECONDITIONS SOURCE_ID');
  const ignored=realpathSync(join(repo,'.upstream'));
  const raw=realpathSync(har);
  if (!raw.startsWith(ignored+'/')) throw Error('store HAR under ignored .upstream/ first');
  execFileSync('bash',[join(repo,'scripts/verify-upstream.sh')],{cwd:repo,stdio:'pipe'});
  const checkout=resolve(repo,process.env.UPSTREAM_DIR || '.upstream/inventree');
  if (execFileSync('git',['-C',checkout,'status','--porcelain'],{encoding:'utf8'}).trim()) throw Error('upstream checkout must be clean');
  let entry;
  try { entry=JSON.parse(readFileSync(raw,'utf8')).log.entries[Number(index)]; } catch { throw Error('invalid HAR'); }
  if (!entry) throw Error('HAR entry not found');
  const u=new URL(entry.request.url);
  if (!['http:','https:'].includes(u.protocol) || !['localhost','127.0.0.1','[::1]'].includes(u.hostname) || u.username || u.password || u.hash) throw Error('capture only isolated loopback API');
  for (const key of [...u.searchParams.keys()]) if (sensitive(key)) u.searchParams.set(key,REDACTED);
  const requestBody=entry.request.postData ? jsonBody(entry.request.postData.text) : null;
  const responseBody=jsonBody(entry.response.content.text,entry.response.content.encoding,id === 'auth-roles-01');
  const f={case_id:id,upstream:{...BASELINE},source,captured_at:entry.startedDateTime,role,preconditions,
    request:{method:entry.request.method,url:u.pathname+u.search,headers:headers(entry.request.headers),body:requestBody},
    expected:{status:entry.response.status,headers:headers(entry.response.headers),body:responseBody},
    domain_assertions:[],review:{status:'Pending review',reviewer:'',notes:''}};
  // Validate all structure/security before writing a candidate; review must be performed separately.
  validateFixture({...f,review:{status:'Captured',reviewer:'preflight-only',notes:'preflight-only'}},join(ROOT,CASES[id][0],id+'.json'));
  const folder=join(ignored,'contract-candidates',CASES[id][0]);
  mkdirSync(folder,{recursive:true,mode:0o700});
  const output=join(folder,id+'.json');
  writeFileSync(output,JSON.stringify(f,null,2)+'\n',{flag:'wx',mode:0o600});
  console.log('Candidate written under .upstream/contract-candidates; human review required.');
} catch {
  // Do not emit underlying errors that may contain secrets or raw payloads.
  console.error('Import failed. Check arguments, clean pinned checkout, loopback HAR JSON content, case method/path and secret policy. No raw data printed.');
  process.exitCode=1;
}
