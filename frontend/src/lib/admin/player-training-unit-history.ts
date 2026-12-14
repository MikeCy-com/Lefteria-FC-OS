export type TrainingUnitHistoryCursor={unit_number:number;attempt:number};
export type TrainingUnitHistoryEntry=TrainingUnitHistoryCursor&{released_at:string;lesson_completed:boolean;assessment:{score:number;total:number}|null};
export type PlayerTrainingUnitHistory={organization_id:'lefteria_fc_academy';player_id:string;evaluated_at:string;
  status:'not_enrolled'|'not_assigned'|'recorded';next_before:TrainingUnitHistoryCursor|null;entries:TrainingUnitHistoryEntry[]};

function exact(value:unknown,keys:string[]):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value)&&Object.keys(value).length===keys.length&&
    keys.every(key=>Object.hasOwn(value,key));
}
function integer(value:unknown,min:number,max:number):value is number{
  return typeof value==='number'&&Number.isInteger(value)&&value>=min&&value<=max;
}
function player(value:unknown):value is string{
  return typeof value==='string'&&value.length>=1&&value.length<=128&&value.trim()===value&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
function instant(value:unknown):value is string{
  if(typeof value!=='string'||!/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(value)||value.startsWith('0000-'))return false;
  const parsed=new Date(value);
  return Number.isFinite(parsed.getTime())&&parsed.toISOString().slice(0,19)===value.slice(0,19);
}
function ticks(value:string){
  const fraction=/\.(\d{1,7})(?:Z|\+00:00)$/.exec(value)?.[1]??'';
  return BigInt(Date.parse(value.slice(0,19)+'Z'))*10000n+BigInt(fraction.padEnd(7,'0'));
}
function cursor(value:unknown):TrainingUnitHistoryCursor|null{
  return exact(value,['unit_number','attempt'])&&integer(value.unit_number,1,520)&&integer(value.attempt,0,2147483647)?
    {unit_number:value.unit_number,attempt:value.attempt}:null;
}
function older(left:TrainingUnitHistoryCursor,right:TrainingUnitHistoryCursor){
  return left.unit_number<right.unit_number||(left.unit_number===right.unit_number&&left.attempt<right.attempt);
}
export function playerTrainingUnitHistoryUrl(playerId:string,before:TrainingUnitHistoryCursor|null=null){
  if(!player(playerId))return null;
  const route='/api/admin/hub/players/'+encodeURIComponent(playerId)+'/training-unit-history';
  if(before===null)return route;
  const bound=cursor(before);if(!bound)return null;
  return route+'?'+new URLSearchParams({before_unit_number:String(bound.unit_number),before_attempt:String(bound.attempt)}).toString();
}

/** One bounded, live page of recorded native work. Replacement ordinals are
 * not quiz retries; cutover gaps and split replacement chains are legitimate. */
export function readPlayerTrainingUnitHistory(value:unknown,playerId:string,before:TrainingUnitHistoryCursor|null=null):PlayerTrainingUnitHistory|null{
  if(!playerTrainingUnitHistoryUrl(playerId,before)||
    !exact(value,['organization_id','player_id','evaluated_at','status','next_before','entries'])||
    value.organization_id!=='lefteria_fc_academy'||value.player_id!==playerId||!instant(value.evaluated_at)||
    !Array.isArray(value.entries)||value.entries.length>25)return null;
  const root={organization_id:'lefteria_fc_academy' as const,player_id:playerId,evaluated_at:value.evaluated_at};
  if(value.status==='not_enrolled'||value.status==='not_assigned')return value.entries.length===0&&value.next_before===null?
    {...root,status:value.status,next_before:null,entries:[]}:null;
  if(value.status!=='recorded'||(before===null&&value.entries.length===0))return null;
  const entries:TrainingUnitHistoryEntry[]=[];
  let bound=before;
  for(const entry of value.entries){
    if(!exact(entry,['unit_number','attempt','released_at','lesson_completed','assessment'])||
      !integer(entry.unit_number,1,520)||!integer(entry.attempt,0,2147483647)||!instant(entry.released_at)||
      ticks(entry.released_at)>ticks(value.evaluated_at)||typeof entry.lesson_completed!=='boolean')return null;
    const key={unit_number:entry.unit_number,attempt:entry.attempt};
    if(bound&&!older(key,bound))return null;
    const prior=entries.at(-1);
    if(prior?.unit_number===entry.unit_number&&ticks(prior.released_at)!==ticks(entry.released_at))return null;
    let assessment:{score:number;total:number}|null=null;
    if(entry.assessment!==null){
      if(!entry.lesson_completed||!exact(entry.assessment,['score','total'])||
        !integer(entry.assessment.score,0,20)||!integer(entry.assessment.total,3,20)||entry.assessment.score>entry.assessment.total)return null;
      assessment={score:entry.assessment.score,total:entry.assessment.total};
    }
    entries.push({...key,released_at:entry.released_at,lesson_completed:entry.lesson_completed,assessment});bound=key;
  }
  const next=value.next_before===null?null:cursor(value.next_before);
  if(value.next_before!==null){
    const last=entries.at(-1);
    if(!next||entries.length!==25||!last||next.unit_number!==last.unit_number||next.attempt!==last.attempt||
      (next.unit_number===1&&next.attempt===0))return null;
  }
  return {...root,status:'recorded',next_before:next,entries};
}
