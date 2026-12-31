import {BOARD_SLUG} from '../playerx/board-settings.ts';
import { clubDay, snapshotInstant, validMatchDate } from './fixture-clock.ts';
import { contactLink } from './content.ts';
import type { PublicNavigationItem, PublicMenuLink } from './navigation';
import type { PublicOrganization } from './types';

// Only curated responsive layout tokens are persisted; arbitrary CSS is forbidden.
export type WebsiteBlockLayout = {
  width: 'full'|'half'|'third';
  min_height: 0|120|240|360|480;
  margin_top: 0|8|16|24|32|48|64;
  margin_bottom: 0|8|16|24|32|48|64;
};
export type WebsitePageLayout = {
  // Every property is an independent override. An unset/null field inherits
  // the corresponding organization-specific published global setting.
  max_width?: 95|960|1120|1280|1440|1920|2560|null;
  gap?: 8|16|24|32|48|null;
  side_padding?: 12|16|24|32|48|null;
  margin_top?: 0|8|12|16|24|32|48|64|80|null;
  margin_bottom?: 0|8|12|16|24|32|48|64|80|null;
};
export type NativeSectionPlacement = { id: string; enabled: boolean };
export type PublicCreative = {audience:'all_ages';key:string};
export type SponsorWindow = {starts_on:string;ends_on:string;sponsor:PublicCreative};
export type ShopWindow = { starts_on: string; ends_on: string; artwork: 'sideline' | 'catalog' | 'product'; product?: PublicCreative|null };
const approvedCreative = (item:PublicCreative|null|undefined) =>
  item?.audience==='all_ages' && typeof item.key==='string' && /^[a-f0-9]{64}$/.test(item.key);
export function validSponsorWindow(window:SponsorWindow) {
  return validMatchDate(window.starts_on) && validMatchDate(window.ends_on) &&
    window.starts_on<=window.ends_on && approvedCreative(window.sponsor);
}
export type MatchReportLink = {fixture_slug:string;article_slug:string};
export function validReportLink(link:MatchReportLink): boolean {
  return [link?.fixture_slug,link?.article_slug].every(item=>typeof item==='string' && item.length<=80 && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(item));
}
export type TrialWindow = {starts_on:string;ends_on:string};
export function validTrialWindow(window:TrialWindow) {
  return typeof window.starts_on==='string' && typeof window.ends_on==='string' &&
    validMatchDate(window.starts_on) && validMatchDate(window.ends_on) &&
    window.starts_on>'0001-01-01' && window.starts_on<=window.ends_on;
}
export type NativeSectionLayout = { trial_window?:TrialWindow|null; sponsor_window?:SponsorWindow|null; match_report?:MatchReportLink|null; version: 1; placements: NativeSectionPlacement[]; shop_window?: ShopWindow | null };
export function validShopWindow(window: ShopWindow): boolean {
  return validMatchDate(window.starts_on) && validMatchDate(window.ends_on) &&
    window.starts_on <= window.ends_on && (window.artwork === 'product'
      ? approvedCreative(window.product) : window.product == null && ['sideline','catalog'].includes(window.artwork));
}
export function shopPlacement(window: ShopWindow | null | undefined, site: { time_zone?: string|null; generated_at?: string|null } | null) {
  if (window == null) return 'sideline';
  const instant = site?.generated_at && site.time_zone
    ? snapshotInstant({ generated_at:site.generated_at, time_zone:site.time_zone }) : null;
  const today = instant === null ? null : clubDay(instant);
  return today && validShopWindow(window) && today >= window.starts_on && today <= window.ends_on ? window.artwork : null;
}
export type WebsiteBlock = { type: 'heading'|'paragraph'|'image'|'button'; text: string; url: string|null; level?: 2|3|4|5|6|null; layout?: WebsiteBlockLayout|null };
export function validHeadingLevel(block:WebsiteBlock):boolean {
  return block.type==='heading' ? (block.level==null || [2,3,4,5,6].includes(block.level)) : block.level==null;
}
export type WebsitePageContent = {
  title: string; summary: string; seo_title: string; seo_description: string;
  menu_parent: 'hidden'|'root'|'club'|'team'|'academy'|'matches'|'news'|'events'|'shop'|'contact';
  menu_order: number; blocks: WebsiteBlock[]; layout?: WebsitePageLayout|null;
  native_sections?: NativeSectionLayout|null;
  hero_window?: {starts_on:string;ends_on:string;phone_x:number;phone_y:number}|null;
};
export const DEFAULT_BLOCK_LAYOUT:WebsiteBlockLayout={width:'full',min_height:0,margin_top:0,margin_bottom:0};
export const DEFAULT_PAGE_LAYOUT:Required<WebsitePageLayout>={max_width:1280,gap:24,side_padding:16,margin_top:0,margin_bottom:0};
export const PAGE_LAYOUT_CHOICES={
  max_width:[960,1120,1280,1440,1920,2560,95],
  gap:[8,16,24,32,48],
  side_padding:[12,16,24,32,48],
  margin_top:[0,8,12,16,24,32,48,64,80],
  margin_bottom:[0,8,12,16,24,32,48,64,80]
} as const;
const VALID_WIDTHS=['full','half','third'];
const VALID_HEIGHTS=[0,120,240,360,480];
const VALID_MARGINS=[0,8,16,24,32,48,64];
export function validBlockLayout(value:WebsiteBlockLayout|null|undefined):boolean {
  return value == null || (VALID_WIDTHS.includes(value.width) &&
    VALID_HEIGHTS.includes(value.min_height) && VALID_MARGINS.includes(value.margin_top) &&
    VALID_MARGINS.includes(value.margin_bottom));
}
export function validPageLayout(value:WebsitePageLayout|null|undefined):boolean {
  if(value == null)return true;
  if(typeof value!=='object'||Array.isArray(value))return false;
  const keys=Object.keys(PAGE_LAYOUT_CHOICES) as (keyof typeof PAGE_LAYOUT_CHOICES)[];
  return Object.entries(value).every(([key,setting])=>
    keys.includes(key as keyof typeof PAGE_LAYOUT_CHOICES) &&
    (setting==null || (typeof setting==='number' &&
      (PAGE_LAYOUT_CHOICES[key as keyof typeof PAGE_LAYOUT_CHOICES] as readonly number[]).includes(setting))));
}
/** Merge global defaults with this page's explicit values. Existing full
 * saved layouts retain all of their fields; null and absent fields inherit. */
