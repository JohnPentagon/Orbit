// Profile configuration and transfer contract UI. All services simulated.
import {chromium} from 'playwright-core';
import assert from 'node:assert/strict';
const browser=await chromium.launch({executablePath:'/usr/bin/chromium',headless:true,args:['--no-sandbox']});
const page=await browser.newPage({viewport:{width:1440,height:1100}}),errors=[];page.on('pageerror',e=>errors.push(e.message));
let profiles=[],previews=0,saves=0;
await page.route('**/api/**',async route=>{const r=route.request(),p=new URL(r.url()).pathname,b=r.postData()?r.postDataJSON():{};let data;
 if(r.method()!=='GET')assert.equal(r.headers()['x-orbit-csrf'],'profile-csrf');
 if(p==='/api/health')data={mode:'hosted-workspace',version:'0.23.0'};
 else if(p==='/api/session')data={authenticated:true,csrf_token:'profile-csrf'};
 else if(p==='/api/workspace')data={identity:{user_id:'fixture',tenant_id:'fixture',role:'owner'},tenant:{name:'Profile UAT'},permissions:['view','connection','run'],projects:[{id:'test',name:'Project'}]};
 else if(p.endsWith('/transfers'))data={enabled:true,connections:[{id:'aps',name:'Autodesk',provider:'forma'},{id:'re',name:'RedEye bucket A',provider:'redeye',generation:1},{id:'other',name:'RedEye bucket B',provider:'redeye',generation:1}],mappings:[],upload_profiles:profiles,runs:[]};
 else if(p.endsWith('/profiles/re')){assert.ok(b.reviewed);assert.equal(b.expected_connection_generation,1);assert.equal(b.expected_workflow_id,5333);assert.equal(b.operation_key,'FlagFromMeridian');assert.equal(b.group_key,'TargetGroup');assert.equal(b.workflow_key,'');assert.deepEqual(b.operations,[{name:'Create new',value:'Information'}]);profiles=[{...b,id:'re',version:++saves}];data=profiles[0];}
 else if(p.endsWith('/sources/aps'))data={id:'sample',coverage:'One fixture file',files:[{id:'f1',name:'Plan.pdf',path:'Plan.pdf'}]};
 else if(p.includes('/targets/'))data={keys:[],groups:[{id:7,name:'Operational'}]};
 else if(p.endsWith('/preview')){previews++;assert.equal(b.operation,'Create new');assert.equal(b.group_id,7);assert.deepEqual(b.metadata,{DRAWING_NUM:'1234',DRAWING_TITLE:'Plan.pdf'});data={id:'run',source_name:'Autodesk',target_name:'RedEye',upload_profile:profiles[0],operation:b.operation,created:new Date().toISOString(),expires:Math.floor(Date.now()/1000)+1800,quality_mode:'skip',items:[]};}
 else throw new Error('Unexpected fixture '+p);
 await route.fulfill({json:data});});
try{
 await page.goto('http://127.0.0.1:8014/#transfers');await page.getByRole('heading',{name:'File transfers',exact:true}).waitFor();
 await page.getByLabel('Transfer source',{exact:true}).selectOption('aps');await page.getByRole('button',{name:'Load source files',exact:true}).click();await page.getByLabel('Copy Plan.pdf',{exact:true}).check();
 await page.getByLabel('Transfer destination',{exact:true}).selectOption('re');await page.getByText('Set up bucket upload-rule profile',{exact:true}).click();
 await page.getByLabel('Upload profile template').selectOption('supplied');await page.getByLabel('Upload profile bucket_reference').fill('Bucket A');
 assert.equal(await page.getByRole('button',{name:'Save bucket profile',exact:true}).isDisabled(),true);
 await page.getByLabel('Confirm bucket upload profile').check();await page.getByRole('button',{name:'Save bucket profile',exact:true}).click();await page.getByText('Edit bucket upload-rule profile',{exact:true}).waitFor();assert.equal(saves,1);assert.equal(previews,0);
 await page.getByRole('button',{name:'Load destination options',exact:true}).click();await page.getByLabel('Transfer upload operation').selectOption('Create new');assert.equal(await page.getByRole('option',{name:'Revise',exact:true}).count(),0);assert.equal(await page.getByLabel('Transfer workflow').isDisabled(),true);
 await page.getByLabel('Transfer group',{exact:true}).selectOption('7');await page.getByLabel('Transfer validation').selectOption('skip');
 await page.getByText('Additional upload-rule metadata',{exact:true}).click();for(const [i,key,value] of [[1,'DRAWING_NUM','1234'],[2,'DRAWING_TITLE','Plan.pdf']]){await page.getByRole('button',{name:'Add upload key',exact:true}).click();await page.getByLabel('Upload metadata key '+i,{exact:true}).fill(key);await page.getByLabel('Upload metadata value '+i,{exact:true}).fill(value);}
 await page.getByLabel('Confirm destination upload rules').check();await page.getByRole('button',{name:'Prepare transfer preview',exact:true}).click();await page.getByText(/Bucket profile:.*operation: Create new/).waitFor();assert.equal(previews,1);
 await page.setViewportSize({width:390,height:844});assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
 await page.getByLabel('Transfer destination',{exact:true}).selectOption('other');await page.getByRole('button',{name:'Load destination options',exact:true}).click();assert.equal(await page.getByLabel('Transfer upload operation').count(),0);await page.getByText('Set up bucket upload-rule profile',{exact:true}).waitFor();assert.deepEqual(errors,[]);
 console.log('Bucket profile UI passed: explicit save/confirmation, exact-key preset, supported operations, disabled script-selected workflow, preview contract, mobile and connection isolation. Simulated services.');
}finally{await browser.close();}
