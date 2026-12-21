import type {FanSocialPost,FanSocialView} from './fan-social.ts';
import type {FanPublication} from './fan-club-publications.ts';
import {publicationKey} from './fan-club-publications.ts';
import type {FanReel} from './fan-reels.ts';
import type {ClubHomePreview} from './club-home.ts';
import type {PublicOrganization} from '../public/types.ts';
import {insertFanAdvertisements,type FanAdvertisement} from './fan-advertisements.ts';

export type FanFeedCard =
  |{key:string;kind:'creator';post:FanSocialPost}
  |{key:string;kind:'publication';publication:FanPublication}
  |{key:string;kind:'reel';reel:FanReel}
  |{key:string;kind:'advertisement';advertisement:FanAdvertisement}
  |{key:string;kind:'match';match:NonNullable<ClubHomePreview['next']>}
  |{key:string;kind:'polls';owner:PublicOrganization};

/** An explicit chronological/community mix. No fabricated ranking, promotions or private sources. */
export function mixFanFeed(input:{posts:FanSocialPost[];publications:FanPublication[];reels:FanReel[];preview:ClubHomePreview|null;
  view:FanSocialView;author?:string|null;official?:PublicOrganization|null;followedOfficials?:string[];advertisements?:FanAdvertisement[];organicOrder?:string[]}):FanFeedCard[]{
  const {posts,view,author,official}=input;
  const creators=official?[]:posts.map(post=>({key:'creator:'+post.id,kind:'creator' as const,post}));
  if(view==='mine'||author)return creators;
  const allowed=(owner:PublicOrganization)=>official?owner===official:view!=='following'||input.followedOfficials?.includes(owner);
  const publicCards:FanFeedCard[]=[];
  const reels=input.reels.filter(row=>allowed(row.organization_id));
  // Sponsor directories remain intact; a feed promotion now requires an explicit active placement.
  const publications=input.publications.filter(row=>row.kind!=='sponsor'&&allowed(row.owner));
  if(reels[0])publicCards.push({key:'reel:'+reels[0].id,kind:'reel',reel:reels[0]});
  const matches=[input.preview?.next,input.preview?.scheduled].filter((row,index,rows)=>row&&rows.findIndex(other=>other?.slug===row.slug&&other?.date===row.date)===index);
  if(allowed('lefteria_fc'))for(const match of matches)if(match)publicCards.push({key:'match:'+(match.slug??match.date),kind:'match',match});
  for(let index=0;index<publications.length;index++){
    const publication=publications[index];publicCards.push({key:publicationKey(publication),kind:'publication',publication});
    if(index===1){
      for(const owner of ['lefteria_fc','lefteria_fc_academy'] as const)if(allowed(owner))publicCards.push({key:'polls:'+owner,kind:'polls',owner});
      for(const reel of reels.slice(1))publicCards.push({key:'reel:'+reel.id,kind:'reel',reel});
    }
  }
  if(publications.length<2){
    for(const owner of ['lefteria_fc','lefteria_fc_academy'] as const)if(allowed(owner))publicCards.push({key:'polls:'+owner,kind:'polls',owner});
    for(const reel of reels.slice(1))publicCards.push({key:'reel:'+reel.id,kind:'reel',reel});
  }
  const result:FanFeedCard[]=[];
  for(let index=0;index<Math.max(Math.ceil(creators.length/2),publicCards.length);index++){
    result.push(...creators.slice(index*2,index*2+2));
    if(publicCards[index])result.push(publicCards[index]);
  }
  const indices=new Map((input.organicOrder??[]).map((key,index)=>[key,index]));
  const ordered=indices.size?result.map((card,index)=>({card,index:indices.get(card.key)??indices.size+index})).sort((a,b)=>a.index-b.index).map(row=>row.card):result;
  return official?ordered:insertFanAdvertisements(ordered,(input.advertisements??[]).filter(ad=>allowed(ad.organization_id)));
}
