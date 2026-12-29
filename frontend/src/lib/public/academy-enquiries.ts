import { clubDay, snapshotInstant } from './fixture-clock.ts';
import { validGroupSlug } from './academy-group-urls.ts';
import { validTrialWindow, type PublishedWebsitePage } from './website-pages.ts';
import type { PublicGroup, PublicSite } from './types';
import type { components } from '../api/schema';

const academy='lefteria_fc_academy';
export type FamilyQuote=components['schemas']['AcademyRegistrationQuote'];
export type TrialSchedule={
  status:'open'|'upcoming'|'closed'|'information'|'unknown';
  start?:string;
  end?:string;
};
export type GroupRequest={
  slug:string;
  intent:'trial'|'information';
  details:string;
  closed:boolean;
};

export function trialSchedule(site:PublicSite|null, pages:readonly PublishedWebsitePage[]|null):TrialSchedule {
  if(site?.organization_id!==academy || !pages)return {status:'unknown'};
  const records=pages.filter(row=>row.organization_id===academy && row.slug==='canonical-academy-sections');
  if(records.length>1)return {status:'unknown'};
  const period=records[0]?.page.native_sections?.trial_window;
  if(!period)return {status:'information'};
  const instant=site.generated_at && site.time_zone
    ? snapshotInstant({generated_at:site.generated_at,time_zone:site.time_zone}) : null;
  const day=instant===null?null:clubDay(instant);
  if(!day || !validTrialWindow(period))return {status:'unknown'};
  const {starts_on:start,ends_on:end}=period;
  return {status:day<start?'upcoming':day>end?'closed':'open',start,end};
}

export function groupEnquiryHref(group:PublicGroup, schedule:TrialSchedule, app=false) {
  if(group.organization_id!==academy || !validGroupSlug(group.public_slug) || group.public_slug===group.id)return null;
  const params=new URLSearchParams();
  if(app)params.set('tab','contact');
  params.set('organization_id',academy);
  params.set('topic','academy');
  params.set('group',group.public_slug);
  params.set('intent',schedule.status==='open'?'trial':'information');
  return (app?'/app?':'/contact?')+params+(app?'':'#contact-compose');
}

export function groupSelector(params:URLSearchParams, app:boolean) {
  const keys=['organization_id','group','topic','intent',...(app?['tab']:[])];
  if([...params.keys()].some(key=>!keys.includes(key)) || keys.some(key=>params.getAll(key).length>1) ||
      (app && params.get('tab')!=='contact') || params.get('organization_id')!==academy ||
      (params.has('topic') && params.get('topic')!=='academy'))return null;
  const slug=params.get('group');
  const intent=params.get('intent')??'information';
  if(!validGroupSlug(slug) || (intent!=='trial' && intent!=='information'))return null;
  return {slug,intent} as const;
}

// Only the current public identity can be submitted. Aliases can lead a
// visitor to it, but temporary slugs and private group ids are never inputs.
export function groupRequest(params:URLSearchParams,site:PublicSite|null,schedule:TrialSchedule,app=false):GroupRequest|null {
  const selection=groupSelector(params,app);
  if(!selection || site?.organization_id!==academy || !Array.isArray(site.academy_groups))return null;
  const groups=site.academy_groups.filter(group=>group.organization_id===academy);
  const {slug,intent}=selection;
  if(groups.some(group=>group.id===slug))return null;
  const owners=(value:string)=>groups.filter(group=>group.public_slug===value || group.public_slug_aliases?.includes(value));
  const matches=owners(slug);
  const group=matches[0];
  const canonical=group?.public_slug;
  if(matches.length!==1 || !validGroupSlug(canonical) || owners(canonical).length!==1 ||
      groups.some(row=>row.id===canonical) || !group.name?.trim())return null;
  const details=[group.name,group.age_range,group.season,group.city,group.location_name]
    .map(field=>field?.trim()).filter(Boolean).join(' · ');
  if(groupLabel(details,canonical,'information').length>640 || /[\p{Cc}]/u.test(details))return null;
  return {slug:canonical,intent,details,closed:intent==='trial' && schedule.status!=='open'};
}

export function groupLabel(details:string,slug:string,intent:GroupRequest['intent']){
  return (intent==='trial'?'Δοκιμαστικά':'Πληροφορίες τμήματος')+' — '+details+' (/academy/'+slug+')';
}
