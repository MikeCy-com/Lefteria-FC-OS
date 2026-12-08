export type ReelProvider = 'direct'|'youtube'|'instagram'|'tiktok'|'facebook';
export interface FanReel {
  id:string; organization_id:'lefteria_fc'|'lefteria_fc_academy'; title:string; caption:string;
  provider:ReelProvider; media_url:string; published_at:string; likes_count:number; comments_count:number; liked:boolean;
}
export interface ReelComment {
  id:string; parent_id:string|null; body:string; author_name:string; own:boolean; created_at:string; state:'pending'|'approved';
}
export type ReelPage<T>={items:T[];next_offset:number|null};
type Fields=Record<string,unknown>;
const record=(value:unknown):value is Fields=>!!value&&typeof value==='object'&&!Array.isArray(value);
export const reelUuid=(value:unknown):value is string=>typeof value==='string'&&/^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/i.test(value);
const count=(value:unknown):value is number=>typeof value==='number'&&Number.isSafeInteger(value)&&value>=0;
const timestamp=(value:unknown):value is string=>typeof value==='string'&&Number.isFinite(Date.parse(value));
const fail=():never=>{throw Error('Η απόκριση των βίντεο δεν επαληθεύτηκε.');};

export function safeReelMedia(provider:unknown,value:unknown):value is string {
  if(typeof value!=='string'||value.length>2048||/[\\\s]/.test(value))return false;
  try {
    const url=new URL(value);
    if(url.protocol!=='https:'||url.username||url.password||url.port||url.hash||url.href!==value)return false;
    if(provider==='youtube')return url.hostname==='www.youtube.com'&&url.pathname==='/watch'&&/^\?v=[\w-]{11}$/.test(url.search);
    if(url.search)return false;
    if(provider==='direct')return ['lefteriafc.cy','www.lefteriafc.cy','media.lefteriafc.cy'].includes(url.hostname)&&
      /^\/(?:media\/|uploads\/reels\/|club\/)[a-zA-Z0-9_./-]+\.(?:mp4|webm)$/.test(url.pathname)&&!/%(?:2e|2f|5c)/i.test(url.pathname);
    if(provider==='instagram')return url.hostname==='www.instagram.com'&&/^\/reel\/[\w-]{1,80}\/$/.test(url.pathname);
    if(provider==='tiktok')return url.hostname==='www.tiktok.com'&&/^\/@[\w.]{1,32}\/video\/\d{5,25}$/.test(url.pathname);
    return provider==='facebook'&&url.hostname==='www.facebook.com'&&/^\/reel\/\d{5,25}\/$/.test(url.pathname);
  }catch{return false;}
}

export function readReel(value:unknown):FanReel {
  if(!record(value)||!reelUuid(value.id)||!(value.organization_id==='lefteria_fc'||value.organization_id==='lefteria_fc_academy')||
    typeof value.title!=='string'||!value.title.trim()||typeof value.caption!=='string'||!safeReelMedia(value.provider,value.media_url)||
    !timestamp(value.published_at)||!count(value.likes_count)||!count(value.comments_count)||typeof value.liked!=='boolean')return fail();
  return {id:value.id,organization_id:value.organization_id,title:value.title,caption:value.caption,provider:value.provider as ReelProvider,
    media_url:value.media_url,published_at:value.published_at,likes_count:value.likes_count,comments_count:value.comments_count,liked:value.liked};
}
export function readComment(value:unknown):ReelComment {
  if(!record(value)||!reelUuid(value.id)||(value.parent_id!==null&&!reelUuid(value.parent_id))||
    typeof value.body!=='string'||!value.body.trim()||typeof value.author_name!=='string'||!value.author_name.trim()||
    typeof value.own!=='boolean'||!timestamp(value.created_at)||!(value.state==='approved'||value.state==='pending'&&value.own))return fail();
  return {id:value.id,parent_id:value.parent_id,body:value.body,author_name:value.author_name,own:value.own,created_at:value.created_at,state:value.state};
}
export function readReelPage<T>(value:unknown,offset:number,read:(row:unknown)=>T):ReelPage<T> {
  if(!record(value)||!Array.isArray(value.items)||!(value.next_offset===null||count(value.next_offset)&&value.next_offset>offset))return fail();
  return {items:value.items.map(read),next_offset:value.next_offset};
}
export function readReelLike(value:unknown,desired:boolean) {
  if(!record(value)||value.liked!==desired||!count(value.likes_count))return fail();
  return {liked:desired,likes_count:value.likes_count};
}

/** Convert published, vetted provider URLs into their official player endpoints. */
export function reelEmbedUrl(provider:ReelProvider,media:string):string|null {
  if(provider==='direct'||!safeReelMedia(provider,media))return null;
  const canonical=new URL(media);
  if(provider==='youtube')
    return 'https://www.youtube.com/embed/'+canonical.searchParams.get('v')+'?autoplay=1&playsinline=1&rel=0';
  const segments=canonical.pathname.split('/').filter(Boolean);
  if(provider==='instagram')return 'https://www.instagram.com/p/'+segments[1]+'/embed';
  if(provider==='tiktok')return 'https://www.tiktok.com/embed/v2/'+segments.at(-1);
  return 'https://www.facebook.com/plugins/video.php?'+new URLSearchParams({href:media,show_text:'false',autoplay:'1'});
}
