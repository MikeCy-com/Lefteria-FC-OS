import {rankFeed,owners,type MixEntry,type MixSession} from './fan-feed-mix.ts';
import type {FanSocialPost,FanSocialView} from './fan-social.ts';
import type {FanPublication} from './fan-club-publications.ts';
import {publicationKey} from './fan-club-publications.ts';
import type {FanReel} from './fan-reels.ts';
import type {ClubHomePreview} from './club-home.ts';
import type {PublicOrganization} from '../public/types.ts';
import {insertFanAdvertisements,paidSource,type FanAdvertisement} from './fan-advertisements.ts';

export type FanFeedCard =
  |{key:string;kind:'creator';post:FanSocialPost}
  |{key:string;kind:'publication';publication:FanPublication}
  |{key:string;kind:'reel';reel:FanReel}
  |{key:string;kind:'advertisement';advertisement:FanAdvertisement}
  |{key:string;kind:'match';match:NonNullable<ClubHomePreview['next']>}
  |{key:string;kind:'polls';owner:PublicOrganization};

type Organic=Exclude<FanFeedCard,{kind:'advertisement'}>;
type Entry=MixEntry<Organic>;
const stamp=(date:string|null)=>date?Date.parse(date):undefined;

function classify(card:Organic):Entry{
  const common={key:card.key,value:card};
  if(card.kind==='creator'){
    const {post}=card;
    return {...common,owner:'fans',author:post.author.member_id??post.author.handle??'community',
      channel:post.video?'reels':post.images.length?'photos':'text',format:post.video?'video':post.images.length?'photo':'text',
      timestamp:stamp(post.published_at??post.created_at)};
  }
  if(card.kind==='match')return {...common,owner:'lefteria_fc',author:'lefteria_fc',channel:'fixtures',format:'interactive',
    timestamp:card.match.kickoff??stamp(card.match.date),live:card.match.status!=='Scheduled'};
  if(card.kind==='polls')return {...common,owner:card.owner,author:card.owner,channel:'polls',format:'interactive'};
  if(card.kind==='reel')return {...common,owner:card.reel.organization_id,author:card.reel.organization_id,
    channel:'reels',format:'video',timestamp:stamp(card.reel.published_at)};
  const row=card.publication;
  return {...common,owner:row.owner,author:row.owner,timestamp:stamp(row.date),
    format:row.kind==='product'?'shop':row.image?'photo':'text',
    channel:row.kind==='product'?'products':row.kind==='event'?'events':row.kind==='photo'?'photos':'stories'};
}

type PublicInput={publications:FanPublication[];preview:ClubHomePreview|null};
function editorial(input:PublicInput,allowed:(owner:PublicOrganization)=>boolean,mixed:boolean):Organic[]{
  const rows:Organic[]=[];
  for(const publication of input.publications){
    if(!allowed(publication.owner)||publication.kind==='sponsor'||(mixed&&publication.kind==='product'&&publication.inStock!==true))continue;
    rows.push({key:publicationKey(publication),kind:'publication',publication});
  }
  if(allowed('lefteria_fc'))for(const match of [input.preview?.next,input.preview?.scheduled]){
    if(!match)continue;
    const key='match:'+(match.slug??match.date);
    if(!rows.some(row=>row.key===key))rows.push({key,kind:'match',match});
  }
  return rows;
}

// Guests only see credential-free editorial data and the public fixture projection.
export function guestMix(input:PublicInput,session:MixSession,pinned:string[]){
  const rows=editorial(input,()=>true,true).filter((row):row is Extract<Organic,{kind:'match'|'publication'}> =>
    row.kind==='publication'||row.kind==='match');
  return rankFeed(rows.map(value=>({...classify(value),value})),session,pinned);
}

type SocialInput=PublicInput&{posts:FanSocialPost[];reels:FanReel[];view:FanSocialView;author?:string|null;
  official?:PublicOrganization|null;followedOfficials?:string[];advertisements?:FanAdvertisement[];organicOrder?:string[];
  scopedVideos?:boolean;session?:MixSession;selected?:string|null;pollOwners?:string[]};

