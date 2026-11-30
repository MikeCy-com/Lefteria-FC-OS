// Convert a wall-clock time in Cyprus, independent of browser timezone.
// Refuse nonexistent and ambiguous daylight-saving transitions.
const formatter=new Intl.DateTimeFormat('sv-SE',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',hourCycle:'h23'});
export function cyprusLocal(value:Date):string{return formatter.format(value).replace(' ','T');}
export function cyprusInstant(local:string):string|null{
 if(!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(local)||local<'2000-01-01T00:00'||local>'2100-12-31T23:59')return null;
 const raw=Date.parse(local+'Z');if(!Number.isFinite(raw))return null;
 const matches=[2,3].map(offset=>new Date(raw-offset*3600000)).filter(date=>cyprusLocal(date)===local);
 return matches.length===1?matches[0].toISOString():null;
}
