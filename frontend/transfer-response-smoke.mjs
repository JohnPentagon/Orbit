// Transfer UI contract fixture. No file reaches a real Autodesk or RedEye service.
import {chromium} from 'playwright-core';
import assert from 'node:assert/strict';
const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH||'/usr/bin/chromium',headless:true,args:['--no-sandbox']});
const page=await browser.newPage({viewport:{width:1440,height:1100}}),errors=[];page.on('pageerror',e=>errors.push(e.message));
const base=process.env.ORBIT_TEST_URL||'http://127.0.0.1:8014';
let enabled=true,viewer=false,runs=[],copies=0,failUpload=false,rechecks=0;let responseMode='empty500',historyFails=false;
const connections=[{id:'aps',name:'Autodesk drawings',provider:'forma'},{id:'re',name:'RedEye handover',provider:'redeye'}];
await page.route('**/api/**',async route=>{const req=route.request(),p=new URL(req.url()).pathname,body=req.postData()?req.postDataJSON():{},method=req.method();let data;
 if(method!=='GET')assert.equal(req.headers()['x-orbit-csrf'],'transfer-csrf');
 if(p==='/api/health')data={mode:'hosted-workspace',version:'0.21.0'};
 else if(p==='/api/session')data={authenticated:true,csrf_token:'transfer-csrf'};
 else if(p==='/api/workspace')data={identity:{user_id:'fixture',tenant_id:'fixture',role:viewer?'viewer':'owner'},tenant:{name:'Transfer UAT'},permissions:viewer?['view']:['view','connection','run','draft'],projects:[{id:'test',name:'Harbour Exchange'},{id:'empty',name:'Empty project'}]};
 else if(p.endsWith('/transfers')&&historyFails){await route.fulfill({status:503,body:''});return;}
 else if(p.endsWith('/transfers'))data={enabled,connections,mappings:[{id:'map',name:'Handover properties',source_id:'aps',target_id:'re'}],runs:p.includes('/empty/')?[]:runs};
 else if(p.endsWith('/sources/aps'))data={id:'sample',coverage:'Two fixture files from the selected recursive folder',files:[{id:'f1',name:'Plan.pdf',path:'Civil/Plan.pdf'},{id:'f2',name:'Spec.pdf',path:'Specs/Spec.pdf'}]};
 else if(p.endsWith('/targets/re'))data={keys:[{id:1,name:'Discipline'},{id:2,name:'Source path'}],groups:[{id:7,name:'Civil handover'},{id:8,name:'Specifications'}]};
 else if(p.endsWith('/preview')){
  assert.equal(copies,0);assert.ok(body.rules_confirmed);assert.deepEqual(body.file_ids,['f1']);assert.equal(body.mapping_id,'map');assert.equal(body.structure,'group_map');assert.equal(body.group_map.Civil,7);assert.equal(body.quality_mode,'skip');
  data={id:'run-'+runs.length,source_name:'Autodesk drawings',target_name:'RedEye handover',created:new Date().toISOString(),expires:Math.floor(Date.now()/1000)+1800,quality_mode:body.quality_mode,structure:body.structure,items:[{id:'item',name:'Plan.pdf',path:'Civil/Plan.pdf',status:'ready',issues:[],message:'',preview_digest:'preview-digest',groups:[7],group_labels:['Civil handover'],payload:{type:'document',metadata:[{name:'Discipline',value:['Civil']}]}}]};runs.unshift(data);
 }
 else if(p.endsWith('/execute')){copies++;assert.equal(body.confirmed,true);runs[0].items[0].status='uncertain';runs[0].items[0].message='Recorded interrupted upload';
  if(responseMode==='network'){await route.abort('connectionreset');return;}
  if(responseMode==='html'){await route.fulfill({status:502,contentType:'text/html',body:'<html>Gateway error with private infrastructure details</html>'});return;}
  await route.fulfill({status:responseMode==='empty200'?200:500,body:''});return;}
 else if(p.endsWith('/recheck')){rechecks++;assert.equal(body.artefact_id,777);data=runs[0].items[0];data.status='completed';data.artefact_id=777;data.message='Destination file verified without another upload';}
 else throw new Error('Unexpected transfer fixture request '+method+' '+p);
 await route.fulfill({json:data});});
async function refreshHistory(){await page.getByRole('button',{name:'Refresh history',exact:true}).click();await page.waitForFunction(()=>Array.from(document.querySelectorAll('button')).some(b=>b.textContent?.includes('Refresh history')&&!b.disabled));}
try{
 await page.goto(base+'/#transfers');await page.getByRole('heading',{name:'File transfers',exact:true}).waitFor();
 await page.getByLabel('Transfer source',{exact:true}).selectOption('aps');await page.getByRole('button',{name:'Load source files',exact:true}).click();await page.getByRole('checkbox',{name:'Copy Civil/Plan.pdf',exact:true}).check();
 await page.getByLabel('Transfer destination',{exact:true}).selectOption('re');await page.getByRole('button',{name:'Load destination options',exact:true}).click();await page.getByLabel('Transfer mapping profile').selectOption('map');await page.getByLabel('Transfer validation').selectOption('skip');await page.getByLabel('Transfer folder handling').selectOption('group_map');await page.getByLabel('Destination group for Civil',{exact:true}).selectOption('7');await page.getByLabel('Confirm destination upload rules').check();await page.getByRole('button',{name:'Prepare transfer preview',exact:true}).click();
 const button=page.getByRole('button',{name:'Confirm and copy ready files',exact:true});
 for(const mode of ['empty500','html','empty200','network']){
  responseMode=mode;runs[0].items[0].status='ready';runs[0].active=false;await refreshHistory();await page.getByLabel('Confirm reviewed file copies').check();const before=copies;await button.click();
  await page.getByRole('alert').filter({hasText:'No automatic retry was sent.'}).waitFor();assert.equal(copies,before+1);assert.equal(await button.isDisabled(),true);assert.equal(await page.getByLabel('Confirm reviewed file copies').isChecked(),false);
  const message=await page.getByRole('alert').textContent();assert.doesNotMatch(message,/Unexpected end|Response.*json|private infrastructure/);if(mode!=='network')assert.match(message,/HTTP (500|502|200)/);
  assert.equal(await page.locator('.transfer-history').first().evaluate(e=>e.open),true);await page.locator('.transfer-history').first().getByText('Outcome uncertain — recheck',{exact:true}).first().waitFor();
 }
 // A still-running request must stay visibly blocked even when the persisted file row was ready.
 runs[0].active=true;runs[0].items[0].status='ready';await refreshHistory();await page.getByLabel('Confirm reviewed file copies').check();assert.equal(await button.isDisabled(),true);
 // If history is also unavailable, discard the stale actionable preview rather than permit a repeat.
 runs[0].active=false;await refreshHistory();await page.getByLabel('Confirm reviewed file copies').check();historyFails=true;await button.click();await page.getByRole('alert').filter({hasText:'History could not be refreshed'}).waitFor();assert.equal(await button.count(),0);assert.equal(copies,5);
 assert.deepEqual(errors,[]);console.log('Interrupted transfer responses passed: empty HTTP 500/200, HTML 502, connection loss, safe status reload, visible unresolved status, no automatic upload retry, running request guard and inaccessible-history fallback.');
}finally{await browser.close();}
