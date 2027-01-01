// Bounded, fixed-repository evidence for the existing repair publishers.
// Three pin reads, then one complete current-run listing at every use boundary.
// Separate remote reads are observations, not an atomic GitHub lock.
const repository='MikeCy-com/Lefteria-FC-OS',root='https://api.github.com/repos/'+repository;
const fail=()=>{throw new Error('recorded_failure_not_current');};
const id=v=>Number.isSafeInteger(v)&&v>0;
const sha=v=>typeof v==='string'&&/^[0-9a-f]{40}$/.test(v);
const sameRepo=v=>typeof v==='string'&&v.toLowerCase()===repository.toLowerCase();
const date=v=>typeof v==='string'&&/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$/.test(v)&&Number.isFinite(Date.parse(v));
const states=new Set(['queued','requested','waiting','pending','in_progress','completed']);
const events=new Set(['pull_request','push','workflow_dispatch','schedule','pull_request_target','workflow_run','merge_group','repository_dispatch']);
const pins=new WeakSet();

function runIdentity(r,context){
  if(!id(r?.id)||!id(r.workflow_id)||!id(r.run_number)||!id(r.run_attempt)||!id(r.check_suite_id)||
    r.head_sha!==context.headSha||!date(r.created_at)||typeof r.head_branch!=='string'||!r.head_branch||
    !events.has(r.event)||!states.has(r.status)||(r.status==='completed'?typeof r.conclusion!=='string':r.conclusion!==null)||
    !sameRepo(r.repository?.full_name)||!sameRepo(r.head_repository?.full_name)||!id(r.repository.id)||
    r.head_repository.id!==r.repository.id)fail();
  let pullNumber=null;
  if(r.event==='pull_request'){
    if(!Array.isArray(r.pull_requests)||r.pull_requests.length!==1)fail();
    const p=r.pull_requests[0];
    if(!id(p?.number)||p.url!==root+'/pulls/'+p.number||p.head?.sha!==context.headSha||
      p.head?.ref!==r.head_branch||p.head.repo?.id!==r.repository.id||p.base?.repo?.id!==r.repository.id||
      p.head.repo.url!==root||p.base.repo.url!==root||typeof p.base.ref!=='string'||!sha(p.base.sha))fail();
    pullNumber=p.number;
  }
  return Object.freeze({runId:r.id,workflowId:r.workflow_id,runNumber:r.run_number,attempt:r.run_attempt,
    suiteId:r.check_suite_id,headSha:r.head_sha,headBranch:r.head_branch,event:r.event,status:r.status,
    conclusion:r.conclusion,createdAt:r.created_at,repositoryId:r.repository.id,pullNumber});
}
function jobIdentity(details){
  if(typeof details!=='string'||details.length>512)fail();
  let url;try{url=new URL(details);}catch{fail();}
  if(url.origin!=='https://github.com'||url.username||url.password||url.hash)fail();
  const prefix='/'+repository+'/actions/runs/';
  if(!url.pathname.toLowerCase().startsWith(prefix.toLowerCase()))fail();
  const parts=url.pathname.slice(prefix.length).split('/');
  if(parts.length!==3||parts[1]!=='job'||!parts.filter((_,i)=>i!==1).every(p=>/^[1-9][0-9]*$/.test(p)&&id(Number(p))))fail();
  return {runId:Number(parts[0]),jobId:Number(parts[2])};
}
export async function pinActionsFailure(api,context){
  if(typeof api!=='function'||!sha(context?.headSha)||!id(context.pullNumber)||
    typeof context.checkId!=='string'||!/^[1-9][0-9]*$/.test(context.checkId)||!id(Number(context.checkId))||
    typeof context.headBranch!=='string'||context.headBranch.length<1||context.headBranch.length>120)fail();
  const check=await api('GET','/check-runs/'+context.checkId);
  if(check?.id!==Number(context.checkId)||check.head_sha!==context.headSha||check.app?.slug!=='github-actions'||
    check.status!=='completed'||check.conclusion!=='failure'||!id(check.check_suite?.id))fail();
  const {runId,jobId}=jobIdentity(check.details_url);
  const run=runIdentity(await api('GET','/actions/runs/'+runId),context);
  if(run.runId!==runId||run.suiteId!==check.check_suite.id||run.event!=='pull_request'||
    run.pullNumber!==context.pullNumber||run.headBranch!==context.headBranch||run.status!=='completed'||run.conclusion!=='failure')fail();
  const page=await api('GET','/actions/runs/'+runId+'/attempts/'+run.attempt+'/jobs?per_page=100&page=1');
  if(!Array.isArray(page?.jobs)||!id(page.total_count)||page.total_count>100||page.total_count!==page.jobs.length)fail();
  const seen=new Set();let matched=false;
  for(const j of page.jobs){
    if(!id(j?.id)||seen.has(j.id)||j.run_id!==runId||j.head_sha!==context.headSha||
      (Object.hasOwn(j,'run_attempt')&&j.run_attempt!==run.attempt))fail();
    seen.add(j.id);
    if(j.id===jobId){
      if(j.check_run_url!==root+'/check-runs/'+context.checkId||j.status!=='completed'||j.conclusion!=='failure')fail();
      matched=true;
    }
  }
  if(!matched)fail();
  const pin=Object.freeze({...run,checkId:context.checkId,jobId});pins.add(pin);return pin;
}
export async function requireCurrentActionsFailure(api,pin){
  if(!pins.has(pin))fail();
  const page=await api('GET','/actions/workflows/'+pin.workflowId+'/runs?head_sha='+pin.headSha+'&per_page=100&page=1');
  if(!Array.isArray(page?.workflow_runs)||!id(page.total_count)||page.total_count>100||page.total_count!==page.workflow_runs.length)fail();
  const seenIds=new Set(),seenNumbers=new Set(),runs=[];let current;
  for(const row of page.workflow_runs){
    const r=runIdentity(row,pin);
    if(r.workflowId!==pin.workflowId||r.repositoryId!==pin.repositoryId||seenIds.has(r.runId)||seenNumbers.has(r.runNumber))fail();
    seenIds.add(r.runId);seenNumbers.add(r.runNumber);runs.push(r);
    if(r.runId===pin.runId){
      if(Object.keys(r).some(k=>r[k]!==pin[k]))fail();
      current=r;
    }
    // Distinct events or a single explicitly different PR have their own run
    // lineage. Missing or multiple PR associations already failed validation.
    if(r.event===pin.event&&r.pullNumber===pin.pullNumber&&
      (r.headBranch!==pin.headBranch||r.runNumber>pin.runNumber))fail();
  }
  if(!current)fail();
  runs.sort((a,b)=>a.runNumber-b.runNumber);
  for(let i=1;i<runs.length;i++)if(Date.parse(runs[i].createdAt)<Date.parse(runs[i-1].createdAt))fail();
  return true;
}
