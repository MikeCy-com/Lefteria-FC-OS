export type TrainingTimingBand='U6'|'U8'|'U10'|'U12'|'U14'|'U16'|'U18';
export type TrainingCadencePin={next_hours:number;practice_hours:number;band:TrainingTimingBand|null;all_revision:number;band_revision:number};
export type TrainingAssessmentPin={quiz_hours:number;band:TrainingTimingBand|null;all_revision:number;band_revision:number};
export type RecordedTrainingUnit={unit_number:number;released_at:string;lesson_completed:boolean;assessment_completed:boolean;
  practice_at:string;quiz_at:string;next_at:string;cadence:TrainingCadencePin;assessment:TrainingAssessmentPin};
export type PlayerTrainingUnitTiming={organization_id:'lefteria_fc_academy';player_id:string;evaluated_at:string}&(
  {status:'not_enrolled'|'not_assigned';unit:null}|{status:'recorded';unit:RecordedTrainingUnit});

const bands=['U6','U8','U10','U12','U14','U16','U18'];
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
// Preserve the API's sub-millisecond precision when proving elapsed hours.
function ticks(value:string){
  const fraction=/\.(\d{1,7})(?:Z|\+00:00)$/.exec(value)?.[1]??'';
  return BigInt(Date.parse(value.slice(0,19)+'Z'))*10000n+BigInt(fraction.padEnd(7,'0'));
}
function provenance(value:Record<string,unknown>){
  return integer(value.all_revision,0,2147483646)&&integer(value.band_revision,0,2147483646)&&
    (value.band===null?value.all_revision===0&&value.band_revision===0:
      typeof value.band==='string'&&bands.includes(value.band)&&(value.all_revision>0||value.band_revision>0));
}
function cadence(value:unknown):TrainingCadencePin|null{
  if(!exact(value,['next_hours','practice_hours','band','all_revision','band_revision'])||!provenance(value)||
    !integer(value.next_hours,168,672)||value.next_hours%24!==0||!integer(value.practice_hours,48,168)||
    (value.band===null&&(value.next_hours!==168||value.practice_hours!==48)))return null;
  return {next_hours:value.next_hours,practice_hours:value.practice_hours,band:value.band as TrainingTimingBand|null,
    all_revision:value.all_revision as number,band_revision:value.band_revision as number};
}
function assessment(value:unknown):TrainingAssessmentPin|null{
  if(!exact(value,['quiz_hours','band','all_revision','band_revision'])||!provenance(value)||
    !integer(value.quiz_hours,96,672)||(value.band===null&&value.quiz_hours!==96))return null;
  return {quiz_hours:value.quiz_hours,band:value.band as TrainingTimingBand|null,
    all_revision:value.all_revision as number,band_revision:value.band_revision as number};
}
export function playerTrainingUnitTimingUrl(playerId:string){
  return player(playerId)?'/api/admin/hub/players/'+encodeURIComponent(playerId)+'/training-unit-timing':null;
}

/** Recorded assignment facts only. None of the returned dates proves current
 * eligibility or delivery, and the three thresholds need not be chronological. */
export function readPlayerTrainingUnitTiming(value:unknown,playerId:string):PlayerTrainingUnitTiming|null{
  if(!playerTrainingUnitTimingUrl(playerId)||!exact(value,['organization_id','player_id','evaluated_at','status','unit'])||
    value.organization_id!=='lefteria_fc_academy'||value.player_id!==playerId||!instant(value.evaluated_at))return null;
  const root={organization_id:'lefteria_fc_academy' as const,player_id:playerId,evaluated_at:value.evaluated_at};
  if(value.status==='not_enrolled'||value.status==='not_assigned')return value.unit===null?{...root,status:value.status,unit:null}:null;
  if(value.status!=='recorded'||!exact(value.unit,['unit_number','released_at','lesson_completed','assessment_completed',
    'practice_at','quiz_at','next_at','cadence','assessment']))return null;
  const unit=value.unit;
  if(!integer(unit.unit_number,1,520)||!instant(unit.released_at)||!instant(unit.practice_at)||!instant(unit.quiz_at)||!instant(unit.next_at)||
    typeof unit.lesson_completed!=='boolean'||typeof unit.assessment_completed!=='boolean'||
    (unit.assessment_completed&&!unit.lesson_completed)||ticks(unit.released_at)>ticks(value.evaluated_at))return null;
  const savedCadence=cadence(unit.cadence),savedAssessment=assessment(unit.assessment);
  if(!savedCadence||!savedAssessment)return null;
  const release=ticks(unit.released_at),hour=36000000000n;
  if(ticks(unit.practice_at)!==release+BigInt(savedCadence.practice_hours)*hour||
    ticks(unit.quiz_at)!==release+BigInt(savedAssessment.quiz_hours)*hour||
    ticks(unit.next_at)!==release+BigInt(savedCadence.next_hours)*hour||
    (unit.assessment_completed&&ticks(unit.quiz_at)>ticks(value.evaluated_at)))return null;
  return {...root,status:'recorded',unit:{unit_number:unit.unit_number,released_at:unit.released_at,
    lesson_completed:unit.lesson_completed,assessment_completed:unit.assessment_completed,
    practice_at:unit.practice_at,quiz_at:unit.quiz_at,next_at:unit.next_at,cadence:savedCadence,assessment:savedAssessment}};
}