export function resolveWebsitePageLayout(
  overrides:WebsitePageLayout|null|undefined,global:WebsitePageLayout|null|undefined=undefined
):Required<WebsitePageLayout> {
  const result={...DEFAULT_PAGE_LAYOUT};
  for(const source of [global,overrides]){
    if(!validPageLayout(source)||!source)continue;
    for(const key of Object.keys(PAGE_LAYOUT_CHOICES) as (keyof typeof PAGE_LAYOUT_CHOICES)[])
      if(source[key]!=null)(result as Record<string,number>)[key]=source[key] as number;
  }
  return result;
}
export type WebsitePageRecord = {
  organization_id: PublicOrganization; slug: string; version: number;
  draft: WebsitePageContent; published: WebsitePageContent|null;
  published_at: string|null; updated_at: string;
  previous_placements?: NativeSectionPlacement[]|null;
  previous_layout_at?: string|null;
};
export type PublishedWebsitePage = {
  organization_id: PublicOrganization; slug: string;
  page: WebsitePageContent; published_at: string;
};
export type WebsiteNavigationData = Record<PublicOrganization, PublishedWebsitePage[]>;

// Native homepage regions are published snapshots, not standalone public pages.
export const HOMEPAGE_HERO_SLUGS = {
  lefteria_fc: 'homepage-hero-first-team',
  lefteria_fc_academy: 'homepage-hero-academy'
} as const satisfies Record<PublicOrganization, string>;
// Shared CMS menu policy. Used by the admin selector and by the public
// menu projection, which must reject legacy or malformed owner placements.
export function websiteMenuParentAllowed(organization: PublicOrganization, parent: WebsitePageContent['menu_parent']): boolean {
  return organization === 'lefteria_fc_academy' ? parent !== 'team' && parent !== 'matches' : parent !== 'academy';
}
export const isHomeHeroSlug = (slug: string) =>
  slug === HOMEPAGE_HERO_SLUGS.lefteria_fc || slug === HOMEPAGE_HERO_SLUGS.lefteria_fc_academy;
