import {noise} from './fan-feed-mix.ts';
import type {PublicOrganization} from '../public/types.ts';
import {publishedMediaUrl} from '../admin/published-media.ts';
import {publicationKey} from './fan-club-publications.ts';
import {fanSocialId} from './fan-social.ts';
import {safeReelMedia,type ReelProvider} from './fan-reels.ts';

export const FAN_AD_REFRESH_MS=30_000;
export const FAN_AD_IMAGE_INPUT_BYTES=5*1024*1024;
export type FanAdSourceKind='sponsor'|'product'|'reel';
export type FanAdDraft={source_kind:FanAdSourceKind;source_id:string;starts_at:string;ends_at:string;every_n:number;priority:number};
export type FanAdCreative={source_kind:FanAdSourceKind;source_id:string;organization_id:PublicOrganization;title:string;summary:string|null;
  image_url:string|null;website:string|null;price_eur:number|null;provider:ReelProvider|null;media_url:string|null};
export type FanAdvertisement={id:string;organization_id:PublicOrganization;revision:number;starts_at:string;ends_at:string;every_n:number;priority:number;creative:FanAdCreative};
export type FanAdvertisementPage={items:FanAdvertisement[];server_time:string;refresh_after_seconds:30};
export type FanAdLease={items:FanAdvertisement[];serverTime:number;observedAt:number;deadline:number};
export const fanAdRecord=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
export const fanAdInteger=(value:unknown,min:number,max:number):value is number=>typeof value==='number'&&Number.isSafeInteger(value)&&value>=min&&value<=max;
export const fanAdOwner=(value:unknown):value is PublicOrganization=>value==='lefteria_fc'||value==='lefteria_fc_academy';
const text=(value:unknown,max:number):value is string=>typeof value==='string'&&value.length<=max&&!/[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/.test(value);
export const fanAdInstant=(value:unknown):value is string=>typeof value==='string'&&/T.*(?:Z|[+-]\d{2}:\d{2})$/.test(value)&&Number.isFinite(Date.parse(value))&&Date.parse(value)>=Date.parse('2000-01-01T00:00:00Z')&&Date.parse(value)<=Date.parse('2100-12-31T23:59:59Z');
const kind=(value:unknown):value is FanAdSourceKind=>value==='sponsor'||value==='product'||value==='reel';
const sourceId=(value:unknown):value is string=>text(value,128)&&value.trim().length>0&&!/[\r\n\t]/.test(value);
const failure=()=>Error('Η διαφήμιση δεν επαληθεύτηκε.');

export function readFanAdDraft(value:unknown):FanAdDraft{
  if(!fanAdRecord(value)||!kind(value.source_kind)||!sourceId(value.source_id)||!fanAdInstant(value.starts_at)||!fanAdInstant(value.ends_at)||
    Date.parse(value.ends_at)<=Date.parse(value.starts_at)||Date.parse(value.ends_at)-Date.parse(value.starts_at)>366*86400000||
    !fanAdInteger(value.every_n,3,20)||!fanAdInteger(value.priority,0,100)||value.source_kind==='reel'&&!fanSocialId(value.source_id))throw failure();
  return {source_kind:value.source_kind,source_id:value.source_id,starts_at:value.starts_at,ends_at:value.ends_at,every_n:value.every_n,priority:value.priority};
}
function safeWebsite(value:unknown):string|null{
  if(!text(value,2048)||value!==value.trim())return null;
  try{const url=new URL(value);return url.protocol==='https:'&&!url.username&&!url.password?url.href:null;}catch{return null;}
}
export function fanAdImagePath(id:string,revision:number){return '/api/mobile/fan-community/social/advertisements/'+id+'/image?revision='+revision;}
export function readFanAdCreative(value:unknown,owner:PublicOrganization,protectedImage:string|null=null):FanAdCreative{
  if(!fanAdRecord(value)||value.organization_id!==owner||!kind(value.source_kind)||!sourceId(value.source_id)||!text(value.title,300)||!value.title.trim()||
    !(value.summary===null||text(value.summary,12000))||!(value.image_url===null||text(value.image_url,2048))||
    !(value.website===null||text(value.website,2048))||!(value.price_eur===null||typeof value.price_eur==='number'&&Number.isFinite(value.price_eur)&&value.price_eur>=0)||
    !(value.provider===null||['direct','youtube','instagram','tiktok','facebook'].includes(String(value.provider)))||!(value.media_url===null||text(value.media_url,2048)))throw failure();
  if(value.source_kind==='reel'&&(!fanSocialId(value.source_id)||!safeReelMedia(value.provider,value.media_url)))throw failure();
  if(value.source_kind!=='reel'&&(value.provider!==null||value.media_url!==null))throw failure();
  // Only the exact authorized placement image is fetched with a bearer token. Other media stays public.
  const image=value.image_url===protectedImage&&protectedImage!==null?protectedImage:publishedMediaUrl(value.image_url);
  return {source_kind:value.source_kind,source_id:value.source_id,organization_id:owner,title:value.title,summary:value.summary as string|null,
    image_url:image,website:safeWebsite(value.website),price_eur:value.price_eur as number|null,provider:value.provider as ReelProvider|null,media_url:value.media_url as string|null};
}
export function readFanAdvertisement(value:unknown):FanAdvertisement{
  if(!fanAdRecord(value)||!fanSocialId(value.id)||!fanAdOwner(value.organization_id)||!fanAdInteger(value.revision,1,2147483647)||!fanAdRecord(value.creative))throw failure();
  const draft=readFanAdDraft({...value,source_kind:value.creative.source_kind,source_id:value.creative.source_id});
  const creative=readFanAdCreative(value.creative,value.organization_id,fanAdImagePath(value.id,value.revision));
  return {id:value.id,organization_id:value.organization_id,revision:value.revision,starts_at:draft.starts_at,ends_at:draft.ends_at,every_n:draft.every_n,priority:draft.priority,creative};
}
export function readFanAdvertisementPage(value:unknown):FanAdvertisementPage{
  if(!fanAdRecord(value)||!Array.isArray(value.items)||value.items.length>200||!fanAdInstant(value.server_time)||value.refresh_after_seconds!==30)throw failure();
  const items=value.items.map(readFanAdvertisement),now=Date.parse(value.server_time);
  if(new Set(items.map(item=>item.id)).size!==items.length||items.some(item=>Date.parse(item.starts_at)>now||Date.parse(item.ends_at)<=now))throw failure();
  return {items,server_time:value.server_time,refresh_after_seconds:30};
}
/** Use a monotonic clock and a request-start deadline: a delayed reply cannot renew an old authorization lease. */
export function leaseFanAdvertisements(page:FanAdvertisementPage,startedAt:number,receivedAt:number):FanAdLease{
  if(!Number.isFinite(startedAt)||!Number.isFinite(receivedAt)||receivedAt<startedAt)throw failure();
  // Anchoring the server snapshot at request start also expires known end times conservatively across a slow response.
  return {items:page.items,serverTime:Date.parse(page.server_time),observedAt:startedAt,deadline:startedAt+FAN_AD_REFRESH_MS};
}
export function liveFanAdvertisements(lease:FanAdLease|null,now:number):FanAdvertisement[]{
  if(!lease||now>=lease.deadline||now<lease.observedAt)return [];
  const serverNow=lease.serverTime+now-lease.observedAt;
  return lease.items.filter(item=>Date.parse(item.starts_at)<=serverNow&&serverNow<Date.parse(item.ends_at));
}
export function fanAdvertisementDeadline(lease:FanAdLease|null,now:number):number|null{
  if(!lease)return null;
  const future=lease.items.map(item=>lease.observedAt+Date.parse(item.ends_at)-lease.serverTime).filter(deadline=>deadline>now);
  return Math.max(now,Math.min(lease.deadline,...future));
}
export function paidSource(ad:FanAdvertisement){
  return [ad.creative.source_kind,ad.organization_id,ad.creative.source_id].join(':');
}
type PaidOptions={seed?:number; gap?:(ad:FanAdvertisement)=>number};
/** Windows, current source, stock and role are checked by the lease service. Within
 * that pool use oldest eligible exposure first, priority second and a stable draw
 * for ties. Alternate placement ids cannot reset the same creative's cooldown. */
export function insertFanAdvertisements<T extends {key:string}>(organic:readonly T[],advertisements:readonly FanAdvertisement[],options:PaidOptions={}):(T|{key:string;kind:'advertisement';advertisement:FanAdvertisement})[]{
  const ranked=[...advertisements].filter(ad=>ad.every_n<=organic.length).map(ad=>({
    ad,source:paidSource(ad),draw:noise(options.seed??0,ad.id),gap:Math.max(3,options.gap?.(ad)??3)
  })).sort((a,b)=>b.ad.priority-a.ad.priority||b.draw-a.draw||a.ad.id.localeCompare(b.ad.id));
  const result:(T|{key:string;kind:'advertisement';advertisement:FanAdvertisement})[]=[];
  const lastShown=new Map<string,number>(),lastOwner=new Map<string,number>(),nextSource=new Map<string,number>();
  let lastAdvertisement=0;
  for(let index=0;index<organic.length;index++){
    result.push(organic[index]);
    const position=index+1;
    if(position-lastAdvertisement<3)continue;
    let chosen:typeof ranked[number]|undefined,oldest=Infinity;
    for(const candidate of ranked){
      const {ad,source,gap}=candidate;
      const previous=lastShown.get(source)??0;
      if(position<(nextSource.get(source)??0)||position-previous<ad.every_n||position-(lastOwner.get(ad.organization_id)??0)<gap)continue;
      if(previous<oldest){chosen=candidate;oldest=previous;}
      if(!previous)break;
    }
    if(!chosen)continue;
    const {ad,source}=chosen;
    result.push({key:'advertisement:'+ad.id+':'+position,kind:'advertisement',advertisement:ad});
    lastShown.set(source,position);
    nextSource.set(source,position+ad.every_n);
    lastOwner.set(ad.organization_id,position);
    lastAdvertisement=position;
  }
  return result;
}
export function fanAdvertisementHref(creative:FanAdCreative):string{
  if(creative.source_kind==='reel')return '/app?'+new URLSearchParams({tab:'home',channel:'reels',reel:creative.source_id});
  return '/app?'+new URLSearchParams({tab:'home',publication:publicationKey({kind:creative.source_kind,owner:creative.organization_id,id:creative.source_id})});
}
