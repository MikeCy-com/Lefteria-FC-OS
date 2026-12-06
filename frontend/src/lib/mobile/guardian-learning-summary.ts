export type GuardianLearningSummary =
  | {status:'not_started'|'on_hold'}
  | {status:'available';unit_number:number;lesson_completed:boolean;assessment_completed:boolean};

export function parseGuardianLearningSummary(value:unknown):GuardianLearningSummary|null{
  if(!value||typeof value!=='object'||Array.isArray(value))return null;
  const fields=value as Record<string,unknown>,count=Object.keys(fields).length;
  if(!Object.hasOwn(fields,'status'))return null;
  const status=fields.status;
  if(status==='not_started'||status==='on_hold')return count===1?{status}:null;
  if(status!=='available'||count!==4||
    !['unit_number','lesson_completed','assessment_completed'].every(key=>Object.hasOwn(fields,key)))return null;
  const {unit_number,lesson_completed,assessment_completed}=fields;
  if(typeof unit_number!=='number'||!Number.isInteger(unit_number)||unit_number<1||unit_number>520||
    typeof lesson_completed!=='boolean'||typeof assessment_completed!=='boolean')return null;
  return {status,unit_number,lesson_completed,assessment_completed};
}