export const HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG = 'homepage-academy-spotlight' as const;
export const CANONICAL_ABOUT_INTRO_SLUG = 'canonical-about-intro' as const;
export const CANONICAL_CONTACT_LEAD_SLUG = 'canonical-contact-lead' as const;
export const CANONICAL_ABOUT_HISTORY_SLUG = 'canonical-about-history' as const;
export const CANONICAL_ACADEMY_INTRO_SLUG = 'canonical-academy-intro' as const;
export const CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG = 'canonical-academy-philosophy-lead' as const;
export const CANONICAL_ACADEMY_GROUPS_LEAD_SLUG = 'canonical-academy-groups-lead' as const;
export const CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG = 'canonical-academy-registration-lead' as const;
export const CANONICAL_SHOP_LEAD_SLUG = 'canonical-shop-lead' as const;
export const CANONICAL_GLOBAL_DESIGN_SLUG = 'canonical-global-design' as const;
export const CANONICAL_NAVIGATION_DESIGN_SLUG = 'canonical-navigation-design' as const;
export const NATIVE_EDITORIAL_REGIONS = {
  'canonical-home-sections':'lefteria_fc',
  'canonical-team-overview-sections':'lefteria_fc',
  'canonical-team-roster-sections':'lefteria_fc',
  'canonical-team-staff-sections':'lefteria_fc',
  'canonical-team-schedule-sections':'lefteria_fc',
  'canonical-team-results-sections':'lefteria_fc',
  'canonical-team-statistics-sections':'lefteria_fc',
  'canonical-team-gallery-sections':'lefteria_fc',
  'canonical-team-venues-sections':'lefteria_fc',
  'canonical-team-standings-sections':'lefteria_fc',
  'canonical-academy-sections':'lefteria_fc_academy',
  'canonical-academy-groups-sections':'lefteria_fc_academy',
  'canonical-academy-philosophy-sections':'lefteria_fc_academy',
  'canonical-academy-registration-sections':'lefteria_fc_academy',
  'canonical-join-sections':'lefteria_fc_academy',
  'canonical-trials-sections':'lefteria_fc',
  'canonical-shop-sections':'lefteria_fc',
  'canonical-player-of-the-month-sections':'lefteria_fc',
  'canonical-about-sections':'both',
  'canonical-contact-sections':'both',
  'canonical-news-sections':'both',
  'canonical-sponsors-sections':'both',
  'canonical-events-sections':'both',
  'canonical-partners-sections':'both',
  'canonical-seasons-sections':'both',
  'canonical-polls-sections':'both'
} as const;
export type NativeEditorialRegion = keyof typeof NATIVE_EDITORIAL_REGIONS;
export const NATIVE_EDITORIAL_LABELS: Record<NativeEditorialRegion, string> = {
  'canonical-home-sections': 'Αρχική',
  'canonical-team-overview-sections': 'Πρώτη ομάδα · Επισκόπηση',
  'canonical-team-roster-sections': 'Πρώτη ομάδα · Ρόστερ',
  'canonical-team-staff-sections': 'Πρώτη ομάδα · Επιτελείο',
  'canonical-team-schedule-sections': 'Πρώτη ομάδα · Πρόγραμμα',
  'canonical-team-results-sections': 'Πρώτη ομάδα · Αποτελέσματα',
  'canonical-team-statistics-sections': 'Πρώτη ομάδα · Στατιστικά',
  'canonical-team-gallery-sections': 'Πρώτη ομάδα · Φωτογραφίες',
  'canonical-team-venues-sections': 'Πρώτη ομάδα · Γήπεδα',
  'canonical-team-standings-sections': 'Πρώτη ομάδα · Βαθμολογία',
  'canonical-academy-sections': 'Ακαδημία · Επισκόπηση',
  'canonical-academy-groups-sections': 'Ακαδημία · Ηλικιακά τμήματα',
  'canonical-academy-philosophy-sections': 'Ακαδημία · Φιλοσοφία',
  'canonical-academy-registration-sections': 'Ακαδημία · Εγγραφές',
  'canonical-join-sections': 'Γίνε μέλος',
  'canonical-trials-sections': 'Δοκιμαστικά πρώτης ομάδας',
  'canonical-shop-sections': 'Κατάστημα',
  'canonical-player-of-the-month-sections': 'Παίκτης του μήνα',
  'canonical-about-sections': 'Ο σύλλογος',
  'canonical-contact-sections': 'Επικοινωνία',
  'canonical-news-sections': 'Νέα',
  'canonical-sponsors-sections': 'Χορηγοί',
  'canonical-events-sections': 'Εκδηλώσεις',
  'canonical-partners-sections': 'Συνεργάτες',
  'canonical-seasons-sections': 'Παλαιότερες σεζόν',
  'canonical-polls-sections': 'Δημοσκοπήσεις'
};
export const NATIVE_EDITORIAL_PATHS: Record<NativeEditorialRegion, string> = {
  'canonical-home-sections': '/',
  'canonical-team-overview-sections': '/team',
  'canonical-team-roster-sections': '/team?tab=roster',
  'canonical-team-staff-sections': '/team?tab=staff',
  'canonical-team-schedule-sections': '/team?tab=schedule',
  'canonical-team-results-sections': '/team?tab=results',
  'canonical-team-statistics-sections': '/team?tab=statistics',
  'canonical-team-gallery-sections': '/team?tab=gallery',
  'canonical-team-venues-sections': '/team?tab=venues',
  'canonical-team-standings-sections': '/team/standings',
  'canonical-academy-sections': '/academy',
  'canonical-academy-groups-sections': '/academy/groups',
  'canonical-academy-philosophy-sections': '/academy/philosophy',
  'canonical-academy-registration-sections': '/academy/registration',
  'canonical-join-sections': '/join',
  'canonical-trials-sections': '/trials',
  'canonical-shop-sections': '/shop',
  'canonical-player-of-the-month-sections': '/vote',
  'canonical-about-sections': '/about',
  'canonical-contact-sections': '/contact',
  'canonical-news-sections': '/news',
  'canonical-sponsors-sections': '/sponsors',
  'canonical-events-sections': '/events',
  'canonical-partners-sections': '/partners',
  'canonical-seasons-sections': '/seasons',
  'canonical-polls-sections': '/polls'
};

