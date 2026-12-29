/** The social surface extends the existing fan posts; private owner history stays private. */
export const FAN_VIDEO_INPUT_BYTES = 50 * 1024 * 1024;
export const FAN_VIDEO_OUTPUT_BYTES = 25 * 1024 * 1024;
export const FAN_IMAGE_INPUT_BYTES = 5 * 1024 * 1024;
export const FAN_IMAGE_OUTPUT_BYTES = 1024 * 1024;
export const FAN_VIDEO_SECONDS = 60;
export const fanAudiences = ['private', 'followers', 'friends', 'public'] as const;
export type FanAudience = typeof fanAudiences[number];
export const socialViews=['for-you','following','mine','saved','reposts','mentions','tag','topics'] as const;
export type FanSocialView=typeof socialViews[number];
export type FanMention={member_id:string;handle:string};
export type FanSignals={
  mentions:FanMention[];relationship:'none'|'pending'|'active';can_follow:boolean;can_repost:boolean;can_share:boolean;
  reposted:boolean;reposts_count:number;reposted_by:FanMention|null;saved:boolean;
};
export type FanChoices={revision:number;mentions:boolean;reposts:boolean;sharing:boolean;portrait:boolean;portrait_available:boolean};
export type FanTargetKind = 'fan' | 'official' | 'player';
export type FanSocialVideo = {id:string;state:'quarantined'|'processing'|'ready'|'rejected';mime_type:string|null;duration_ms:number|null;width:number|null;height:number|null;bytes:number|null};
export type FanSocialModeration = {status:'queued'|'processing'|'retry'|'unavailable'|'clean'|'flagged';reason_codes:string[];checked_at:string|null};
export type FanSocialPost = {
  id:string;body:string;tags:string[];revision:number;created_at:string;changed_at:string;
  audience:FanAudience;state:'draft'|'checking'|'pending'|'published'|'rejected';published_at:string|null;own:boolean;
  author:{member_id:string|null;handle:string|null;display_name:string;avatar_url:string|null};
  images:number[];video:FanSocialVideo|null;likes_count:number;comments_count:number;liked:boolean;
  is_story?:boolean;story_expires_at?:string|null;story_active?:boolean;moderation?:FanSocialModeration|null;signals?:FanSignals|null;
};
export type FanSocialPage = {items:FanSocialPost[];next_offset:number|null};
export type FanTarget = {kind:FanTargetKind;id:string;handle:string|null;display_name:string;bio:string;avatar_url:string|null;
  organization_id:string|null;member_id:string|null;relationship:'none'|'pending'|'active';can_follow:boolean;can_message:boolean};
export type FanTargetPage = {items:FanTarget[];next_offset:number|null};
export type FanSocialComment = {mentions?:FanMention[];id:string;parent_id:string|null;body:string;author_name:string;own:boolean;state:'pending'|'approved'|'removed';created_at:string;post_id?:string};
export type FanSocialComments = {items:FanSocialComment[];next_offset:number|null};
export const fanSocialId=(value:unknown):value is string=>typeof value==='string'&&/^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i.test(value);
const isRecord=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
const integer=(value:unknown,min=0,max=Number.MAX_SAFE_INTEGER):value is number=>typeof value==='number'&&Number.isSafeInteger(value)&&value>=min&&value<=max;
const text=(value:unknown,max:number):value is string=>typeof value==='string'&&[...value].length<=max;
const nullableText=(value:unknown,max:number)=>value===null||text(value,max);
const date=(value:unknown):value is string=>typeof value==='string'&&Number.isFinite(Date.parse(value));
const enumValue=<T extends string>(value:unknown,values:readonly T[]):value is T=>typeof value==='string'&&values.includes(value as T);
const error=()=>new Error('Η απάντηση της κοινότητας δεν επαληθεύτηκε.');

export function readMentions(input:unknown):FanMention[]{
  if(!Array.isArray(input)||input.length>10)throw error();
  return input.map(value=>{
    if(!isRecord(value)||!fanSocialId(value.member_id)||typeof value.handle!=='string'||
      !/^[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]$/.test(value.handle))throw error();
    return {member_id:value.member_id,handle:value.handle};
  });
}
function readSignals(input:unknown):FanSignals|null{
  if(input==null)return null;
  if(!isRecord(input)||!enumValue(input.relationship,['none','pending','active'] as const)||
    typeof input.can_share!=='boolean'||typeof input.can_follow!=='boolean'||typeof input.can_repost!=='boolean'||
    typeof input.reposted!=='boolean'||typeof input.saved!=='boolean'||!integer(input.reposts_count))throw error();
  return {mentions:readMentions(input.mentions),relationship:input.relationship,can_follow:input.can_follow,
    can_repost:input.can_repost,can_share:input.can_share,reposted:input.reposted,reposts_count:input.reposts_count,
    reposted_by:input.reposted_by==null?null:readMentions([input.reposted_by])[0],saved:input.saved};
}
export function readFanChoices(value:unknown):FanChoices{
  if(!isRecord(value)||!integer(value.revision)||typeof value.mentions!=='boolean'||typeof value.reposts!=='boolean'||
     typeof value.sharing!=='boolean'||typeof value.portrait!=='boolean'||typeof value.portrait_available!=='boolean'||
     (value.portrait&&!value.portrait_available))throw error();
  return {revision:value.revision,mentions:value.mentions,reposts:value.reposts,sharing:value.sharing,
    portrait:value.portrait,portrait_available:value.portrait_available};
}
export const isFanAvatar=(value:unknown):value is string=>typeof value==='string'&&
  /^\/api\/uploads\/avatars\/[0-9a-f]{32}_[0-9a-f]{64}\.jpg$/.test(value);

