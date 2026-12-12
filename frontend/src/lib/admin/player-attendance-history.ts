export type PlayerAttendanceHistoryRow = {
  event_id: string; day: string; title: string;
  attendance: 'present'|'absent'|null;
  attendance_source: 'os_manager'|'legacy_import'|'not_recorded';
  rsvp: 'going'|'not_going'|'maybe'|'no_response'|null;
};
export type PlayerAttendanceHistory = {
  organization_id: 'lefteria_fc_academy'; player_id: string;
  from: string; to: string; rows: PlayerAttendanceHistoryRow[];
};

const DAY=86400000;
const object=(value:unknown):value is Record<string,unknown>=>
  !!value&&typeof value==='object'&&!Array.isArray(value);
const exact=(value:Record<string,unknown>,keys:string[])=>
  Object.keys(value).length===keys.length&&keys.every(key=>Object.hasOwn(value,key));
function dayNumber(value:unknown):number|null {
  if(typeof value!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(value)||value<'1900-01-01')return null;
  const n=Date.parse(value+'T00:00:00Z');
  return Number.isFinite(n)&&new Date(n).toISOString().slice(0,10)===value?n/DAY:null;
}
export function validAttendanceRange(from:unknown,to:unknown):boolean {
  const a=dayNumber(from),b=dayNumber(to);
  return a!==null&&b!==null&&a<=b&&b-a<=365;
}
export function parsePlayerAttendanceHistory(value:unknown,playerId:string,from:string,to:string):PlayerAttendanceHistory|null {
  if(!validAttendanceRange(from,to)||!object(value)||
    !exact(value,['organization_id','player_id','from','to','rows'])||
    value.organization_id!=='lefteria_fc_academy'||value.player_id!==playerId||
    value.from!==from||value.to!==to||!Array.isArray(value.rows)||value.rows.length>500)return null;
  const seen=new Set<string>();
  for(const row of value.rows){
    if(!object(row)||!exact(row,['event_id','day','title','attendance','attendance_source','rsvp'])||
      typeof row.event_id!=='string'||row.event_id.length<1||row.event_id.length>128||/[\x00-\x1f\x7f]/.test(row.event_id)||
      seen.has(row.event_id)||typeof row.day!=='string'||dayNumber(row.day)===null||row.day<from||row.day>to||
      typeof row.title!=='string'||row.title.length>500||
      !(row.rsvp===null||row.rsvp==='going'||row.rsvp==='not_going'||row.rsvp==='maybe'||row.rsvp==='no_response'))return null;
    if(row.attendance===null){
      if(row.attendance_source!=='not_recorded'||row.rsvp===null)return null;
    }else if((row.attendance!=='present'&&row.attendance!=='absent')||
      (row.attendance_source!=='os_manager'&&row.attendance_source!=='legacy_import'))return null;
    seen.add(row.event_id);
  }
  return value as PlayerAttendanceHistory;
}
export function summarizeRecordedAttendance(rows:readonly PlayerAttendanceHistoryRow[]) {
  let present=0,absent=0,unrecorded=0;
  for(const row of rows){
    if(row.attendance==='present')present++;
    else if(row.attendance==='absent')absent++;
    else unrecorded++;
  }
  const recorded=present+absent;
  return {present,absent,unrecorded,recorded,recordedPresencePercent:recorded?Math.round(present*100/recorded):null};
}
