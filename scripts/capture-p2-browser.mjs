// Real pinned React + real isolated Django: read paths and form discovery only.
// No request interception/mocking, no HAR, screenshots, storageState or raw logs.
import { createRequire } from 'node:module';
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { resolve, join } from 'node:path';

const root = process.env.GITHUB_WORKSPACE;
const pin = '0a803ef22a736a479439a73d4776ed26abb59924';
const base = 'http://127.0.0.1:8000';
const frontend = resolve(root, '.upstream/inventree/src/frontend');
const require = createRequire(join(frontend,'package.json'));
const { chromium } = require('playwright');
const ids = JSON.parse(readFileSync(join(process.env.RUNNER_TEMP,'p2-ids.json'),'utf8'));
const output = resolve(root,'.upstream/p2-browser-candidates');
mkdirSync(output,{recursive:false,mode:0o700});
const source = readFileSync(join(frontend,'lib/enums/ApiEndpoints.tsx'),'utf8');
const patterns = [];
for (const match of source.matchAll(/\b[A-Za-z_]\w*\s*=\s*'([^']*)'/g)) {
  const route=match[1];
  if (!/^(?:[a-zA-Z0-9_/-]|:id)*$/.test(route) || route.startsWith('/')) continue;
  const regex = route.replaceAll(':id','[1-9][0-9]*');
  patterns.push(new RegExp('^/api/'+regex+(route.endsWith('/')?'(?:[1-9][0-9]*/)?':'')+'$'));
}
patterns.push(/^\/api\/$/, /^\/api\/system-internal\/observability\/end$/, /^\/auth\/$/);
const safeQuery=new Set(['limit','offset','ordering','search','parent','cascade','depth','max_level','path_detail','structural','active','category','part','model_type','model_id','template','enabled','is_supplier','is_manufacturer','is_customer','is_internal','manufacturer','supplier','manufacturer_part','part_detail','manufacturer_detail','supplier_detail','template_detail','updated_by_detail','roles','read','context','fetch_parent','primary','exclude_tree','parameter_detail','category_detail','is_template','purchaseable','assembly','component','stock_item','format','plugin','feature_type','exclude','output','tag_name','starred','in_stock','has_thumbnail','is_link','is_file']);
const allowedMethods=new Set(['GET','HEAD','OPTIONS','POST','PATCH','PUT','DELETE']);
const hashes={};
let stage='login';
const events=[];
function record(res) {
  const u=new URL(res.url());
  if(u.origin!==base || (!u.pathname.startsWith('/api/') && u.pathname!='/auth/'))return;
  const method=res.request().method();
  const route=patterns.some(p=>p.test(u.pathname))?u.pathname:'[UNMAPPED]';
  const keys=[...new Set(u.searchParams.keys())].sort();
  if(!allowedMethods.has(method))return;
  events.push({stage,method,route,query_keys:keys.filter(k=>safeQuery.has(k)),
               unmapped_query_key_count:keys.filter(k=>!safeQuery.has(k)).length,status:res.status()});
}
function assert(ok,code){if(!ok)throw new Error(code);}
function publish(id, observation) {
  const item={id,upstream_sha:pin,head_sha:process.env.GITHUB_SHA,
              source:'github-actions-'+process.env.GITHUB_RUN_ID,review_status:'Pending review',...observation};
  const data=JSON.stringify(item,null,2)+'\n';
  assert(!data.includes(process.env.P0_CAPTURE_PASSWORD),'credential-detected');
  const file=join(output,id+'.json');
  writeFileSync(file,data,{flag:'wx',mode:0o600});
  hashes[id]=createHash('sha256').update(data).digest('hex');
  console.log(id+': recorded');
}
const browser=await chromium.launch({headless:true});
try {
  const context=await browser.newContext({locale:'en-US'});
  const page=await context.newPage();
  page.setDefaultTimeout(25000);
  page.on('response',record);
  await page.goto(base+'/web/login',{waitUntil:'domcontentloaded'});
  await page.getByRole('textbox',{name:'login-username'}).fill('p2-admin');
  await page.getByRole('textbox',{name:'login-password'}).fill(process.env.P0_CAPTURE_PASSWORD);
  const loginResponse=page.waitForResponse(res=>new URL(res.url()).pathname==='/api/auth/v1/auth/login' && res.request().method()==='POST');
  await page.getByRole('button',{name:'Log in'}).click();
  assert((await loginResponse).status()===200,'login-status');
  await page.getByRole('button',{name:'navigation-menu'}).waitFor();
  publish('p2b-login',{actual_form_login:true,events:events.filter(x=>x.stage==='login')});
  const stages=[
    ['category-list','/web/part/category/'+ids.category+'/subcategories','/api/part/category/','P2 child'],
    ['category-parts','/web/part/category/'+ids.category+'/parts','/api/part/','P2 part'],
    ['category-templates','/web/part/category/'+ids.category+'/category_parameters','/api/part/category/parameters/','P2 template'],
    ['part-details','/web/part/'+ids.part+'/details','/api/part/'+ids.part+'/','P2 part'],
    ['part-parameters','/web/part/'+ids.part+'/parameters','/api/parameter/','P2 value'],
    ['part-attachments','/web/part/'+ids.part+'/attachments','/api/attachment/','p2.txt'],
    ['company-details','/web/company/'+ids.company+'/details','/api/company/'+ids.company+'/','P2 company'],
    ['company-supplied','/web/company/'+ids.company+'/supplied-parts','/api/company/part/','P2 SKU'],
    ['company-manufactured','/web/company/'+ids.company+'/manufactured-parts','/api/company/part/manufacturer/','P2 MPN'],
    ['manufacturer-details','/web/purchasing/manufacturer-part/'+ids.manufacturer+'/details','/api/company/part/manufacturer/'+ids.manufacturer+'/','P2 MPN'],
    ['supplier-details','/web/purchasing/supplier-part/'+ids.supplier+'/details','/api/company/part/'+ids.supplier+'/','P2 SKU']
  ];
  for(const [name,route,api,text] of stages){
    stage=name;
    console.log('p2b-'+stage+': begin');
    const seen=page.waitForResponse(res=>new URL(res.url()).pathname===api && res.request().method()==='GET' && res.status()===200);
    await page.goto(base+route,{waitUntil:'domcontentloaded'});
    await seen;
    await page.getByText(text,{exact:false}).first().waitFor({state:'visible'});
    // Collect a short fixed observation window for lazy requests. No claims
    // of complete network inventory beyond the selected stages/window.
    await page.waitForTimeout(750);
    publish('p2b-'+name,{route,required_api:api,rendered_seed_text:true,events:events.filter(x=>x.stage===name)});
  }
  stage='category-create-form';
  const route='/web/part/category/'+ids.category+'/subcategories';
  const ready=page.waitForResponse(res=>new URL(res.url()).pathname==='/api/part/category/' && res.request().method()==='GET' && res.status()===200);
  await page.goto(base+route,{waitUntil:'domcontentloaded'});
  await ready;
  const options=page.waitForResponse(res=>new URL(res.url()).pathname==='/api/part/category/' && res.request().method()==='OPTIONS' && res.status()===200);
  await page.getByRole('button',{name:'action-button-add-part-category'}).click();
  await options;
  await page.getByRole('textbox',{name:'text-field-name'}).waitFor();
  await page.getByRole('button',{name:'Cancel'}).click();
  publish('p2b-category-create-form',{route,opened_real_form:true,cancelled_without_submit:true,events:events.filter(x=>x.stage===stage)});
  assert(Object.keys(hashes).length===13,'browser-completeness');
  writeFileSync(join(output,'digest.json'),JSON.stringify({upstream_sha:pin,head_sha:process.env.GITHUB_SHA,count:Object.keys(hashes).length,sha256:hashes},null,2)+'\n',{flag:'wx',mode:0o600});
  console.log('13 browser discovery stages completed.');
} catch(error) {
  // Playwright errors can include URLs, DOM or field values; never print.
  console.error('P2 browser discovery failed at stage '+stage);
  process.exitCode=1;
} finally {
  await browser.close();
}