/** Allowlisted native feature modules. IDs are stable editor contract values;
 * labels are presentation only. The required module keeps the page's primary
 * workflow/data visible while all other modules may be reordered or hidden. */
export type NativeSectionDefinition = { id:string; label:string; required:boolean; movable?:boolean };
const editorial:NativeSectionDefinition={id:'editorial',label:'Περιεχόμενο σελίδας',required:false};
// A workflow can move as one unit. The controls inside it are never individually
// configurable. Existing homepage and team anchors keep their fixed positions.
function workflow(id:string,label:string):NativeSectionDefinition {
  return {id,label,required:true,movable:true};
}
const homeSectionDefinitions:NativeSectionDefinition[] = [
  {id:'hero',label:'Κεντρικό hero και επόμενος αγώνας',required:true},
  {id:'news',label:'Νέα συλλόγου',required:false},
  {id:'match-center',label:'Κέντρο αγώνων',required:false},
  {id:'standings',label:'Βαθμολογία',required:false},
  {id:'destinations',label:'Γρήγορες επιλογές συλλόγου',required:false},
  {id:'editorial',label:'Περιεχόμενο αρχικής σελίδας',required:false},
  {id:'birthdays',label:'Γενέθλια παικτών',required:false},
  {id:'player-of-the-month',label:'Παίκτης του μήνα',required:false},
  {id:'academy-spotlight',label:'Ακαδημία',required:false},
  {id:'sideline-promo',label:'Καμπάνια Sideline',required:false},
  {id:'reviews',label:'Ιστορίες φιλάθλων',required:false},
  {id:'sponsors',label:'Χορηγοί',required:false}
];
const teamSectionDefinitions:NativeSectionDefinition[] = [
  {id:'editorial',label:'Περιεχόμενο ενότητας',required:false},
  {id:'team-content',label:'Περιεχόμενο και λειτουργίες ομάδας',required:true},
  {id:'sponsors',label:'Χορηγοί πρώτης ομάδας',required:false}
];
export const NATIVE_SECTION_CATALOG:Partial<Record<NativeEditorialRegion,NativeSectionDefinition[]>> = {
  'canonical-home-sections':homeSectionDefinitions,
  'canonical-academy-sections':[
    {id:'academy-stats',label:'Στατιστικά Ακαδημίας',required:false},
    workflow('academy-enquiry','Εγγραφή και αίτημα δοκιμής'),
    {id:'academy-sponsors',label:'Χορηγοί Ακαδημίας',required:false},
    {id:'academy-reviews',label:'Αξιολογήσεις',required:false},
    {id:'academy-program',label:'Πληροφορίες προγράμματος',required:false},
    workflow('academy-groups','Ηλικιακά τμήματα και τοποθεσίες'),
    {id:'academy-story',label:'Φιλοσοφία και παροχές',required:false},
    workflow('academy-fixtures','Αγώνες Ακαδημίας'),
    editorial
  ],
  'canonical-contact-sections':[workflow('contact-content','Στοιχεία και φόρμα επικοινωνίας'),editorial],
  'canonical-news-sections':[editorial,workflow('news-content','Άρθρα και σελιδοποίηση')],
  'canonical-events-sections':[workflow('events-content','Φίλτρα και εκδηλώσεις'),editorial],
  'canonical-shop-sections':[workflow('shop-content','Φίλτρα, προϊόντα και εισιτήρια'),editorial],
  'canonical-team-overview-sections':teamSectionDefinitions,
  'canonical-team-roster-sections':teamSectionDefinitions,
  'canonical-team-staff-sections':teamSectionDefinitions,
  'canonical-team-schedule-sections':teamSectionDefinitions,
  'canonical-team-results-sections':teamSectionDefinitions,
  'canonical-team-statistics-sections':teamSectionDefinitions,
  'canonical-team-gallery-sections':teamSectionDefinitions,
  'canonical-team-venues-sections':teamSectionDefinitions,
  'canonical-team-standings-sections':teamSectionDefinitions
};
export function defaultNativeSectionLayout(region:NativeEditorialRegion):NativeSectionLayout|null {
  const definitions=NATIVE_SECTION_CATALOG[region];
  return definitions ? {version:1,placements:definitions.map(section=>({id:section.id,enabled:true}))} : null;
}
function includeHomepageBirthdays(region:NativeEditorialRegion,value:NativeSectionLayout):NativeSectionLayout {
  if(region!=='canonical-home-sections'||!Array.isArray(value.placements)||
    value.placements.length!==homeSectionDefinitions.length-1||value.placements.some(item=>item?.id==='birthdays'))return value;
  const placements=[...value.placements];
  placements.splice(placements.findIndex(item=>item?.id==='standings')+1,0,{id:'birthdays',enabled:true});
  return {...value,placements};
}
export function resolveNativeSectionLayout(region:NativeEditorialRegion,value:NativeSectionLayout|null|undefined):NativeSectionLayout|null {
  const definitions=NATIVE_SECTION_CATALOG[region];
  if(!definitions)return null;
  if(!value)return defaultNativeSectionLayout(region);
  value=includeHomepageBirthdays(region,value);
  const ids=definitions.map(section=>section.id);
  if(value.version!==1||!Array.isArray(value.placements)||value.placements.length!==ids.length)return defaultNativeSectionLayout(region);
  const byId=new Map(definitions.map(section=>[section.id,section]));
  const seen=new Set<string>();
  for(const [index,item] of value.placements.entries()){
    const definition=byId.get(item?.id);
    if(!definition||seen.has(item.id)||typeof item.enabled!=='boolean'||(definition.required&&(!item.enabled||(!definition.movable&&index!==definitions.indexOf(definition)))))return defaultNativeSectionLayout(region);
    seen.add(item.id);
  }
  return value;
}
export function validNativeSectionLayout(region:NativeEditorialRegion,value:NativeSectionLayout|null|undefined):boolean {
  if(value==null)return true;
  if(value.trial_window!=null && (region!=='canonical-academy-sections'||!validTrialWindow(value.trial_window)))return false;
  if(value.sponsor_window!=null && (!['canonical-home-sections','canonical-academy-sections'].includes(region) ||
    !validSponsorWindow(value.sponsor_window)))return false;
  if(value.match_report!=null && (region!=='canonical-home-sections'||!validReportLink(value.match_report)))return false;
  if(value.shop_window != null && (region!=='canonical-home-sections'||!validShopWindow(value.shop_window)))return false;
  value=includeHomepageBirthdays(region,value);
  const definitions=NATIVE_SECTION_CATALOG[region];
  if(!definitions||value.version!==1||!Array.isArray(value.placements)||value.placements.length!==definitions.length)return false;
  const byId=new Map(definitions.map(section=>[section.id,section]));
  const seen=new Set<string>();
  for(const [index,item] of value.placements.entries()){
    const definition=byId.get(item?.id);
    if(!definition||seen.has(item.id)||typeof item.enabled!=='boolean'||(definition.required&&(!item.enabled||(!definition.movable&&index!==definitions.indexOf(definition)))))return false;
    seen.add(item.id);
  }
  return seen.size===definitions.length;
}
// Only restore order and visibility. Campaigns, links and editorial data stay in the current draft.
export function previousNativeLayout(row:WebsitePageRecord|null, owner:PublicOrganization|null, slug:string,
  draft:NativeSectionLayout|null|undefined):NativeSectionLayout|null {
  if(!owner || !row || row.organization_id!==owner || row.slug!==slug || !nativeEditorialOwnerAllowed(slug,owner) ||
    !row.previous_layout_at || !Number.isFinite(Date.parse(row.previous_layout_at)) || !Array.isArray(row.previous_placements))return null;
  const previous:NativeSectionLayout|null=row.previous_placements.length
    ? {version:1,placements:row.previous_placements} : defaultNativeSectionLayout(slug);
  if(!previous||!validNativeSectionLayout(slug,previous))return null;
  const restored=resolveNativeSectionLayout(slug,previous);
  return restored ? {...draft,version:1,placements:restored.placements.map(({id,enabled})=>({id,enabled}))} : null;
}
export function nativeEditorialOwnerAllowed(slug:string, org:PublicOrganization):slug is NativeEditorialRegion {
  return Object.prototype.hasOwnProperty.call(NATIVE_EDITORIAL_REGIONS,slug) &&
    (NATIVE_EDITORIAL_REGIONS[slug as NativeEditorialRegion]==='both' ||
     NATIVE_EDITORIAL_REGIONS[slug as NativeEditorialRegion]===org);
}
export function nativeEditorialPublicPath(region: NativeEditorialRegion, owner: PublicOrganization): string | null {
  if (!nativeEditorialOwnerAllowed(region, owner)) return null;
  const path = NATIVE_EDITORIAL_PATHS[region];
  if (NATIVE_EDITORIAL_REGIONS[region] !== 'both') return path;
  const academy = owner === 'lefteria_fc_academy';
  if (path === '/sponsors') return path + (academy ? '/academy' : '/first-team');
  if (path === '/events' || path === '/partners' || path === '/seasons')
    return path + '?scope=' + (academy ? 'academy' : 'first_team');
  if (path === '/news') return path + '?organization_id=' + owner;
  return academy ? path + '?organization_id=lefteria_fc_academy' : path;
}

