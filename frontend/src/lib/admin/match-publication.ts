export type PublicationStatus='PrivatePending'|'PrivateResult'|'Scheduled'|'Completed'|'Cancelled';
export type MatchPublication={version:number;fixture_id:string;status:PublicationStatus;home_score:number|null;away_score:number|null};
export type MatchPublicationAction='publish'|'score'|'cancel'|'stage_score'|'clear_private'|'publish_result';
const record=(x:unknown):x is Record<string,unknown>=>x!==null&&typeof x==='object'&&!Array.isArray(x);
export const validMatchScore=(n:unknown):n is number=>typeof n==='number'&&Number.isSafeInteger(n)&&n>=0&&n<=99;
export const editsMatchScore=(action:MatchPublicationAction)=>action==='score'||action==='stage_score';
export function validMatchPublication(value:unknown,id:string):value is MatchPublication{
  if(!record(value)||!Number.isSafeInteger(value.version)||Number(value.version)<1||Number(value.version)>1000000||value.fixture_id!=='os-match-'+id)return false;
  return value.status==='Completed'||value.status==='PrivateResult'?validMatchScore(value.home_score)&&validMatchScore(value.away_score):
    (value.status==='Scheduled'||value.status==='Cancelled'||value.status==='PrivatePending')&&value.home_score===null&&value.away_score===null;
}
export function allowedMatchPublicationAction(value:MatchPublication|null|undefined,action:MatchPublicationAction):boolean{
  if(value===undefined)return false;
  if(action==='publish')return value===null||value.status==='PrivatePending';
  if(action==='stage_score')return value===null||value.status==='PrivatePending'||value.status==='PrivateResult';
  if(action==='clear_private'||action==='publish_result')return value?.status==='PrivateResult';
  if(action==='score')return value?.status==='Scheduled'||value?.status==='Completed';
  return action==='cancel'&&value?.status==='Scheduled';
}
export function matchesPublicationWrite(value:unknown,owner:string,id:string,expected:number,action:MatchPublicationAction,home:number|null,away:number|null):boolean{
  const statuses:Record<MatchPublicationAction,PublicationStatus>={publish:'Scheduled',score:'Completed',cancel:'Cancelled',stage_score:'PrivateResult',clear_private:'PrivatePending',publish_result:'Completed'};
  return record(value)&&value.id===id&&value.organization_id===owner&&value.notifications_sent===false&&
    validMatchPublication(value,id)&&value.version===expected+1&&value.status===statuses[action]&&
    value.home_score===home&&value.away_score===away;
}
