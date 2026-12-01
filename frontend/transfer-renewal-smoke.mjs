// Transfer UI contract fixture. No file reaches a real Autodesk or RedEye service.
import {chromium} from 'playwright-core';
import assert from 'node:assert/strict';
const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH||'/usr/bin/chromium',headless:true,args:['--no-sandbox']});
const page=await browser.newPage({viewport:{width:1440,height:1100}}),errors=[];page.on('pageerror',e=>errors.push(e.message));
const base=process.env.ORBIT_TEST_URL||'http://127.0.0.1:8014';
let enabled=true,viewer=false,runs=[],copies=0,failUpload=false,rechecks=0;let previews=0;
const connections=[{id:'aps',name:'Autodesk drawings',provider:'forma'},{id:'re',name:'RedEye handover',provider:'redeye'}];
await page.route('**/api/**',async route=>{const req=route.request(),p=new URL(req.url()).pathname,body=req.postData()?req.postDataJSON():{},method=req.method();let data;
 if(method!=='GET')assert.equal(req.headers()['x-orbit-csrf'],'transfer-csrf');
 if(p==='/api/health')data={mode:'hosted-workspace',version:'0.21.0'};
 else if(p==='/api/session')data={authenticated:true,csrf_token:'transfer-csrf'};
 else if(p==='/api/workspace')data={identity:{user_id:'fixture',tenant_id:'fixture',role:viewer?'viewer':'owner'},tenant:{name:'Transfer UAT'},permissions:viewer?['view']:['view','connection','run','draft'],projects:[{id:'test',name:'Harbour Exchange'},{id:'empty',name:'Empty project'}]};
 else if(p.endsWith('/transfers'))data={enabled,connections,mappings:[{id:'map',name:'Handover properties',source_id:'aps',target_id:'re'}],runs:p.includes('/empty/')?[]:runs};
 else if(p.endsWith('/sources/aps'))data={id:'sample',coverage:'Two fixture files from the selected recursive folder',files:[{id:'f1',name:'Plan.pdf',path:'Civil/Plan.pdf'},{id:'f2',name:'Spec.pdf',path:'Specs/Spec.pdf'}]};
 else if(p.endsWith('/targets/re'))data={keys:[{id:1,name:'Discipline'},{id:2,name:'Source path'}],groups:[{id:7,name:'Civil handover'},{id:8,name:'Specifications'}]};
 else if(p.endsWith('/preview')){
  assert.equal(copies,0);assert.ok(body.rules_confirmed);assert.deepEqual(body.file_ids,['f1']);assert.equal(body.mapping_id,'map');assert.equal(body.structure,'group_map');assert.equal(body.group_map.Civil,7);assert.equal(body.quality_mode,'skip');assert.equal(body.workflow,'Issued Information');assert.equal(body.route_group,true);previews++;
  data={source_id:'aps',target_id:'re',mapping_id:'map',workflow:body.workflow,route_group:body.route_group,id:'run-'+runs.length,source_name:'Autodesk drawings',target_name:'RedEye handover',created:new Date().toISOString(),expires:Math.floor(Date.now()/1000)+(previews===1?-60:1800),quality_mode:body.quality_mode,structure:body.structure,items:[{id:'item',source_item:'f1',name:'Plan.pdf',path:'Civil/Plan.pdf',status:'ready',issues:[],message:'',preview_digest:'preview-digest',groups:[7],group_labels:['Civil handover'],payload:{type:'document',metadata:[{name:'Discipline',value:['Civil']}]}}]};runs.unshift(data);
 }
 else if(p.endsWith('/execute')){assert.equal(body.confirmed,true);assert.equal(body.preview_digest,'preview-digest');copies++;data=runs[0].items[0];data.status=failUpload?'uncertain':'completed';data.message=failUpload?'Upload response lost; recheck before copying again.':'File hash and metadata verified';}
 else if(p.endsWith('/recheck')){rechecks++;assert.equal(body.artefact_id,777);data=runs[0].items[0];data.status='completed';data.artefact_id=777;data.message='Destination file verified without another upload';}
 else throw new Error('Unexpected transfer fixture request '+method+' '+p);
 await route.fulfill({json:data});});
try{
 await page.goto(base+'/#transfers');await page.getByRole('heading',{name:'File transfers',exact:true}).waitFor();
 await page.getByLabel('Transfer source',{exact:true}).selectOption('aps');await page.getByRole('button',{name:'Load source files',exact:true}).click();await page.getByRole('checkbox',{name:'Copy Civil/Plan.pdf',exact:true}).check();
 await page.getByLabel('Transfer destination',{exact:true}).selectOption('re');await page.getByRole('button',{name:'Load destination options',exact:true}).click();await page.getByLabel('Transfer mapping profile').selectOption('map');await page.getByLabel('Transfer validation').selectOption('skip');await page.getByLabel('Transfer folder handling').selectOption('group_map');await page.getByLabel('Destination group for Civil',{exact:true}).selectOption('7');await page.getByLabel('Transfer workflow').fill('Issued Information');await page.getByLabel('Confirm destination upload rules').check();await page.getByRole('button',{name:'Prepare transfer preview',exact:true}).click();
 await page.getByRole('alert').filter({hasText:'This preview has expired'}).waitFor();const copy=page.getByRole('button',{name:'Confirm and copy ready files',exact:true});assert.equal(await copy.isDisabled(),true);assert.equal(copies,0);
 await page.getByRole('button',{name:'Reload files for fresh preview',exact:true}).click();await page.getByText('Source files and destination options reloaded.',{exact:false}).waitFor();assert.equal(await page.getByRole('checkbox',{name:'Copy Civil/Plan.pdf',exact:true}).isChecked(),true);assert.equal(await page.getByLabel('Transfer workflow').inputValue(),'Issued Information');assert.equal(await page.getByLabel('Confirm destination upload rules').isChecked(),false);assert.equal(copies,0);
 await page.getByLabel('Confirm destination upload rules').check();await page.getByRole('button',{name:'Prepare transfer preview',exact:true}).click();await page.getByRole('heading',{name:'3. Review and confirm',exact:true}).waitFor();assert.equal(previews,2);assert.equal(await page.getByRole('alert').count(),0);await page.getByLabel('Confirm reviewed file copies').check();await copy.click();await page.getByText('Batch finished. Review each file result below.',{exact:true}).waitFor();assert.equal(copies,1);
 await page.setViewportSize({width:390,height:844});assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);assert.deepEqual(errors,[]);console.log('Preview renewal and routing passed: expiry blocks copying, read-only reload restores selected files/workflow/group, routing reconfirmation, new preview and single explicit copy, mobile layout. Simulated responses.');
}finally{await browser.close();}