export const isAcademySpotlightSlug = (slug: string) => slug === HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG;
// Native slots are not routable standalone CMS pages, even if a legacy
// record has an incompatible menu assignment.
export const isHomepageEditorialSlug = (slug: string) =>
  slug === BOARD_SLUG ||
  isHomeHeroSlug(slug) || isAcademySpotlightSlug(slug) || slug === CANONICAL_ABOUT_INTRO_SLUG || slug === CANONICAL_CONTACT_LEAD_SLUG ||
  slug === CANONICAL_ABOUT_HISTORY_SLUG ||
  slug === CANONICAL_ACADEMY_INTRO_SLUG || slug === CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG ||
  slug === CANONICAL_ACADEMY_GROUPS_LEAD_SLUG ||
  slug === CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG || slug === CANONICAL_SHOP_LEAD_SLUG || slug === CANONICAL_GLOBAL_DESIGN_SLUG || slug === CANONICAL_NAVIGATION_DESIGN_SLUG ||
  Object.prototype.hasOwnProperty.call(NATIVE_EDITORIAL_REGIONS,slug);

export function websitePageParentLink(
  organization: PublicOrganization, parent: WebsitePageContent['menu_parent']
): {href: string; label: string} {
  const isAcademy = organization === 'lefteria_fc_academy';
  // About and Contact accept organization_id; Events accepts scope instead.
  // The current Shop is a shared first-team surface and must not pretend
  // that an ignored organization_id parameter filters its catalog.
  // Shared public routes support an explicit organization_id. Preserve the
  // Academy context rather than silently falling back to the First Team.
  const shared = (path: string) => isAcademy ? path + '?organization_id=lefteria_fc_academy' : path;
  // Only a published page may reach this component. Return to the native,
  // contextually correct public hub—not to an admin editor or a sibling org.
  switch (parent) {
    case 'club': return {href:shared('/about'),label:'Ο ΣΥΛΛΟΓΟΣ'};
    case 'team': return {href:'/team',label:'ΠΡΩΤΗ ΟΜΑΔΑ'};
    case 'academy': return {href:'/academy',label:'ΑΚΑΔΗΜΙΑ'};
    case 'matches': return {href:'/team?tab=results',label:'ΑΓΩΝΕΣ'};
    case 'news': return {href:isAcademy ? '/news?organization_id=lefteria_fc_academy' : '/news?organization_id=lefteria_fc',label:isAcademy ? 'ΝΕΑ ΑΚΑΔΗΜΙΑΣ' : 'ΝΕΑ ΠΡΩΤΗΣ ΟΜΑΔΑΣ'};
    case 'events': return {href:isAcademy ? '/events?scope=academy' : '/events?scope=first_team',label:'ΕΚΔΗΛΩΣΕΙΣ'};
    case 'shop': return {href:'/shop',label:'ΚΑΤΑΣΤΗΜΑ'};
    case 'contact': return {href:contactLink(organization),label:'ΕΠΙΚΟΙΝΩΝΙΑ'};
    case 'root':
    case 'hidden':
    default: return isAcademy
      ? {href:'/academy',label:'ΑΚΑΔΗΜΙΑ'}
      : {href:'/team',label:'ΠΡΩΤΗ ΟΜΑΔΑ'};
  }
}

