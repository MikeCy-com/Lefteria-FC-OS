// Use Cyprus calendar dates rather than UTC or the device's timezone.
export function cyprusRegistrationDate(now=new Date()):string{
 const parts=new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).formatToParts(now);
 const part=(type:string)=>parts.find(p=>p.type===type)?.value;
 return part('year')+'-'+part('month')+'-'+part('day');
}
export function validRegistrationDate(value:unknown):value is string{
 if(typeof value!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(value))return false;
 const n=Date.parse(value+'T00:00:00Z');
 return Number.isFinite(n)&&new Date(n).toISOString().slice(0,10)===value;
}
export const emergencyRelationships=['Πατέρας','Μητέρα','Κηδεμόνας','Παππούς','Γιαγιά','Αδελφός','Αδελφή','Θείος','Θεία','Οικογενειακός φίλος'] as const;
// Empty remains optional, matching the existing API. Other needs an explicit
// description. Never send the UI-only "other" sentinel or extra DTO fields.
export function emergencyRelationshipValue(choice:string,other:string):string|null{
 if(choice==='')return '';
 if(choice==='other'){
  const value=other.trim();
  return value.length>0&&value.length<=80&&!/[\x00-\x1f\x7f]/.test(value)?value:null;
 }
 return emergencyRelationships.some(r=>r===choice)?choice:null;
}
