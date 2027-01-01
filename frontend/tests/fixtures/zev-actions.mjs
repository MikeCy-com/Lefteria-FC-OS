// Synthetic GitHub HTTP responses; all publisher tests call the actual modules.
export const actionsRepo='MikeCy-com/Lefteria-FC-OS';
const root='https://api.github.com/repos/'+actionsRepo;
export function actionsFixture({headSha,checkId,pullNumber,headBranch}){
  const repository={id:1433001537,full_name:actionsRepo};
  const repo={id:repository.id,url:root,name:'Lefteria-FC-OS'};
  const run={id:1001,workflow_id:101,run_number:10,run_attempt:1,head_sha:headSha,
    head_branch:headBranch,event:'pull_request',status:'completed',conclusion:'failure',check_suite_id:301,
    created_at:'2027-01-01T10:00:00Z',repository,head_repository:repository,
    pull_requests:[{number:pullNumber,url:root+'/pulls/'+pullNumber,
      head:{sha:headSha,ref:headBranch,repo},base:{sha:'9'.repeat(40),ref:'main',repo}}]};
  const check={id:Number(checkId),head_sha:headSha,status:'completed',conclusion:'failure',app:{slug:'github-actions'},
    check_suite:{id:run.check_suite_id},details_url:'https://github.com/'+actionsRepo+'/actions/runs/1001/job/2001'};
  const job={id:2001,run_id:run.id,head_sha:headSha,status:'completed',conclusion:'failure',
    check_run_url:root+'/check-runs/'+checkId};
  const flags={};let lists=0;
  const read=path=>{
    if(path==='/check-runs/'+checkId)return structuredClone(check);
    if(path==='/actions/runs/1001'){
      if(flags.noScope)throw new Error('github_request_failed');
      const r=structuredClone(run);if(flags.pendingAttempt){r.run_attempt=2;r.status='queued';r.conclusion=null;}
      if(flags.ambiguous)r.pull_requests=[];
      return r;
    }
    if(path==='/actions/runs/1001/attempts/1/jobs?per_page=100&page=1'){
      const j=structuredClone(job);
      if(flags.wrongJob)j.check_run_url=root+'/check-runs/987';
      return {total_count:flags.truncatedJobs?101:flags.missingJob?0:1,jobs:flags.missingJob?[]:[j]};
    }
    if(path==='/actions/workflows/101/runs?head_sha='+headSha+'&per_page=100&page=1'){
      lists++;
      const r=structuredClone(run),rows=[r];
      if(flags.changedAttempt){r.run_attempt=2;r.status=flags.greenAttempt?'completed':'queued';r.conclusion=flags.greenAttempt?'success':null;}
      if(flags.newRun||flags.distinctPr||flags.distinctEvent){
        const n=structuredClone(run);n.id++;n.run_number++;n.check_suite_id++;
        n.created_at='2027-01-01T10:01:00Z';n.status=flags.newRun==='green'?'completed':'queued';
        n.conclusion=flags.newRun==='green'?'success':null;
        if(flags.distinctPr){n.pull_requests[0].number++;n.pull_requests[0].url=root+'/pulls/'+n.pull_requests[0].number;}
        if(flags.distinctEvent){n.event='push';n.pull_requests=[];}
        rows.unshift(n);
      }
      if(flags.listAmbiguous)r.pull_requests=[];
      if(flags.duplicate)rows.push(structuredClone(r));
      if(flags.orderConflict&&rows.length>1)rows[0].created_at='2027-01-01T09:00:00Z';
      return {total_count:flags.truncated?101:rows.length,workflow_runs:rows};
    }
    return undefined;
  };
  return {read,flags,run,check,job,lists:()=>lists};
}