export function websitePagePath(slug: string, org: PublicOrganization): string {
  return '/pages/' + encodeURIComponent(slug) +
    (org === 'lefteria_fc_academy' ? '?organization_id=lefteria_fc_academy' : '');
}
export function isPublishedWebsitePage(value: unknown, owner: PublicOrganization): value is PublishedWebsitePage {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const row = value as Partial<PublishedWebsitePage>;
  if (row.organization_id !== owner || typeof row.published_at !== 'string' ||
      !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$/.test(row.published_at) ||
      !Number.isFinite(Date.parse(row.published_at)) || typeof row.slug !== 'string' ||
      !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(row.slug) ||
      !row.page || typeof row.page !== 'object' ||
      typeof row.page.title !== 'string' || !Array.isArray(row.page.blocks) ||
      !['hidden','root','club','team','academy','matches','news','events','shop','contact'].includes(row.page.menu_parent) ||
      !Number.isSafeInteger(row.page.menu_order) || row.page.menu_order < 0 || row.page.menu_order > 1000 ||
      row.page.title.length === 0 || row.page.title.length > 180 ||
      typeof row.page.summary !== 'string' || row.page.summary.length > 500 ||
      typeof row.page.seo_title !== 'string' || row.page.seo_title.length > 180 ||
      typeof row.page.seo_description !== 'string' || row.page.seo_description.length > 300 ||
      row.page.blocks.length > 40) return false;
  if (row.page.native_sections != null) {
    if (!nativeEditorialOwnerAllowed(row.slug,owner) || !NATIVE_SECTION_CATALOG[row.slug] ||
        row.page.menu_parent !== 'hidden' || row.page.menu_order !== 0 ||
        !validNativeSectionLayout(row.slug,row.page.native_sections)) return false;
  } else if (row.page.blocks.length === 0) return false;
  return row.page.blocks.every(block => block &&
    ['heading','paragraph','image','button'].includes(block.type) &&
    typeof block.text === 'string' &&
    (block.url === null || typeof block.url === 'string') && validHeadingLevel(block));
}

