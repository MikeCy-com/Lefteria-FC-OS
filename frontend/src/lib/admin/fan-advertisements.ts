import type {PublicOrganization} from '../public/types.ts';
import {fanSocialId} from '../mobile/fan-social.ts';
import {fanAdRecord,fanAdInteger,fanAdInstant,readFanAdDraft,readFanAdCreative,type FanAdDraft,type FanAdCreative} from '../mobile/fan-advertisements.ts';

export type FanAdPlacement={id:string;organization_id:PublicOrganization;revision:number;draft:FanAdDraft;published:FanAdDraft|null;
  published_revision:number|null;published_at:string|null;updated_at:string;draft_has_image:boolean;published_has_image:boolean;
  draft_creative:FanAdCreative|null;published_creative:FanAdCreative|null};
const failure=()=>Error('Η εγγραφή της διαφήμισης δεν επαληθεύτηκε.');
export const fanAdSourceKey=(source:Pick<FanAdCreative,'source_kind'|'source_id'>)=>source.source_kind+':'+source.source_id;
export function readFanAdPlacement(value:unknown,owner:PublicOrganization):FanAdPlacement{
  if(!fanAdRecord(value)||!fanSocialId(value.id)||value.organization_id!==owner||!fanAdInteger(value.revision,1,2147483647)||
    !fanAdInstant(value.updated_at)||typeof value.draft_has_image!=='boolean'||typeof value.published_has_image!=='boolean'||
    !(value.published_revision===null||fanAdInteger(value.published_revision,1,value.revision))||!(value.published_at===null||fanAdInstant(value.published_at)))throw failure();
  const draft=readFanAdDraft(value.draft),published=value.published===null?null:readFanAdDraft(value.published);
  const draft_creative=value.draft_creative===null?null:readFanAdCreative(value.draft_creative,owner);
  const published_creative=value.published_creative===null?null:readFanAdCreative(value.published_creative,owner);
  if(published===null&&(value.published_revision!==null||value.published_at!==null||value.published_has_image||published_creative!==null)||
    published!==null&&(value.published_revision===null||value.published_at===null)||
    draft_creative&&fanAdSourceKey(draft_creative)!==fanAdSourceKey(draft)||
    published_creative&&(!published||fanAdSourceKey(published_creative)!==fanAdSourceKey(published)))throw failure();
  return {id:value.id,organization_id:owner,revision:value.revision,draft,published,published_revision:value.published_revision as number|null,
    published_at:value.published_at as string|null,updated_at:value.updated_at,draft_has_image:value.draft_has_image,published_has_image:value.published_has_image,draft_creative,published_creative};
}
export function readFanAdPlacements(value:unknown,owner:PublicOrganization):FanAdPlacement[]{
  if(!fanAdRecord(value)||!Array.isArray(value.items)||value.items.length>100)throw failure();
  const items=value.items.map(row=>readFanAdPlacement(row,owner));
  if(new Set(items.map(row=>row.id)).size!==items.length)throw failure();return items;
}
export function readFanAdSources(value:unknown,owner:PublicOrganization):FanAdCreative[]{
  if(!fanAdRecord(value)||!Array.isArray(value.items)||value.items.length>600)throw failure();
  const items=value.items.map(row=>readFanAdCreative(row,owner));
  if(new Set(items.map(fanAdSourceKey)).size!==items.length)throw failure();return items;
}
export function fanAdStatus(item:FanAdPlacement,now=Date.now()):string{
  if(!item.published)return 'Ιδιωτικό πρόχειρο';
  if(!item.published_creative)return 'Η πηγή δεν είναι διαθέσιμη';
  if(Date.parse(item.published.ends_at)<=now)return 'Έληξε';
  return Date.parse(item.published.starts_at)>now?'Προγραμματισμένη':'Ενεργή';
}
