/** Private, per-device preference. Unavailable is represented by the controller
 * as null, not as an unconfigured preference. */
type TrainingPushQuietWindow={
  timezone_name:string;
  quiet_start_minute:number;
  quiet_end_minute:number;
};
export type TrainingPushQuietHoursRequest={operation:'read'|'clear'}|({operation:'set'}&TrainingPushQuietWindow);
export type TrainingPushQuietHours={configured:false}|({configured:true}&TrainingPushQuietWindow);

const windowKeys=['timezone_name','quiet_start_minute','quiet_end_minute'] as const;
const record=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
const exact=(value:Record<string,unknown>,keys:readonly string[]):boolean=>
  Reflect.ownKeys(value).length===keys.length&&keys.every(key=>Object.hasOwn(value,key));
const minute=(value:unknown):value is number=>
  typeof value==='number'&&Number.isInteger(value)&&value>=0&&value<=1439;

/** Match the API's ASCII tzdb shape; named-zone membership is checked on the server. */
export function validTrainingPushQuietTimezone(value:unknown):value is string {
  return typeof value==='string'&&(value==='UTC'||value.length<=128&&
    !value.startsWith('posix/')&&!value.startsWith('right/')&&
    /^[A-Za-z][A-Za-z0-9_+-]*(\/[A-Za-z0-9_+-]+)+(?![\s\S])/.test(value));
}

function validWindow(value:Record<string,unknown>):boolean{
  return validTrainingPushQuietTimezone(value.timezone_name)&&minute(value.quiet_start_minute)&&
    minute(value.quiet_end_minute)&&value.quiet_start_minute!==value.quiet_end_minute;
}

export function validTrainingPushQuietHoursRequest(value:unknown):value is TrainingPushQuietHoursRequest{
  if(!record(value))return false;
  if(value.operation==='read'||value.operation==='clear')return exact(value,['operation']);
  return value.operation==='set'&&exact(value,['operation',...windowKeys])&&validWindow(value);
}

export function validTrainingPushQuietHours(value:unknown,request:TrainingPushQuietHoursRequest):value is TrainingPushQuietHours{
  if(!record(value))return false;
  if(value.configured===false)return request.operation!=='set'&&exact(value,['configured']);
  return value.configured===true&&request.operation!=='clear'&&exact(value,['configured',...windowKeys])&&
    validWindow(value)&&(request.operation!=='set'||windowKeys.every(key=>value[key]===request[key]));
}

export function trainingPushQuietTime(value:unknown):string|null{
  if(!minute(value))return null;
  return String(Math.floor(value/60)).padStart(2,'0')+':'+String(value%60).padStart(2,'0');
}

export function trainingPushQuietMinute(value:unknown):number|null{
  if(typeof value!=='string'||value.length!==5||!/^([01][0-9]|2[0-3]):[0-5][0-9]$/.test(value))return null;
  return Number(value.slice(0,2))*60+Number(value.slice(3));
}