/** Published menu items now navigate to their own canonical pages.
 * Legacy native anchor bookmarks remain resolvable, but no longer embed content. */
export function embeddedWebsiteSectionId(slug:string):string {
  return 'website-section-'+slug;
}
export function websiteSectionPath(
  slug:string,org:PublicOrganization,_parent:WebsitePageContent['menu_parent']
):string {
  return websitePagePath(slug,org);
}
export function embeddedWebsiteSections(
  pages:readonly PublishedWebsitePage[],org:PublicOrganization,
  pathname:string,searchParams:Pick<URLSearchParams,'get'>
):PublishedWebsitePage[] {
  const matches=(parent:WebsitePageContent['menu_parent'])=>{
    switch(parent) {
      case 'root':return pathname===(org==='lefteria_fc_academy'?'/academy':'/');
      case 'club':return pathname==='/about';
      case 'team':return pathname==='/team';
      case 'academy':return pathname==='/academy';
      case 'matches':return pathname==='/team'&&searchParams.get('tab')==='results';
      case 'news':return pathname==='/news';
      case 'events':return pathname==='/events';
      case 'shop':return pathname==='/shop';
      case 'contact':return pathname==='/contact';
      default:return false;
    }
  };
  return pages.filter(p=>isPublishedWebsitePage(p,org)&&
    !isHomepageEditorialSlug(p.slug)&&
    websiteMenuParentAllowed(org,p.page.menu_parent)&&
    matches(p.page.menu_parent)&&
    !(org==='lefteria_fc_academy'&&p.page.menu_parent==='shop')&&
    (['root','club','news','contact'].includes(p.page.menu_parent)
      ? (searchParams.get('organization_id')??'lefteria_fc')===org
      : ['events'].includes(p.page.menu_parent)
        ? (searchParams.get('scope')??'first_team')===(org==='lefteria_fc_academy'?'academy':'first_team')
        : true))
    .sort((a,b)=>a.page.menu_order-b.page.menu_order||a.slug.localeCompare(b.slug));
}

