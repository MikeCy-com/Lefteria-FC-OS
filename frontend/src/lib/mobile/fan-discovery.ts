import type {components} from '../api/schema';
import {fanSocialId,isFanAvatar,readFanSocialComments} from './fan-social.ts';
import {topicKey} from './fan-social-text.ts';

type Schemas=components['schemas'];
export type FanInterests=Schemas['FanTopicPreferences'] & {revision:number};
export type TopicAction='follow'|'mute'|'clear';
export type DayItem=Schemas['FanDayItem'] & {
  kind:'post'|'reel';format:'text'|'photo'|'video';revision:number|null;deadline:number;
};
export const activityFilters=['all','conversation','mentions','reposts'] as const;
export type ActivityFilter=typeof activityFilters[number];
export type ActivityItem=Schemas['FanActivityItem'] & {
  kind:'reply'|'comment'|'mention'|'tagged'|'repost';revision:number;
};

const invalid=()=>new Error('Οι ενημερώσεις της κοινότητας δεν επαληθεύτηκαν.');
const object=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
const version=(value:unknown,min=1):value is number=>typeof value==='number'&&Number.isSafeInteger(value)&&value>=min&&value<=2147483647;
const date=(value:unknown)=>typeof value==='string'?Date.parse(value):NaN;
const text=(value:unknown,limit:number)=>typeof value==='string'&&[...value].length<=limit;
const list=(value:unknown):value is string[]=>Array.isArray(value)&&value.length<=50&&
  value.every(tag=>typeof tag==='string'&&topicKey(tag)===tag)&&new Set(value).size===value.length;

export function readInterests(value:unknown):FanInterests {
  if(!object(value)||!version(value.revision,0)||!list(value.followed)||!list(value.muted))throw invalid();
  const muted=new Set(value.muted);
  if(value.followed.some(tag=>muted.has(tag)))throw invalid();
  return {revision:value.revision,followed:value.followed,muted:value.muted};
}

export const dayKey=(row:DayItem)=>[row.kind,row.id,Date.parse(row.published_at),row.revision??0].join(':');
export const dayHref=(row:DayItem)=>'/app?'+new URLSearchParams({tab:'home',channel:'community',view:'day',pick:dayKey(row)});
export function readFanDay(data:unknown,started:number):DayItem[]{
  if(!object(data)||!Array.isArray(data.items)||data.items.length>12||!Number.isFinite(date(data.server_time)))throw invalid();
  const stamp=date(data.server_time),keys=new Set<string>();
  const result:DayItem[]=[];
  for(const entry of data.items){
    if(!object(entry)||!fanSocialId(entry.id)||keys.has(entry.id))throw invalid();
    keys.add(entry.id);
    // Subtract the entire request duration. Device wall-clock changes cannot extend a highlight.
    const age=stamp-date(entry.published_at),deadline=started+86400000-age;
    if(!Number.isFinite(age)||age<0||age>86400000)throw invalid();
    if(entry.kind==='post'){
      if(!version(entry.revision)||entry.organization_id!==null||!text(entry.name,100)||
        !(entry.avatar_url===null||isFanAvatar(entry.avatar_url))||
        !(entry.format==='photo'||entry.format==='text'||entry.format==='video'))throw invalid();
    }else if(entry.kind!=='reel'||entry.revision!==null||entry.name!==null||entry.avatar_url!==null||
      entry.format!=='video'||(entry.organization_id!=='lefteria_fc'&&entry.organization_id!=='lefteria_fc_academy'))throw invalid();
    if(deadline>performance.now())result.push({...entry,deadline} as DayItem);
  }
  return result;
}

export const activityKey=(row:ActivityItem)=>row.post_id+':'+(row.comment_id??row.kind);
export function readActivity(data:unknown,offset:number,filter:ActivityFilter){
  if(!object(data)||!Array.isArray(data.items)||data.items.length>20||
    !(data.next_offset===null||(version(data.next_offset)&&data.next_offset===offset+20&&data.next_offset<=10000)))throw invalid();
  const items=data.items.map((row:unknown)=>{
    if(!object(row)||!fanSocialId(row.post_id)||!version(row.revision)||!text(row.name,100)||
      !text(row.excerpt,160)||!Number.isFinite(date(row.created_at)))throw invalid();
    const scope=row.kind==='comment'||row.kind==='reply'?'conversation':row.kind==='mention'||row.kind==='tagged'?'mentions':
      row.kind==='repost'?'reposts':null;
    if(!scope||filter!=='all'&&scope!==filter)throw invalid();
    if(row.kind==='mention'||row.kind==='repost'?row.comment_id!==null:!fanSocialId(row.comment_id))throw invalid();
    return row as ActivityItem;
  });
  if(new Set(items.map(activityKey)).size!==items.length)throw invalid();
  return {items,next_offset:data.next_offset};
}

export function readActivityThread(data:unknown,postId:string,commentId:string){
  const page=readFanSocialComments(data);
  const items=page.items,last=items.at(-1);
  if(!last||last.id!==commentId||last.own||items.length!==(last.parent_id?2:1)||page.next_offset!==null||
    items.some(row=>row.post_id!==postId||row.state!=='approved')||
    (last.parent_id&&(items[0].id!==last.parent_id||items[0].parent_id!==null)))throw invalid();
  return page;
}
