import type {components} from '../api/schema';
import type {PublicOrganization} from '../public/types.ts';
import {channels,rankFeed,readRules,type MixRules,type MixEntry,type Channel} from '../mobile/fan-feed-mix.ts';

export const labels={
  reels:'Βίντεο ομάδας',stories:'Νέα και ανακοινώσεις',photos:'Φωτογραφίες',events:'Εκδηλώσεις',
  products:'Κατάστημα',fixtures:'Αγώνες',polls:'Δημοσκοπήσεις',freshness:'Πρόσφατο περιεχόμενο',
  variety:'Εναλλαγή δημιουργών και μορφών',club_share:'Παρουσία ομάδας',ad_gap:'Ελάχιστο διάστημα'
};
export type EditorState={
  revision:number; active:number|null; publishedAt:string|null; draft:MixRules|null; published:MixRules|null; defaults:MixRules;
};
export function readEditor(value:unknown,owner:PublicOrganization):EditorState{
  const row=value as components['schemas']['FanMixStatus'];
  if(!row||row.organization_id!==owner||typeof row.revision!=='number'||!Number.isSafeInteger(row.revision)||row.revision<0||
    (row.revision===0)!==(row.draft===null)||(row.published===null)!==(row.published_revision===null)||
    (row.published_at===null)!==(row.published===null)||
    (row.published_at!==null&&!Number.isFinite(Date.parse(row.published_at)))||
    (row.published_revision!==null&&(typeof row.published_revision!=='number'||!Number.isSafeInteger(row.published_revision)||
      row.published_revision<1||row.published_revision>row.revision)))throw Error('Invalid settings');
  return {revision:row.revision,active:row.published_revision,publishedAt:row.published_at,defaults:readRules(row.defaults),
    draft:row.draft===null?null:readRules(row.draft),published:row.published===null?null:readRules(row.published)};
}
export function sameRules(a:MixRules,b:MixRules){
  return (Object.keys(a) as (keyof MixRules)[]).every(key=>a[key]===b[key]);
}

// A format-only illustration. Never pull private member posts into the operator console.
export function previewMix(owner:PublicOrganization,rules:MixRules,seed:number){
  const entries:MixEntry<Channel|'fans'>[]=[];
  const now=1000000000;
  for(let i=0;i<12;i++){
    const channel=i%3===0?'photos':'reels';
    entries.push({value:'fans',owner:'fans',key:'f'+i,author:'f'+i%4,channel,format:channel==='reels'?'video':'photo',timestamp:now-i*14400000});
    for(const type of channels){
      if((type==='fixtures'||type==='polls')&&i>0)continue;
      entries.push({value:type,owner,key:type+i,author:owner,channel:type,timestamp:now-i*21600000,
        format:type==='reels'?'video':type==='photos'?'photo':type==='products'?'shop':type==='stories'?'text':'interactive'});
    }
  }
  return rankFeed(entries,{seed,policy:{asOf:now,scopes:{lefteria_fc:rules,lefteria_fc_academy:rules}}}).slice(0,12);
}
