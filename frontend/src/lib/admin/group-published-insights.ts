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
export function scopedGroupInsights(raw:unknown,owner:Owner,groupId:string):{players:Player[];gallery:Photo[]}|null{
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
  return {players,gallery};
}
