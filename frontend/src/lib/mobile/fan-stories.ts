import type {components} from '../api/schema';
import {fanSocialId,isFanAvatar,readFanSocialPost,type FanSocialPost} from './fan-social.ts';

type Schemas=components['schemas'];
export type StoryItem=Schemas['FanStoryItem'] & {revision:number;deadline:number};
export type ShareFriend=Schemas['FanShareFriend'] & {
  last_message_at:string|null;last_kind:'post'|'story'|'text'|null;outgoing:boolean|null
};
export type ReferenceKind='post'|'story';
export type StorySelection={kind:'story';item:StoryItem}|{kind:'message';member:string;number:number};
export type LiveSource={post:FanSocialPost;canReply:boolean;deadline:number|null};
export const threadHref=(member:string)=>'/app?'+new URLSearchParams({tab:'home',channel:'members',view:'thread',member});
export const mailPostHref=(member:string,number:number)=>'/app?'+new URLSearchParams({tab:'home',channel:'community',view:'mail',member,number:String(number)});
export const createStoryHref='/app?tab=home&channel=community&view=mine&write=1&type=story';
const record=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);
const positive=(v:unknown):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>0;
const invalid=()=>new Error('Το περιεχόμενο δεν επαληθεύτηκε.');
const named=(v:Record<string,unknown>)=>fanSocialId(v.member_id)&&typeof v.name==='string'&&
  v.name.trim().length>0&&[...v.name].length<=100&&(v.avatar_url===null||isFanAvatar(v.avatar_url));
function cursor(value:unknown,offset:number){
  if(value!==null&&(!positive(value)||value!==offset+20||value>10000))throw invalid();
  return value;
}
export function storyDeadline(end:unknown,server:unknown,started:number){
  if(typeof end!=='string'||typeof server!=='string')throw invalid();
  const remaining=Date.parse(end)-Date.parse(server);
  if(!Number.isFinite(remaining)||remaining<0||remaining>86400000)throw invalid();
  return started+remaining;
}
export function readStories(value:unknown,offset:number,started:number){
  if(!record(value)||!Array.isArray(value.items)||value.items.length>20)throw invalid();
  const seen=new Set<string>(),items:StoryItem[]=[];
  for(const row of value.items){
    if(!record(row)||!named(row)||!fanSocialId(row.id)||seen.has(row.id)||!positive(row.revision)||
      typeof row.own!=='boolean')throw invalid();
    const deadline=storyDeadline(row.expires_at,value.server_time,started);
    seen.add(row.id);
    if(deadline>performance.now())items.push({...row,deadline} as StoryItem);
  }
  return {items,next:cursor(value.next_offset,offset)};
}
export function readShareFriends(value:unknown,offset:number){
  if(!record(value)||!Array.isArray(value.items)||value.items.length>20||typeof value.enabled!=='boolean'||
    !value.enabled&&(value.items.length||value.next_offset!==null))throw invalid();
  const items=value.items.map((row:unknown)=>{
    if(!record(row)||!named(row)||typeof row.handle!=='string'||!/^[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]$/.test(row.handle))throw invalid();
    if(row.last_message_at===null){
      if(row.last_kind!==null||row.outgoing!==null)throw invalid();
    }else if(typeof row.last_message_at!=='string'||!Number.isFinite(Date.parse(row.last_message_at))||
      typeof row.outgoing!=='boolean'||(row.last_kind!=='post'&&row.last_kind!=='story'&&row.last_kind!=='text'))throw invalid();
    return row as ShareFriend;
  });
  if(new Set(items.map(item=>item.member_id)).size!==items.length)throw invalid();
  return {items,enabled:value.enabled,next:cursor(value.next_offset,offset)};
}
export function readLiveSource(value:unknown,kind:ReferenceKind,started:number):LiveSource{
  if(!record(value)||typeof value.can_reply!=='boolean')throw invalid();
  const post=readFanSocialPost(value.post);
  if(post.state!=='published'||!post.published_at||post.audience==='private'||!!post.is_story!==(kind==='story'))throw invalid();
  if(kind==='post'){
    if(value.expires_at!==null||value.can_reply||post.audience!=='public'||!post.signals?.can_share)throw invalid();
    return {post,canReply:false,deadline:null};
  }
  const deadline=storyDeadline(value.expires_at,value.server_time,started);
  if(deadline<=performance.now()||!post.story_active||post.story_expires_at!==value.expires_at||!post.author.member_id||post.signals||value.can_reply&&post.own)throw invalid();
  return {post,canReply:value.can_reply,deadline};
}
export function readReceipt(value:unknown,client:string,member:string){
  if(!record(value)||!positive(value.number)||value.client_id!==client||value.member_id!==member)throw invalid();
  return {number:value.number,member};
}

// An ambiguous network result must reuse the same client ID for the same recipient,
// source revision and text. A confirmed send ends the attempt.
export function referenceAttempt(){
  let key='',id='';
  return {
    identify(kind:ReferenceKind,post:FanSocialPost,peer:string,note:string){
      const fingerprint=JSON.stringify([kind,post.id,post.revision,peer,note.trim()]);
      if(fingerprint!==key){id=crypto.randomUUID();key=fingerprint;}
      return id;
    },
    clear(){id='';key='';}
  };
}
