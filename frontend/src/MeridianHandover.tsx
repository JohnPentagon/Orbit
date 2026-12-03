import {useState} from 'react';

type Source = {id:string;name:string;provider:string};
type Preview = {
 id:string; artefact_id:number; number?:string; title?:string; file_name:string;
 size:number; sha256:string; expires:number;
};

export default function MeridianHandover({project,sources,enabled}:{project:string;sources:Source[];enabled:boolean}) {
 const [source,setSource]=useState(''),[artefact,setArtefact]=useState(''),[fileName,setFileName]=useState(''),
  [preview,setPreview]=useState<Preview|null>(null),[confirmed,setConfirmed]=useState(false),
  [busy,setBusy]=useState(false),[error,setError]=useState(''),[notice,setNotice]=useState('');
 const endpoint='/api/projects/'+encodeURIComponent(project)+'/meridian-handover';
 function reset(){setPreview(null);setConfirmed(false);setError('');setNotice('');}
 async function request(suffix:string,body:unknown){
  const response=await fetch(endpoint+suffix,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});
  if(!response.ok){
   const result=await response.json().catch(()=>null);
   throw new Error(result?.detail?.message||result?.detail||`Request failed (HTTP ${response.status}).`);
  }
  return response;
 }
 async function run(action:()=>Promise<void>){
  setBusy(true);setError('');setNotice('');
  try{await action();}catch(e){setError((e as Error).message);setConfirmed(false);}finally{setBusy(false);}
 }
 async function prepare(){
  reset();
  const id=Number(artefact);
  if(!/^\d+$/.test(artefact)||!Number.isSafeInteger(id)||id<=0)throw new Error('Enter a valid RedEye artefact ID.');
  const response=await request('/preview',{source_id:source,artefact_id:id,file_name:fileName.trim()});
  setPreview(await response.json() as Preview);
 }
 async function download(){
  if(!preview||!confirmed)return;
  const response=await request('/'+encodeURIComponent(preview.id)+'/download',{confirmed:true});
  const zip=await response.blob();
  if(zip.type!=='application/zip')throw new Error('Orbit did not return a handover ZIP.');
  const url=URL.createObjectURL(zip);
  try{
   const anchor=document.createElement('a');anchor.href=url;
   anchor.download=`RedEye-${preview.artefact_id}-Meridian-handover.zip`;
   document.body.append(anchor);anchor.click();anchor.remove();
  }finally{setTimeout(()=>URL.revokeObjectURL(url),1000);}
  setConfirmed(false);setNotice('Handover ZIP downloaded. Nothing has been written to Meridian.');
 }
 return <section className="portal-panel">
  <h2>RedEye → Meridian handover</h2>
  <p>Download one latest-approved RedEye PDF or DWG with a manifest and SHA-256 hash for manual PowerWeb import. This does not upload to Meridian or replace a released file.</p>
  <fieldset disabled={busy||!enabled} className="profile-fields">
   <label>RedEye source<select aria-label="Meridian handover RedEye source" value={source} onChange={e=>{setSource(e.target.value);reset();}}>
    <option value="">Choose a RedEye connection</option>
    {sources.filter(c=>c.provider==='redeye').map(c=><option key={c.id} value={c.id}>{c.name}</option>)}
   </select></label>
   <label>RedEye artefact ID<input inputMode="numeric" value={artefact} onChange={e=>{setArtefact(e.target.value);reset();}} /></label>
   <label>Original filename and extension<input maxLength={124} value={fileName} placeholder="e.g. Drawing-001.dwg" onChange={e=>{setFileName(e.target.value);reset();}} /></label>
   <button className="secondary" disabled={!source||!artefact||!fileName.trim()} onClick={()=>void run(prepare)}>Preview RedEye handover</button>
  </fieldset>
  {error&&<div className="message error" role="alert">{error}</div>}{notice&&<div className="message success" role="status">{notice}</div>}
  {busy&&<p role="status">Checking approved RedEye content…</p>}
  {preview&&<div>
   <h3>{preview.number||`Artefact ${preview.artefact_id}`}{preview.title&&' · '+preview.title}</h3>
   <p>{preview.file_name} · {(preview.size/1024).toFixed(1)} KiB</p>
   <p>SHA-256: <code>{preview.sha256}</code></p>
   <label className="check-label"><input type="checkbox" checked={confirmed} disabled={busy} onChange={e=>setConfirmed(e.target.checked)} />Download the reviewed original and manifest for manual import.</label>
   <button className="primary" disabled={busy||!enabled||!confirmed} onClick={()=>void run(download)}>Download handover ZIP</button>
  </div>}
 </section>;
}