/** Resolve only existing, visible, same-organization legacy bookmarks.
 * No arbitrary redirects, hidden design configuration or foreign page lookup. */
export function legacyWebsiteAnchorDestination(
  pages:readonly PublishedWebsitePage[],org:PublicOrganization,url:Pick<URL,'hash'|'pathname'> & { searchParams: { toString(): string } }
):string|null {
  if(!url.hash.startsWith('#website-section-'))return null;
  const slug=url.hash.slice('#website-section-'.length);
  if(!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slug))return null;
  // Old Academy root URLs omitted the owner query; the Academy path itself
  // is the verified owner context in this one case.
  const scope=new URLSearchParams(url.searchParams.toString());
  if(org==='lefteria_fc_academy'&&url.pathname==='/academy'&&!scope.has('organization_id'))
    scope.set('organization_id',org);
  const match=embeddedWebsiteSections(pages,org,url.pathname,scope).find(row=>row.slug===slug);
  return match?websitePagePath(match.slug,org):null;
}

export function withWebsitePages(
  navigation: readonly PublicNavigationItem[],
  pages: readonly PublishedWebsitePage[], organization: PublicOrganization
): PublicNavigationItem[] {
  const result = navigation.filter(item=>item.id!=='matches'||websiteMenuParentAllowed(organization,'matches'))
    .map((item): PublicNavigationItem => {
      if (item.items) return {...item, items: [...item.items]};
      if (item.id === 'contact' && item.path === '/contact') return {...item, path: contactLink(organization)};
      return {...item};
    });
  for (const row of [...pages].filter(p => p.organization_id === organization &&
      isPublishedWebsitePage(p, organization) && !isHomepageEditorialSlug(p.slug) &&
      p.page.menu_parent !== 'hidden' && websiteMenuParentAllowed(organization, p.page.menu_parent))
      .sort((a,b) => a.page.menu_order-b.page.menu_order || a.slug.localeCompare(b.slug))) {
    const path = websiteSectionPath(row.slug, organization, row.page.menu_parent);
    const label = row.page.title.slice(0, 80);
    // Keep the legacy parent on the record for old native match bookmarks.
    const parent = row.page.menu_parent === 'matches' ? 'team' : row.page.menu_parent;
    if (parent === 'root') {
      result.splice(Math.min(row.page.menu_order, result.length), 0,
        {id: 'page-' + organization + '-' + row.slug, label, path, icon: 'info'});
      continue;
    }
    const index = result.findIndex(item => item.id === parent);
    if (index < 0) continue;
    const current = result[index];
    const existing: PublicMenuLink[] = current.items ? [...current.items] :
      current.path ? [[current.id + '-home', current.label, current.path]] : [];
    existing.splice(Math.min(row.page.menu_order, existing.length), 0,
      ['page-' + organization + '-' + row.slug, label, path]);
    result[index] = {id: current.id, label: current.label, icon: current.icon, items: existing};
  }
  return result;
}
