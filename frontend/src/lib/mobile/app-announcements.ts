import {validReactions,type GroupChatRoom,type GroupChatReaction} from './group-chat.ts';

export type AnnouncementAudience='players'|'parents'|'both';
export const ANNOUNCEMENT_AUDIENCE_LABELS={players:'Παίκτες',parents:'Γονείς',both:'Παίκτες και γονείς'} as const;
export function validAnnouncementAudience(value:unknown):value is AnnouncementAudience {
  return value==='players'||value==='parents'||value==='both';
}
export function announcementAudienceAllows(audience:AnnouncementAudience,role:unknown):boolean {
  return role==='coach'||role==='management'||
    (role==='player'&&(audience==='players'||audience==='both'))||
    (role==='parent'&&(audience==='parents'||audience==='both'));
}

export type AppAnnouncementMedia={
  id:string;kind:'banner'|'attachment';file_name:string;
  content_type:'image/jpeg'|'application/pdf';size:number
};
export type AppAnnouncementMediaDownload=AppAnnouncementMedia &{base64:string};
export function validAppAnnouncementMedia(raw:unknown):raw is AppAnnouncementMedia {
  if(!value(raw))return false;
  return typeof raw.id==='string'&&/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(raw.id)&&
    typeof raw.file_name==='string'&&raw.file_name.length>0&&raw.file_name.length<=96&&
    Number.isInteger(raw.size)&&
    ((raw.kind==='banner'&&raw.content_type==='image/jpeg'&&
       raw.file_name==='banner.jpg'&&(raw.size as number)>=4&&(raw.size as number)<=1048576)||
     (raw.kind==='attachment'&&raw.content_type==='application/pdf'&&
       /^[A-Za-z0-9][A-Za-z0-9 ._()-]{0,91}\.pdf$/i.test(raw.file_name)&&
       (raw.size as number)>=8&&(raw.size as number)<=2097152));
}
export function validAppAnnouncementMediaList(raw:unknown):raw is AppAnnouncementMedia[] {
  return Array.isArray(raw)&&raw.length<=4&&
    raw.every(validAppAnnouncementMedia)&&
    raw.filter(m=>m.kind==='banner').length<=1&&
    raw.filter(m=>m.kind==='attachment').length<=3&&
    new Set(raw.map(m=>m.id)).size===raw.length;
}
export function validAppAnnouncementMediaDownload(raw:unknown,expected:AppAnnouncementMedia):
  raw is AppAnnouncementMediaDownload {
  if(!value(raw)||!validAppAnnouncementMedia(raw))return false;
  return raw.id===expected.id&&raw.kind===expected.kind&&
    raw.file_name===expected.file_name&&raw.content_type===expected.content_type&&
    raw.size===expected.size&&'base64' in raw&&typeof raw.base64==='string'&&
    raw.base64.length<=Math.ceil(expected.size/3)*4+Math.ceil(expected.size/57)*2+8&&
    /^[A-Za-z0-9+/=\r\n]*$/.test(raw.base64);
}
export type AppAnnouncement={
  id:string;organization_id:'lefteria_fc'|'lefteria_fc_academy';
  group_id:string;title:string;body:string;published_at:string;status:'published';
  audience:AnnouncementAudience;
  reactions:GroupChatReaction[];media?:AppAnnouncementMedia[]
};
export type AppAnnouncementPage={announcements:AppAnnouncement[];next_offset:number|null};

const value=(v:unknown):v is Record<string,unknown>=>
  !!v&&typeof v==='object'&&!Array.isArray(v);
export function validAppAnnouncement(raw:unknown,room:GroupChatRoom):raw is AppAnnouncement {
  return value(raw)&&typeof raw.id==='string'&&/^ann_[a-f0-9]{32}$/.test(raw.id)&&
    raw.organization_id===room.organization_id&&raw.group_id===room.group_id&&
    raw.status==='published'&&validReactions(raw.reactions)&&
    validAnnouncementAudience(raw.audience)&&
    (raw.media===undefined||validAppAnnouncementMediaList(raw.media))&&
    typeof raw.title==='string'&&raw.title.length>0&&raw.title.length<=140&&
    typeof raw.body==='string'&&raw.body.length>0&&raw.body.length<=4000&&
    typeof raw.published_at==='string'&&raw.published_at.length<=64&&
    !Number.isNaN(Date.parse(raw.published_at));
}
export function validAppAnnouncementPage(raw:unknown,room:GroupChatRoom):raw is AppAnnouncementPage {
  if(!value(raw)||!Array.isArray(raw.announcements)||raw.announcements.length>50)return false;
  const items=raw.announcements;
  return items.every((item:unknown)=>validAppAnnouncement(item,room))&&
    new Set(items.map((a:AppAnnouncement)=>a.id)).size===items.length&&
    (raw.next_offset===null||(Number.isInteger(raw.next_offset)&&
      (raw.next_offset as number)>=0&&(raw.next_offset as number)<=100050));
}
export type AppAnnouncementReactionSnapshot={
  announcement_id:string;reactions:GroupChatReaction[]
};
export function validAppAnnouncementReactionSnapshot(raw:unknown,id:string):
  raw is AppAnnouncementReactionSnapshot {
  return value(raw)&&raw.announcement_id===id&&validReactions(raw.reactions);
}

export type AnnouncementArchiveItem = {
  id:string;organization_id:'lefteria_fc'|'lefteria_fc_academy';group_id:string;group_name:string;
  title:string;body:string;published_at:string;audience:AnnouncementAudience
};
export type AnnouncementArchivePage = { announcements:AnnouncementArchiveItem[];next_offset:number|null };

export function announcementOffset(raw:string|null,step:number):number {
  const offset=raw && /^\d{1,6}$/.test(raw)?Number(raw):0;
  return offset<=100000 && offset%step===0?offset:0;
}
export function announcementArchiveHref(offset=0):string {
  return '/app?tab=announcements'+(offset?'&archive_offset='+offset:'');
}
export function announcementDetailHref(item:AnnouncementArchiveItem,offset:number):string {
  const query=new URLSearchParams({tab:'announcements',organization_id:item.organization_id,
    group:item.group_id,notice:item.id,view:'notice'});
  if(offset)query.set('archive_offset',String(offset));
  return '/app?'+query;
}
export function validAnnouncementArchive(raw:unknown,offset:number):raw is AnnouncementArchivePage {
  if(!value(raw)||!Array.isArray(raw.announcements)||raw.announcements.length>20 ||
    !(raw.next_offset===null||(raw.announcements.length===20&&raw.next_offset===offset+20&&offset<=99980)))return false;
  const rows=raw.announcements;
  return rows.every(item=>value(item)&&typeof item.id==='string'&&/^ann_[a-f0-9]{32}$/.test(item.id)&&
    (item.organization_id==='lefteria_fc'||item.organization_id==='lefteria_fc_academy')&&
    typeof item.group_id==='string'&&/^[a-zA-Z0-9_-]{1,128}$/.test(item.group_id)&&
    typeof item.group_name==='string'&&item.group_name.length>0&&item.group_name.length<=200&&
    typeof item.title==='string'&&item.title.length>0&&item.title.length<=140&&
    validAnnouncementAudience(item.audience)&&
    typeof item.body==='string'&&item.body.length>0&&Array.from(item.body).length<=240&&
    typeof item.published_at==='string'&&item.published_at.length<=64&&Number.isFinite(Date.parse(item.published_at)))&&
    new Set(rows.map(item=>item.id)).size===rows.length;
}