export function rankOrganic(input:SocialInput):Organic[]{
  const {posts,view,author,official}=input;
  const creators=official?[]:posts.filter(post=>!author||view==='reposts'||post.author.member_id===author)
    .map(post=>({key:'creator:'+post.id,kind:'creator' as const,post}));
  const topics=view==='topics'||view==='tag';
  if((view!=='for-you'&&view!=='following'&&!topics)||author)return creators;
  const allowed=(owner:PublicOrganization)=>official?owner===official:view!=='following'||!!input.followedOfficials?.includes(owner);
  const mixed=view==='for-you'&&!official;
  const rows:Organic[]=topics?[...creators]:[...creators,...editorial(input,allowed,mixed)];
  // The scoped endpoint also includes matching followed hashtags on unfollowed official pages.
  for(const reel of input.reels)if((input.scopedVideos&&!official)||(!topics&&allowed(reel.organization_id)))rows.push({key:'reel:'+reel.id,kind:'reel',reel});
  for(const owner of owners){
    if(!topics&&allowed(owner)&&input.pollOwners?.includes(owner))rows.push({key:'polls:'+owner,kind:'polls',owner});
  }
  const pinned=input.organicOrder?.length?input.organicOrder:input.selected?['creator:'+input.selected]:[];
  // A direct official page and Following remain independent of discovery weights.
  if(!mixed){
    const fixed=new Map(pinned.map((key,index)=>[key,index]));
    const ordered=rows.map(row=>({row,order:fixed.get(row.key)??fixed.size,timestamp:classify(row).timestamp||0}));
    return ordered.sort((a,b)=>a.order-b.order||b.timestamp-a.timestamp).map(item=>item.row);
  }
  return rankFeed(rows.map(classify),input.session??{seed:0,policy:null},pinned);
}

function organicSource(row:Organic){
  if(row.kind==='reel')return 'reel:'+row.reel.organization_id+':'+row.reel.id;
  return row.kind==='publication'&&row.publication.kind==='product'?row.key:null;
}

export function withPlacements(organic:Organic[],input:Pick<SocialInput,'view'|'author'|'official'|'session'|'advertisements'|'organicOrder'|'followedOfficials'>):FanFeedCard[]{
  if(input.official||input.author||(input.view!=='for-you'&&input.view!=='following')||!input.advertisements?.length)return organic;
  const policy=input.session?.policy;
  if(input.session&&!policy)return organic;
  const fixed=new Set(input.organicOrder);
  const protectedSources=new Set(organic.filter(row=>fixed.has(row.key)).map(organicSource));
  const eligible=input.advertisements.filter(ad=>!protectedSources.has(paidSource(ad))&&
    (input.view!=='following'||input.followedOfficials?.includes(ad.organization_id))&&
    (!policy||policy.scopes[ad.organization_id].ads_enabled));
  const options={seed:input.session?.seed,gap:(ad:FanAdvertisement)=>policy?.scopes[ad.organization_id].ad_gap??3};
  // Reserve only creatives that will fit. Never drop an organic item for a campaign
  // whose slot lies past the end of a short feed or has already expired.
  const scheduled=insertFanAdvertisements(organic,eligible,options);
  const sources=new Set(organic.map(organicSource));
  const reserved=new Set<string>();
  let position=0;
  for(const row of scheduled){
    if(row.kind!=='advertisement'){position++;continue;}
    const source=paidSource(row.advertisement);
    if(sources.has(source)&&position<organic.length-reserved.size)reserved.add(source);
  }
  const remainder=organic.filter(row=>!reserved.has(organicSource(row)??''));
  const paid=eligible.filter(ad=>!sources.has(paidSource(ad))||reserved.has(paidSource(ad)));
  return insertFanAdvertisements(remainder,paid,options);
}

export function mixFanFeed(input:SocialInput):FanFeedCard[]{
  return withPlacements(rankOrganic(input),input);
}
