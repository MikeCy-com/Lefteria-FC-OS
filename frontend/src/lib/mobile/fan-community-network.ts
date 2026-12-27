import {storyDeadline,type ReferenceKind} from './fan-stories.ts';
const idPattern=/^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i;
const handlePattern=/^[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]$/;
const states=['private','requested','listed','changed','declined','suspended'] as const;
const relationships=['none','pending','active'] as const;
export const networkViews=['discover','member','requests','sent','following','followers','blocked','muted'] as const;
export type NetworkView=typeof networkViews[number];
export type NetworkAction='follow'|'accept'|'decline'|'unfollow'|'remove_follower'|'block'|'unblock'|'mute'|'unmute';
export type NetworkOwner={state:typeof states[number];revision:number;has_profile:boolean;can_request:boolean;listed:boolean;discoverable:boolean;allow_follows:boolean;allow_messages:boolean;reference:string|null};
export type NetworkMember={member_id:string;handle:string;display_name:string;bio:string;relationship:typeof relationships[number];inbound:typeof relationships[number];allows_follows:boolean;can_message:boolean};
export type NetworkPage={items:NetworkMember[];next_offset:number|null};
export type MessageAttachment={kind:ReferenceKind;available:boolean;deadline:number|null};
export type NetworkMessage={number:number;created_at:string;body:string;outgoing:boolean;attachment?:MessageAttachment|null};
export type NetworkMail={items:NetworkMessage[];next_before:number|null};
export const networkId=(value:unknown):value is string=>typeof value==='string'&&idPattern.test(value);
function object(v:unknown):Record<string,unknown>{if(!v||typeof v!=='object')throw new Error('Μη έγκυρη απάντηση.');return v as Record<string,unknown>;}
const count=(v:unknown,min:number,max=Number.MAX_SAFE_INTEGER):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const listed=<T extends string>(v:unknown,choices:readonly T[]):v is T=>typeof v==='string'&&choices.includes(v as T);
export function networkOwner(value:unknown):NetworkOwner{
  const v=object(value);
  if(!listed(v.state,states)||!count(v.revision,0)||typeof v.has_profile!=='boolean'||typeof v.can_request!=='boolean'||
    typeof v.listed!=='boolean'||typeof v.discoverable!=='boolean'||typeof v.allow_follows!=='boolean'||typeof v.allow_messages!=='boolean'||
    !(v.reference===null||networkId(v.reference)))throw new Error('Μη έγκυρες ρυθμίσεις.');
  return {state:v.state,revision:v.revision,has_profile:v.has_profile,can_request:v.can_request,listed:v.listed,
    discoverable:v.discoverable,allow_follows:v.allow_follows,allow_messages:v.allow_messages,reference:v.reference};
}
export function networkPage(value:unknown):NetworkPage{
  const v=object(value);
  if(!Array.isArray(v.items)||v.items.length>20||!(v.next_offset===null||count(v.next_offset,1,10000)))throw new Error('Μη έγκυρος κατάλογος.');
  return {next_offset:v.next_offset,items:v.items.map(raw=>{
    const row=object(raw);
    if(!networkId(row.member_id)||typeof row.handle!=='string'||!handlePattern.test(row.handle)||typeof row.display_name!=='string'||
      [...row.display_name].length>60||typeof row.bio!=='string'||[...row.bio].length>240||!listed(row.relationship,relationships)||
      !listed(row.inbound,relationships)||typeof row.allows_follows!=='boolean'||typeof row.can_message!=='boolean')throw new Error('Μη έγκυρο μέλος.');
    return {member_id:row.member_id,handle:row.handle,display_name:row.display_name,bio:row.bio,relationship:row.relationship,
      inbound:row.inbound,allows_follows:row.allows_follows,can_message:row.can_message};
  })};
}
export function networkMail(value:unknown,started=performance.now()):NetworkMail {
  const v=object(value);
  if(!Array.isArray(v.items)||v.items.length>30||!(v.next_before===null||count(v.next_before,1)))throw new Error('Μη έγκυρα μηνύματα.');
  return {next_before:v.next_before,items:v.items.map(raw=>{
    const m=object(raw);
    if(!count(m.number,1)||typeof m.body!=='string'||[...m.body].length>1000||typeof m.outgoing!=='boolean'||
      typeof m.created_at!=='string'||!Number.isFinite(Date.parse(m.created_at)))throw new Error('Μη έγκυρο μήνυμα.');
    let attachment:MessageAttachment|null=null;
    if(m.attachment!=null){
      const a=object(m.attachment);
      if((a.kind!=='post'&&a.kind!=='story')||typeof a.available!=='boolean'||
        ((!a.available||a.kind==='post')&&a.expires_at!==null))throw Error('Μη έγκυρο συνημμένο.');
      const deadline=a.available&&a.kind==='story'?storyDeadline(a.expires_at,v.server_time,started):null;
      attachment={kind:a.kind,available:a.available&&(deadline===null||deadline>performance.now()),deadline};
    }
    return {number:m.number,body:m.body,outgoing:m.outgoing,created_at:m.created_at,attachment};
  })};
}
