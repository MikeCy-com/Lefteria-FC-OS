export type PrivateResultStatus='pending'|'completed';
export type PrivateMatchResult={result_version:number;result_status:PrivateResultStatus;home_score:number|null;away_score:number|null};
function score(value:unknown):value is number{return typeof value==='number'&&Number.isSafeInteger(value)&&value>=0&&value<=99;}
export function validResultInput(status:unknown,home:unknown,away:unknown):boolean{
  return status==='pending'?home===null&&away===null:status==='completed'&&score(home)&&score(away);
}
export function validPrivateMatchResult(value:unknown):value is PrivateMatchResult{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  return typeof r.result_version==='number'&&Number.isSafeInteger(r.result_version)&&r.result_version>=0&&r.result_version<=1000000&&
    (r.result_status!=='completed'||r.result_version>0)&&validResultInput(r.result_status,r.home_score,r.away_score);
}
export function matchingPrivateMatchResult(value:unknown,owner:string,host:string,id:string,version:number,status:PrivateResultStatus,home:unknown,away:unknown):boolean{
  if(!validPrivateMatchResult(value))return false;
  const r=value as PrivateMatchResult&{organization_id?:string;host_id?:string;id?:string;published?:boolean};
  return r.organization_id===owner&&r.host_id===host&&r.id===id&&r.published===false&&r.result_version===version&&r.result_status===status&&r.home_score===home&&r.away_score===away;
}