export function readFanSocialPost(value:unknown,moderation=false):FanSocialPost {
  if(!isRecord(value)||!fanSocialId(value.id)||!text(value.body,2000)||!integer(value.revision,1)||
    !date(value.created_at)||!date(value.changed_at)||!enumValue(value.audience,fanAudiences)||
    !enumValue(value.state,['draft','checking','pending','published','rejected'] as const)||
    !(value.published_at===null||date(value.published_at))||typeof value.own!=='boolean'||
    !Array.isArray(value.tags)||value.tags.length>20||!value.tags.every(tag=>text(tag,64))||
    !Array.isArray(value.images)||value.images.length>4||new Set(value.images).size!==value.images.length||!value.images.every(slot=>integer(slot,1,4))||
    !integer(value.likes_count)||!integer(value.comments_count)||typeof value.liked!=='boolean'||!isRecord(value.author))throw error();
  const author=value.author;
  if(!(author.member_id===null||fanSocialId(author.member_id))||!nullableText(author.handle,30)||!text(author.display_name,100)||
    !nullableText(author.avatar_url,2048))throw error();
  const signals=moderation?null:readSignals(value.signals);
  if((value.is_story!=null&&typeof value.is_story!=='boolean')||value.is_story&&signals)throw error();
  if(value.story_expires_at!=null&&!date(value.story_expires_at)||value.story_active!=null&&typeof value.story_active!=='boolean')throw error();
  if(value.story_active&&(!value.is_story||value.state!=='published'||!value.story_expires_at))throw error();
  if(!moderation&&value.is_story&&!value.own&&!value.story_active)throw error();
  if(signals&&(signals.can_repost||signals.can_share||signals.reposted)&&(value.state!=='published'||value.audience!=='public'))throw error();
  let assessment:FanSocialModeration|null=null;
  if(value.moderation!==undefined&&value.moderation!==null){
    const m=value.moderation;
    if(!isRecord(m)||!moderation&&!value.own||
      !enumValue(m.status,['queued','processing','retry','unavailable','clean','flagged'] as const)||
      !Array.isArray(m.reason_codes)||m.reason_codes.length>32||
      !m.reason_codes.every(code=>text(code,80)&&code.length>0&&!/[\u0000-\u001f\u007f]/.test(code))||
      !(m.checked_at===null||date(m.checked_at)))throw error();
    assessment={status:m.status,reason_codes:[...m.reason_codes] as string[],checked_at:m.checked_at as string|null};
  }
  let video:FanSocialVideo|null=null;
  if(value.video!==null){
    const v=value.video;
    if(!isRecord(v)||!fanSocialId(v.id)||!enumValue(v.state,['quarantined','processing','ready','rejected'] as const)||
      !(v.mime_type===null||v.mime_type==='video/mp4')||!(v.duration_ms===null||integer(v.duration_ms,1,60000))||
      !(v.width===null||integer(v.width,1,1920))||!(v.height===null||integer(v.height,1,1920))||
      !(v.bytes===null||integer(v.bytes,1,FAN_VIDEO_OUTPUT_BYTES)))throw error();
    if(v.state==='ready'&&(!v.duration_ms||!v.width||!v.height||!v.bytes||v.mime_type!=='video/mp4'))throw error();
    video={id:v.id,state:v.state,mime_type:v.mime_type,duration_ms:v.duration_ms as number|null,width:v.width as number|null,height:v.height as number|null,bytes:v.bytes as number|null};
  }
  if(!moderation&&!value.own&&(value.state!=='published'||value.audience==='private'||video&&video.state!=='ready'))throw error();
  return {id:value.id,is_story:value.is_story===true,story_active:value.story_active===true,
    story_expires_at:date(value.story_expires_at)?value.story_expires_at:null,body:value.body,tags:[...value.tags] as string[],revision:value.revision,created_at:value.created_at,changed_at:value.changed_at,
    audience:value.audience,state:value.state,published_at:value.published_at as string|null,own:value.own,
    author:{member_id:author.member_id as string|null,handle:author.handle as string|null,display_name:author.display_name,avatar_url:isFanAvatar(author.avatar_url)?author.avatar_url:null},signals,
    images:[...value.images] as number[],video,likes_count:value.likes_count,comments_count:value.comments_count,liked:value.liked,moderation:assessment};
}
function page<T>(value:unknown,read:(item:unknown)=>T):{items:T[];next_offset:number|null}{
  if(!isRecord(value)||!Array.isArray(value.items)||value.items.length>30||!(value.next_offset===null||integer(value.next_offset,1,10000)))throw error();
  return {items:value.items.map(read),next_offset:value.next_offset as number|null};
}
export const readFanSocialPage=(value:unknown,moderation=false)=>page(value,item=>readFanSocialPost(item,moderation));
export function readFanTarget(value:unknown):FanTarget {
  if(!isRecord(value)||!enumValue(value.kind,['fan','official','player'] as const)||
    !(value.kind==='official'?enumValue(value.id,['lefteria_fc','lefteria_fc_academy'] as const):typeof value.id==='string'&&/^[A-Za-z0-9_-]{1,128}$/.test(value.id))||
    !nullableText(value.handle,30)||!text(value.display_name,200)||!text(value.bio,1000)||!nullableText(value.avatar_url,2048)||
    !(value.organization_id===null||enumValue(value.organization_id,['lefteria_fc','lefteria_fc_academy'] as const))||
    !(value.member_id===null||fanSocialId(value.member_id))||!enumValue(value.relationship,['none','pending','active'] as const)||
    typeof value.can_follow!=='boolean'||typeof value.can_message!=='boolean')throw error();
  return value as FanTarget;
}
export const readFanTargetPage=(value:unknown)=>page(value,readFanTarget);
export function readFanSocialComment(value:unknown,moderation=false):FanSocialComment {
  if(!isRecord(value)||!fanSocialId(value.id)||!(value.parent_id===null||fanSocialId(value.parent_id))||!text(value.body,1000)||
    !text(value.author_name,100)||typeof value.own!=='boolean'||!enumValue(value.state,['pending','approved','removed'] as const)||
    !date(value.created_at)||(value.post_id!=null&&!fanSocialId(value.post_id))||!moderation&&!value.own&&value.state!=='approved')throw error();
  return {...value,mentions:moderation||value.mentions==null?[]:readMentions(value.mentions)} as FanSocialComment;
}
export const readFanSocialComments=(value:unknown,moderation=false)=>page(value,item=>readFanSocialComment(item,moderation));
export function fanSocialFileError(file:Pick<File,'type'|'size'>):string|null {
  const mime=file.type.split(';')[0].toLowerCase();
  if(!Number.isSafeInteger(file.size)||file.size<=0)return 'Το αρχείο είναι κενό.';
  if(['image/jpeg','image/png','image/webp'].includes(mime))return file.size<=FAN_IMAGE_INPUT_BYTES?null:'Η φωτογραφία πρέπει να είναι έως 5 MiB.';
  if(['video/mp4','video/webm','video/quicktime'].includes(mime))return file.size<=FAN_VIDEO_INPUT_BYTES?null:'Το βίντεο πρέπει να είναι έως 50 MiB και 60 δευτερόλεπτα.';
  return 'Επίλεξε φωτογραφία JPG, PNG ή WebP ή βίντεο MP4, WebM ή MOV.';
}
export function fanCreatorHref(member:string|null):string {
  return member&&fanSocialId(member)?'/app?tab=home&channel=community&author='+encodeURIComponent(member):'/app?tab=profile';
}
export function fanCommunityHref(view:FanSocialView='for-you') {
  return '/app?'+new URLSearchParams({tab:'home',channel:'community',view});
}
/** Enforce the decoded output contract while streaming, not after buffering an unbounded response. */
export async function readFanSocialMedia(response:Response,kind:'image'|'video'):Promise<Blob> {
  const mime=response.headers.get('content-type')?.split(';')[0].toLowerCase();
  const expected=kind==='video'?'video/mp4':'image/jpeg';
  const limit=kind==='video'?FAN_VIDEO_OUTPUT_BYTES:FAN_IMAGE_OUTPUT_BYTES;
  const length=response.headers.get('content-length');
  if(mime!==expected||length!==null&&(!/^\d+$/.test(length)||Number(length)>limit))throw error();
  const reader=response.body?.getReader();
  if(!reader)throw error();
  const chunks:Uint8Array<ArrayBuffer>[]=[];
  let size=0;
  try{
    while(true){
      const {value,done}=await reader.read();if(done)break;
      size+=value.byteLength;if(size>limit){await reader.cancel();throw error();}
      chunks.push(new Uint8Array(value));
    }
  }finally{reader.releaseLock();}
  if(size<12)throw error();
  const blob=new Blob(chunks,{type:expected});
  const header=new Uint8Array(await blob.slice(0,12).arrayBuffer());
  if(kind==='image'&&(header[0]!==255||header[1]!==216)||kind==='video'&&String.fromCharCode(...header.slice(4,8))!=='ftyp')throw error();
  return blob;
}
