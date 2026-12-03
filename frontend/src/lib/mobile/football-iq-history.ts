export type PassingHistorySample={scenario_version_id:string;rule_version:1;completed_runs:number;
  substantial_runs:number;opportunities:number;received:number;intercepted:number;decision_points:number;
  execution_points:number;evidence_status:'sufficient'|'insufficient';decision_percent:number|null;execution_percent:number|null};
export type PassingHistory={status:'available';window_days:30;sample_limit:100;samples:PassingHistorySample[]};
type Obj=Record<string,unknown>;
const shape=(x:unknown,keys:string[]):x is Obj=>!!x&&typeof x==='object'&&!Array.isArray(x)&&
  Object.keys(x).length===keys.length&&keys.every(k=>Object.hasOwn(x,k));
const number=(x:unknown,min:number,max:number):x is number=>typeof x==='number'&&Number.isInteger(x)&&x>=min&&x<=max;
const guid=(x:unknown):x is string=>typeof x==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(x)&&x!=='00000000-0000-0000-0000-000000000000';
// Integer arithmetic preserves PostgreSQL's positive half-up rounding.
const percent=(x:unknown,sufficient:boolean,points:number,opportunities:number)=>sufficient?
  number(x,0,100)&&x===Math.floor((100*points+opportunities)/(2*opportunities)):x===null;
export function validPassingHistory(x:unknown):x is PassingHistory{
  if(!shape(x,['status','window_days','sample_limit','samples'])||x.status!=='available'||x.window_days!==30||
    x.sample_limit!==100||!Array.isArray(x.samples)||x.samples.length>100)return false;
  const seen=new Set<string>();let total=0;
  for(const s of x.samples){
    if(!shape(s,['scenario_version_id','rule_version','completed_runs','substantial_runs','opportunities','received','intercepted',
      'decision_points','execution_points','evidence_status','decision_percent','execution_percent'])||
      !guid(s.scenario_version_id)||seen.has(s.scenario_version_id.toLowerCase())||s.rule_version!==1||
      !number(s.completed_runs,1,100)||!number(s.substantial_runs,0,s.completed_runs)||
      !number(s.opportunities,5*s.substantial_runs,1200*s.completed_runs)||
      !number(s.received,0,s.opportunities)||!number(s.intercepted,0,s.completed_runs)||s.received+s.intercepted!==s.opportunities||
      !number(s.decision_points,0,2*s.opportunities)||s.execution_points!==2*s.received)return false;
    seen.add(s.scenario_version_id.toLowerCase());total+=s.completed_runs;if(total>100)return false;
    const sufficient=s.opportunities>=5&&s.completed_runs>=2;
    if(s.evidence_status!==(sufficient?'sufficient':'insufficient')||
      !percent(s.decision_percent,sufficient,s.decision_points,s.opportunities)||
      !percent(s.execution_percent,sufficient,2*s.received,s.opportunities))return false;
  }
  return true;
}
export function passingActivity(history:PassingHistory){
  return history.samples.reduce((sum,s)=>({attempts:sum.attempts+s.completed_runs,opportunities:sum.opportunities+s.opportunities,
    received:sum.received+s.received}),{attempts:0,opportunities:0,received:0});
}
