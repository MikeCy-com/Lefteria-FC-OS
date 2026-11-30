import type { PublicSections } from '../public/sections-types.ts';

type Owner='lefteria_fc'|'lefteria_fc_academy';
type Player=PublicSections['players'][number];
type Photo=PublicSections['gallery'][number];
const record=(x:unknown):x is Record<string,unknown>=>x!==null&&typeof x==='object'&&!Array.isArray(x);
const text=(x:unknown):x is string=>typeof x==='string'&&x.trim().length>0;
const nullableText=(x:unknown)=>x===null||text(x);
const statKeys=['appearances','goals','assists','minutes_played','yellow_cards','red_cards'] as const;
export function publishedStat(value:unknown):number|null{
  const n=typeof value==='number'?value:typeof value==='string'&&/^\d+$/.test(value)?Number(value):NaN;
  return Number.isSafeInteger(n)&&n>=0?n:null;
}
export function scopedGroupInsights(raw:unknown,owner:Owner,groupId:string):{players:Player[];gallery:Photo[];matchRecord:PublishedMatchRecord|null}|null{
  if(!record(raw)||raw.organization_id!==owner||!text(groupId)||!Array.isArray(raw.players)||!Array.isArray(raw.gallery))return null;
  const players:Player[]=[],gallery:Photo[]=[];
  const playerIds=new Set<string>(),photoIds=new Set<string>();
  for(const row of raw.players){
    if(!record(row)||row.organization_id!==owner)continue;
    const belongs=owner==='lefteria_fc'
      ?row.team_id===groupId
      :Array.isArray(row.academy_group_ids)&&row.academy_group_ids.includes(groupId);
    if(!belongs)continue;
    if(!text(row.id)||!text(row.name)||playerIds.has(row.id))return null;
    if(row.statistics!==null&&(!record(row.statistics)||!statKeys.every(k=>Object.hasOwn(row.statistics as object,k))))return null;
    playerIds.add(row.id);players.push(row as unknown as Player);
  }
  for(const row of raw.gallery){
    if(!record(row)||row.organization_id!==owner)continue;
    // Do not infer a group from a caption, a player photo or an unassigned import.
    if(owner==='lefteria_fc'?(row.team_id!==groupId||row.academy_group_id!==null)
      :(row.academy_group_id!==groupId||row.team_id!==null))continue;
    if(!text(row.id)||!text(row.title)||!text(row.image_url)||!nullableText(row.description)||photoIds.has(row.id))return null;
    if(!/^https?:\/\//i.test(row.image_url)&&!/^\/(?!\/)/.test(row.image_url))return null;
    photoIds.add(row.id);gallery.push(row as unknown as Photo);
  }
  return {players,gallery,matchRecord:summarizePublishedGroupMatches(raw,owner,groupId)};
}

export type PublishedMatchRecord={played:number;wins:number;draws:number;losses:number;goalsFor:number;goalsAgainst:number;unrecorded:number};
const completed=(value:unknown)=>typeof value==='string'&&['completed','finished','ft','final'].includes(value.trim().toLowerCase());
const clubName=(value:unknown)=>typeof value==='string'&&/(?:LEFTERIA|ΛΕΥΤΕΡΙΑ)/i.test(value.normalize('NFD').replace(/\p{M}/gu,''));
// The public projection does not expose is_home. Match the original application's
// name-based fallback only when exactly one side identifies Lefteria.
// Never assign an ambiguous match to home or away.
export function summarizePublishedGroupMatches(raw:unknown,owner:Owner,groupId:string):PublishedMatchRecord|null{
  if(!record(raw)||raw.organization_id!==owner||!text(groupId)||!Array.isArray(raw.fixtures))return null;
  const result:PublishedMatchRecord={played:0,wins:0,draws:0,losses:0,goalsFor:0,goalsAgainst:0,unrecorded:0};
  const seen=new Set<string>();
  for(const row of raw.fixtures){
    if(!record(row)||row.organization_id!==owner)continue;
    if(owner==='lefteria_fc'?(row.team_id!==groupId||row.academy_group_id!==null)
      :(row.academy_group_id!==groupId||row.team_id!==null))continue;
    if(!text(row.id)||seen.has(row.id)||!text(row.status))return null;
    seen.add(row.id);
    if(!completed(row.status))continue;
    result.played++;
    const home=clubName(row.home_team),away=clubName(row.away_team);
    const hs=publishedStat(row.home_score),as=publishedStat(row.away_score);
    if(home===away||hs===null||as===null){result.unrecorded++;continue;}
    const scored=home?hs:as,conceded=home?as:hs;
    result.goalsFor+=scored;result.goalsAgainst+=conceded;
    if(scored>conceded)result.wins++;
    else if(scored<conceded)result.losses++;
    else result.draws++;
  }
  return result;
}
