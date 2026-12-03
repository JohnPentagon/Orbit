// Transfer UI contract fixture. No file reaches a real Autodesk or RedEye service.
import {chromium} from 'playwright-core';
import assert from 'node:assert/strict';
const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH||'/usr/bin/chromium',headless:true,args:['--no-sandbox']});
const page=await browser.newPage({viewport:{width:1440,height:1100}}),errors=[];page.on('pageerror',e=>errors.push(e.message));
const base=process.env.ORBIT_TEST_URL||'http://127.0.0.1:8014';
let enabled=true,viewer=false,runs=[],copies=0,failUpload=false,rechecks=0;
const connections=[{id:'aps',name:'Autodesk drawings',provider:'forma'},{id:'re',name:'RedEye handover',provider:'redeye'}];
await page.route('**/api/**',async route=>{const req=route.request(),p=new URL(req.url()).pathname,body=req.postData()?req.postDataJSON():{},method=req.method();let data;
 if(method!=='GET')assert.equal(req.headers()['x-orbit-csrf'],'transfer-csrf');
 if(p==='/api/health')data={mode:'hosted-workspace',version:'0.21.0'};
 else if(p==='/api/session')data={authenticated:true,csrf_token:'transfer-csrf'};
 else if(p==='/api/workspace')data={identity:{user_id:'fixture',tenant_id:'fixture',role:viewer?'viewer':'owner'},tenant:{name:'Transfer UAT'},permissions:viewer?['view']:['view','connection','run','draft'],projects:[{id:'test',name:'Harbour Exchange'},{id:'empty',name:'Empty project'}]};
 else if(p.endsWith('/earlier'))data=runs.find(r=>r.id==='prior');
 else if(p.endsWith('/resolve-rejection')){assert.equal(body.confirmed_absent,true);data=runs.find(r=>r.id==='prior');data.items[0].status='rejected_resolved';data.items[0].can_resolve_rejection=false;}
 else if(p.endsWith('/transfers'))data={enabled,connections,mappings:[{id:'map',name:'Handover properties',source_id:'aps',target_id:'re'}],runs:p.includes('/empty/')?[]:runs};
 else if(p.endsWith('/sources/aps'))data={id:'sample',coverage:'Two fixture files from the selected recursive folder',files:[{id:'f1',name:'Plan.pdf',path:'Civil/Plan.pdf'},{id:'f2',name:'Spec.pdf',path:'Specs/Spec.pdf'}]};
 else if(p.endsWith('/targets/re'))data={keys:[{id:1,name:'Discipline'},{id:2,name:'Source path'}],groups:[{id:7,name:'Civil handover'},{id:8,name:'Specifications'}]};
 else if(p.endsWith('/preview')){
  assert.equal(copies,0);assert.ok(body.rules_confirmed);assert.deepEqual(body.file_ids,['f1']);assert.equal(body.mapping_id,'map');assert.equal(body.structure,'group_map');assert.equal(body.group_map.Civil,7);assert.equal(body.quality_mode,'skip');
  data={id:'run-'+runs.length,source_name:'Autodesk drawings',target_name:'RedEye handover',created:new Date().toISOString(),expires:Math.floor(Date.now()/1000)+1800,quality_mode:body.quality_mode,structure:body.structure,items:[{id:'item',name:'Plan.pdf',path:'Civil/Plan.pdf',status:'ready',issues:[],message:'',preview_digest:'preview-digest',groups:[7],group_labels:['Civil handover'],payload:{type:'document',metadata:[{name:'Discipline',value:['Civil']}]}}]};runs.unshift(data);
 }
 else if(p.endsWith('/execute')){assert.equal(body.confirmed,true);assert.equal(body.preview_digest,'preview-digest');copies++;data=runs[0].items[0];data.status=failUpload?'uncertain':'completed';data.message=failUpload?'Upload response lost; recheck before copying again.':'File hash and metadata verified';}
 else if(p.endsWith('/recheck')){rechecks++;assert.equal(body.artefact_id,777);data=runs[0].items[0];data.status='completed';data.artefact_id=777;data.message='Destination file verified without another upload';}
 else throw new Error('Unexpected transfer fixture request '+method+' '+p);
 await route.fulfill({json:data});});
runs=[{id:'blocked',source_name:'Autodesk drawings',target_name:'RedEye handover',created:new Date().toISOString(),expires:Math.floor(Date.now()/1000)+1800,quality_mode:'skip',structure:'flat',items:[{id:'item-new',name:'Plan.pdf',path:'Plan.pdf',status:'blocked_previous',issues:[],message:'An earlier upload of these bytes is unresolved.',prior_transfer:'prior',preview_digest:'digest',groups:[],payload:{type:'document',metadata:[]}}]},{id:'prior',source_name:'Autodesk drawings',target_name:'RedEye handover',created:new Date().toISOString(),expires:Math.floor(Date.now()/1000)+1800,quality_mode:'skip',structure:'flat',items:[{id:'item-old',name:'Plan.pdf',path:'Plan.pdf',status:'uncertain',phase:'RedEye upload',vendor_http_status:400,can_resolve_rejection:true,issues:[],message:'RedEye returned HTTP 400. Vendor validation: Missing DRAWING_NUM.',preview_digest:'digest',groups:[],payload:{type:'document',metadata:[]}}]}];
try{
 await page.goto(base+'/#transfers');await page.getByRole('heading',{name:'File transfers',exact:true}).waitFor();await page.getByRole('button',{name:'Open earlier blocking attempt',exact:true}).click();await page.getByText('Earlier blocking attempt opened. Inspect its recorded outcome before any retry.',{exact:true}).waitFor();
 const resolve=page.locator('#transfer-preview').getByRole('button',{name:'Confirm rejection checked — prepare fresh retry',exact:true});assert.equal(await resolve.isDisabled(),true);await page.getByLabel('Confirm no destination artefact for Plan.pdf').check();await resolve.click();await page.getByText('Rejection reviewed and reservation released.',{exact:false}).waitFor();assert.equal(copies,0);assert.equal(runs.find(r=>r.id==='prior').items[0].status,'rejected_resolved');assert.equal(await resolve.count(),0);assert.deepEqual(errors,[]);
 console.log('HTTP 400 recovery UI passed: earlier blocking attempt navigation, explicit absence confirmation, local resolution without upload, and reviewed-history result. Simulated services.');
}finally{await browser.close();}
