// Portal contract fixture. No Meridian or RedEye system is contacted.
import assert from 'node:assert/strict';
import {chromium} from 'playwright-core';

const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH||'/usr/bin/chromium',headless:true,args:['--no-sandbox']});
const page=await browser.newPage({acceptDownloads:true,viewport:{width:1450,height:1000}});
const errors=[];
page.on('pageerror',e=>errors.push(e.message));
const root=process.env.ORBIT_TEST_URL||'http://127.0.0.1:8014';
let copied=0, exported=0, run=null;
const sample={id:'meridian-sample',coverage:'First 25 results in the saved Meridian Explorer view/filter.',files:[{id:'doc1',name:'Test.dwg',path:'Test.dwg',revision:'C'}]};
const connections=[{id:'meridian',name:'Meridian 26',provider:'meridian'},{id:'redeye',name:'RedEye UAT',provider:'redeye'}];
await page.route('**/api/**',async route=>{
 const req=route.request(), path=new URL(req.url()).pathname, body=req.postDataJSON()||{};
 let response={};
 if(req.method()!=='GET')assert.equal(req.headers()['x-orbit-csrf'],'meridian-fixture');
 if(path==='/api/health')response={mode:'hosted-workspace',version:'fixture'};
 else if(path==='/api/session')response={authenticated:true,csrf_token:'meridian-fixture'};
 else if(path==='/api/workspace')response={identity:{user_id:'owner',tenant_id:'tenant',role:'owner'},tenant:{name:'Meridian test'},permissions:['connection','run','view'],projects:[{id:'fixture',name:'UAT'}]};
 else if(path.endsWith('/transfers'))response={enabled:true,connections,mappings:[],runs:run?[run]:[]};
 else if(path.endsWith('/sources/meridian'))response=sample;
 else if(path.endsWith('/targets/redeye'))response={keys:[],groups:[{id:7,name:'Test group'}]};
 else if(path.endsWith('/transfers/preview')){
  assert.equal(copied,0);
  assert.equal(body.source_id,'meridian');assert.equal(body.structure,'flat');assert.deepEqual(body.file_ids,['doc1']);
  run=response={id:'run',source_name:'Meridian 26',target_name:'RedEye UAT',quality_mode:'validate',structure:'flat',created:new Date().toISOString(),expires:Math.floor(Date.now()/1000)+300,items:[{id:'item',name:'Test.dwg',path:'Test.dwg',source_revision:'C',source_version:'ver-C',status:'ready',groups:[],issues:[],message:'',preview_digest:'digest',payload:{type:'drawing',metadata:[]}}]};
 }else if(path.endsWith('/execute')){
  assert.equal(body.confirmed,true);assert.equal(body.preview_digest,'digest');copied++;
  response=run.items[0];response.status='completed';response.message='Verified';
 }else if(path.endsWith('/meridian-handover/preview')){
  assert.equal(exported,0);assert.deepEqual(body,{source_id:'redeye',artefact_id:777,file_name:'Test.dwg'});
  response={id:'reviewed',artefact_id:777,number:'N001',title:'Test',file_name:'Test.dwg',size:400,sha256:'a'.repeat(64),expires:Math.floor(Date.now()/1000)+300};
 }else if(path.endsWith('/meridian-handover/reviewed/download')){
  assert.equal(body.confirmed,true);exported++;
  return route.fulfill({contentType:'application/zip',body:Buffer.from('fixture')});
 }else throw new Error('Unexpected fixture route '+path);
 await route.fulfill({json:response});
});
try{
 await page.goto(root+'/#transfers');
 await page.getByLabel('Transfer source',{exact:true}).selectOption('meridian');
 await page.getByRole('button',{name:'Load source files',exact:true}).click();
 await page.getByText('Test.dwg · Revision C',{exact:true}).waitFor();
 await page.getByLabel('Copy Test.dwg').check();
 await page.getByLabel('Transfer destination',{exact:true}).selectOption('redeye');
 await page.getByRole('button',{name:'Load destination options',exact:true}).click();
 await page.getByLabel('Transfer folder handling').waitFor();
 assert.equal(await page.getByLabel('Transfer folder handling').locator('option').count(),1);
 await page.getByLabel('Confirm destination upload rules').check();
 await page.getByRole('button',{name:'Prepare transfer preview',exact:true}).click();
 await page.getByRole('heading',{name:'3. Review and confirm'}).waitFor();
 assert.equal(copied,0);
 await page.getByLabel('Confirm reviewed file copies').check();
 await page.getByRole('button',{name:'Confirm and copy ready files'}).click();
 await page.getByText('Batch finished. Review each file result below.').waitFor();
 assert.equal(copied,1);
 await page.getByLabel('Meridian handover RedEye source').selectOption('redeye');
 await page.getByLabel('RedEye artefact ID',{exact:true}).fill('777');
 await page.getByLabel('Original filename and extension').fill('Test.dwg');
 await page.getByRole('button',{name:'Preview RedEye handover'}).click();
 await page.getByText('N001 · Test',{exact:true}).waitFor();
 assert.equal(await page.getByRole('button',{name:'Download handover ZIP'}).isDisabled(),true);
 await page.getByLabel('Download the reviewed original and manifest for manual import.').check();
 const download=page.waitForEvent('download');
 await page.getByRole('button',{name:'Download handover ZIP'}).click();
 assert.match((await download).suggestedFilename(),/\.zip$/);
 await page.getByText('Handover ZIP downloaded. Nothing has been written to Meridian.').waitFor();
 assert.equal(exported,1);assert.deepEqual(errors,[]);
 console.log('Meridian handovers passed: source/revision selection, explicit forward copy, and separately reviewed reverse ZIP download. All vendor responses simulated.');
}finally{await browser.close();}
