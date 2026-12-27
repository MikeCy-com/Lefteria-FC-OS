import {rosterIdentity} from '../public/public-urls';
import {resolveAcademyGroup} from '../public/academy-group-urls';
import { groupRequest, groupSelector, trialSchedule, type FamilyQuote, type TrialSchedule, type GroupRequest } from '../public/academy-enquiries';
import { readWebsitePages } from './website-pages';
import { loadAcademyQuotes } from './academy-pricing';
import { enquiryNavigation, readShopEnquiry, type EnquiryView } from '../mobile/shop-enquiry';
import { hasReference } from '../public/enquiry';
import { resolveShopEnquiry } from './shop-enquiry';
import {guestRequestedTab} from '../mobile/guest-navigation';
import {publicAppHref,isPublicAppTab,publicNewsContext,publicFixturePage,publicRetryHref,type PublicAppTab} from '../mobile/navigation';
import {loadPublicSite,loadPublicNews,loadPublicArticle,publicApi} from './public-content';
import {loadSectionPage} from './public-sections';
import { mobileFixtureDirectory, type MobileFixturePage } from '../mobile/fixture-directory';
import { snapshotInstant } from '../public/fixture-clock';
import { validRosterSlug } from '../public/public-urls';
import { lookupPublicMatch } from './public-match';
import { fanMatchEntryKind, type FanMatchEntry } from '../public/fan-match-entry';
import { verifiedPublicSite } from '../public/verified-site';
import {loadPublicShop,loadScopedMobileShop} from './public-shop';
import type {ShopOrganization,ShopTab} from '../public/shop';
import {loadPublicCatalog} from './public-catalog';
import {projectPotm} from '../public/potm';
import type {PublicSite,PublicPageData,PublicArticle,PublicNews,PublicNewsScope,PublicFixture,PublicGroup,PublicTeam,PublicClub} from '../public/types';
import type {PublicSections,SectionPlayer} from '../public/sections-types';
import type {PublicShopData} from './public-shop';
import type {CatalogCard} from './public-catalog';
import type {PotmView} from '../public/potm';

export type MobilePublicView=
 | {kind:'none'}|{kind:'unavailable';tab:PublicAppTab;retryHref:string;academyReturn?:boolean;shopReturn?:string;newsReturn?:{scope:PublicNewsScope;page:number};organization?:PublicPageData['organization'];shopRetry?:{organization:ShopOrganization|null;tab:ShopTab}|null}
 | {kind:'news';scope:PublicNewsScope;page:number;news:PublicNews}
 | {kind:'article';article:PublicArticle;scope:PublicNewsScope;listScope:PublicNewsScope;page:number}
 | {kind:'football';tab:'matches'|'fixtures'|'standings'|'team'; organization?:PublicPageData['organization']; matchSelector?:string|null;
    fixturePage?:MobileFixturePage; snapshot?:number|null; kickoffs?:Array<{id:string;kickoff_at:string|null}>; retryMatch?:string;
    selectedMatch?:PublicFixture|null;matchEntry?:FanMatchEntry|null;memberEntry?:FanMatchEntry|null;fixtures:PublicFixture[];teams:PublicTeam[];players:SectionPlayer[];
    roster?:{groups:PublicGroup[];group?:PublicGroup;squad?:PublicTeam;person?:SectionPlayer;gallery:PublicSections['gallery'];missing:boolean};standings:PublicSections['standings'];sectionsAvailable:boolean}
 | {kind:'shop';organization:ShopOrganization|null;catalog:Pick<PublicShopData,'tab'|'products'|'tickets'>}
 | {kind:'academy';schedule:TrialSchedule;quotes:FamilyQuote[]|null;groups:PublicGroup[];club:PublicClub|null}
 | {kind:'events';cards:CatalogCard[];when:'upcoming'|'past'|'all'}
 | {kind:'about'|'contact';group?:GroupRequest;enquiry?:EnquiryView;club:PublicClub|null;organization:PublicPageData['organization']}
 | {kind:'potm';result:PotmView};

async function academyOverview(url:URL){
  const [value,pages]=await Promise.all([
    loadPublicSite(url,'lefteria_fc_academy'),
    readWebsitePages('lefteria_fc_academy',{strict:true}).catch(()=>null)
  ]);
  return {site:value.available?value.site:null,schedule:trialSchedule(value.site,pages)};
}

function siteSnapshot(site: PublicSite) {
 return site.generated_at && site.time_zone
  ? snapshotInstant({generated_at:site.generated_at,time_zone:site.time_zone}) : null;
}

async function footballList(owner: PublicPageData['organization'], tab: 'fixtures'|'matches', requested: number) {
 let feed: PublicSections|null = null;
 try {
  const {response,data}=await publicApi().GET('/api/public/sections',{
   params:{query:{organization_id:owner,projection:'fixtures'}},cache:'no-store',redirect:'error'
  });
  if(response.ok && data?.organization_id===owner && Array.isArray(data.fixtures))feed=data;
 } catch { /* The public site window is a limited fallback only. */ }

 const directory=mobileFixtureDirectory(owner,feed);
 const fallback=directory.complete ? null : await footballSite(owner);
 if(!feed && !Array.isArray(fallback?.fixtures))return null;
 return directory.list(tab,requested,fallback);
}

// The app already has navigation. Avoid loading the website's masthead,
// group directory and full player/standings archive on every refresh.
async function footballSite(owner: PublicPageData['organization']) {
 try {
  const result=await publicApi().GET('/api/public/site',{params:{query:{organization_id:owner}},cache:'no-store',redirect:'error'});
  return result.response.ok ? verifiedPublicSite(result.data??null,owner) : null;
 } catch {return null;}
}

// A historical match can fall outside the current feed. Use its own lookup for
// kickoff and the verified owner's edition for server time and team identity.
async function matchContext(fixture: PublicFixture) {
 const fallback = {snapshot:null,matchEntry:null,memberEntry:fanMatchEntryKind(fixture,[],true)};
 const owner=fixture.organization_id;
 if(owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy')return fallback;
 const site=await footballSite(owner);
 if (!site) return fallback;
 const snapshot=siteSnapshot(site);
 if (!fallback.memberEntry || !Array.isArray(site.teams)) return {...fallback,snapshot};
 return {snapshot,matchEntry:fanMatchEntryKind(fixture,site.teams),memberEntry:fanMatchEntryKind(fixture,site.teams,true)};
}

export async function loadFanMatchEntries(fixture: PublicFixture) {
 if(!fanMatchEntryKind(fixture,[],true))return {matchEntry:null,memberEntry:null};
 const {matchEntry,memberEntry}=await matchContext(fixture);
 return {matchEntry,memberEntry};
}

/** Server uses only existing public API projections and never forwards
 * mobile bearer, cookies, or caller-controlled upstream URLs. */
export async function loadMobilePublicContent(url:URL):Promise<MobilePublicView>{
 const tab=guestRequestedTab(url);
 if(!isPublicAppTab(tab))return {kind:'none'};
 const owner=url.searchParams.get('organization_id');
 const scoped=tab==='team'||tab==='contact'||tab==='about'||tab==='news';
 const academy=scoped&&owner==='lefteria_fc_academy'&&
   url.searchParams.getAll('organization_id').length===1;
 const unavailable:MobilePublicView={kind:'unavailable',tab,retryHref:publicRetryHref(tab,url.searchParams),
   ...(academy?{organization:'lefteria_fc_academy' as const}:{})};
 if(tab==='contact' && (url.searchParams.has('group') || url.searchParams.has('intent'))){
   const wanted=groupSelector(url.searchParams,true);
   const missing={...unavailable,academyReturn:true,retryHref:wanted?'/app?'+url.searchParams:publicAppHref('academy')};
   if(!wanted)return missing;
   try{
    const {site,schedule}=await academyOverview(url);
    const group=groupRequest(url.searchParams,site,schedule,true);
    if(!site || !group)return missing;
    return {kind:'contact',organization:'lefteria_fc_academy',club:site.club,group};
   }catch{return missing;}
 }
 if(tab==='contact' && hasReference(url.searchParams)){
   const item=readShopEnquiry(url.searchParams);
   if(!item)return {...unavailable,shopReturn:publicAppHref('shop'),retryHref:publicAppHref('shop')};
   const {href,backHref}=enquiryNavigation(item);
   const missing={...unavailable,organization:item.organization,shopReturn:backHref,retryHref:href};
   try{
    const [value,enquiry]=await Promise.all([loadPublicSite(url,item.organization),resolveShopEnquiry(item,url)]);
    if(!value.available || !value.site || !enquiry)return missing;
    return {kind:'contact',organization:item.organization,club:value.site.club,enquiry};
   }catch{return missing;}
 }
 if(scoped && (url.searchParams.getAll('organization_id').length>1 ||
    owner!==null && owner!=='lefteria_fc' && owner!=='lefteria_fc_academy')) return unavailable;
 const request=new URL('/',url.origin);
 if(owner==='lefteria_fc'||owner==='lefteria_fc_academy')request.searchParams.set('organization_id',owner);
 try{
  if(tab==='news'){
   if(url.searchParams.getAll('article').length>1)return unavailable;
   const {page,list_scope}=publicNewsContext(url.searchParams);
   const article=url.searchParams.get('article');
   if(article){
    if(article.length>210)return unavailable;
    unavailable.newsReturn={scope:list_scope==='all'?null:owner==='lefteria_fc'||owner==='lefteria_fc_academy'?owner:null,page:Number(page??1)};
    const value=await loadPublicArticle(request,article);
    if(!value.articleAvailable||!value.article||value.newsScope&&value.article.organization_id!==value.newsScope)return unavailable;
    return {kind:'article',article:value.article,scope:value.newsScope,
      listScope:list_scope==='all'?null:value.newsScope,page:Number(page??1)};
   }
   if(page)request.searchParams.set('page',page);
   const value=await loadPublicNews(request);
   if(!value.newsAvailable||!value.news||!Array.isArray(value.news.items))return unavailable;
   if(!value.news.items.every(item=>item&&
     (item.organization_id==='lefteria_fc'||item.organization_id==='lefteria_fc_academy')&&
     (!value.newsScope||item.organization_id===value.newsScope)))return unavailable;
   return {kind:'news',scope:value.newsScope,page:value.page,news:value.news};
  }
  if(tab==='matches'||tab==='fixtures'||tab==='standings'||tab==='team'){
   const selectors=url.searchParams.getAll('match');
   const legacyPath=/^\/app\/match\/([^/]+)$/.exec(url.pathname);
   if(tab==='matches' && (selectors.length || legacyPath)){
    let selected=selectors.length===1 && !legacyPath ? selectors[0] : null;
    if(!selectors.length && legacyPath){
      try { selected=decodeURIComponent(legacyPath[1]); }
      catch { /* malformed escapes do not initiate a request */ }
    }
    const validOwner=url.searchParams.getAll('organization_id').length<=1 &&
      (owner===null||owner==='lefteria_fc'||owner==='lefteria_fc_academy');
    const lookup=selected && validOwner ? await lookupPublicMatch(selected).catch(()=>null) : null;
    const selectedMatch=lookup && (owner===null || owner===lookup.fixture.organization_id) ? lookup.fixture : null;
    const context=selectedMatch ? await matchContext(selectedMatch) : {};
    const organization=validOwner && (owner==='lefteria_fc_academy'||owner==='lefteria_fc')?owner:undefined;
    return {kind:'football',tab,organization,matchSelector:selected??'',selectedMatch,...context,
     kickoffs:selectedMatch?[{id:selectedMatch.id,kickoff_at:lookup?.kickoffAt??null}]:[],
     ...(!lookup && validOwner && validRosterSlug(selected)?{retryMatch:selected}:{}),
     fixtures:[],teams:[],players:[],standings:[],sectionsAvailable:false};
   }
   if(url.searchParams.getAll('organization_id').length>1 ||
      owner!==null&&owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy')return unavailable;
   if(tab==='matches'||tab==='fixtures'){
    const organization=owner??'lefteria_fc';
    const list=await footballList(organization,tab,publicFixturePage(url.searchParams));
    if(!list)return {...unavailable,organization};
    return {kind:'football',tab,organization,...list,
     teams:[],players:[],standings:[],sectionsAvailable:list.fixturePage.complete};
   }
   if(tab==='team'){
     const scope=owner==='lefteria_fc_academy'?'lefteria_fc_academy':'lefteria_fc';
     if(['player','group','squad'].some(key=>url.searchParams.getAll(key).length>1) ||
        (academy?url.searchParams.has('squad'):url.searchParams.has('group')))return unavailable;
     const value=await loadSectionPage(request,scope);
     if(!value.available||!value.site)return unavailable;
     const groups=academy?value.site.academy_groups.filter(row=>row.organization_id===scope):[];
     const teams=academy?[]:value.site.teams.filter(row=>row.organization_id===scope);
     const groupKey=url.searchParams.get('group'),teamKey=url.searchParams.get('squad');
     const group=groupKey?resolveAcademyGroup(groupKey,groups):undefined;
     const squad=teamKey?rosterIdentity('team',teams,teamKey):undefined;
     if(groupKey!==null&&!group||teamKey!==null&&!squad)return unavailable;
     const players=(value.sections?.players??[]).filter(row=>row.organization_id===scope&&
       (academy?row.team_type==='Academy'&&groups.some(item=>(!group||item.id===group.id)&&row.academy_group_ids.includes(item.id))
         : !squad||row.team_id===squad.id));
     const key=url.searchParams.get('player');
     const person=key?rosterIdentity('player',players,key):undefined;
     const gallery=person?(value.sections?.gallery??[]).filter(image=>image.organization_id===scope&&image.player_id===person.id):[];
     return {kind:'football',tab,organization:scope,fixtures:[],teams,players:key===null?players:[],standings:[],
       roster:{groups,group,squad,person,gallery,missing:key!==null&&!person},sectionsAvailable:value.sectionsAvailable};
   }
   if(owner==='lefteria_fc_academy')return unavailable;
   const value=await loadSectionPage(request,'lefteria_fc');
   if(!value.available||!value.site)return unavailable;
   return {kind:'football',tab,
    fixtures:[],
    teams:[],players:[],
    standings:(value.sections?.standings??[]).filter(row=>row.organization_id==='lefteria_fc'),
    sectionsAvailable:value.sectionsAvailable};
  }
  if(tab==='shop'){
   if(url.searchParams.getAll('organization_id').length>1 ||
      owner!==null&&owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy')return {...unavailable,shopRetry:null};
   const catalogTab:ShopTab=url.searchParams.get('catalog')==='merchandise'?'merchandise':'tickets';
   if(catalogTab==='merchandise')request.searchParams.set('tab','merchandise');
   const missing={...unavailable,shopRetry:{organization:owner,tab:catalogTab}} as const;
   try {
    if(owner!==null){
     const catalog=await loadScopedMobileShop(request,owner);
     return catalog?{kind:'shop',organization:owner,catalog}:missing;
    }
    const value=await loadPublicShop(request);
    return value.catalogAvailable?{kind:'shop',organization:null,catalog:{tab:value.tab,products:value.products,tickets:value.tickets}}:missing;
   } catch { return missing; }
  }
  if(tab==='academy'){
   const [{site,schedule},quotes]=await Promise.all([academyOverview(request),loadAcademyQuotes()]);
   return site?{kind:'academy',schedule,quotes,
    groups:site.academy_groups.filter(row=>row.organization_id==='lefteria_fc_academy'),club:site.club}:unavailable;
  }
  if(tab==='events'){
   const when=url.searchParams.get('when');
   if(when==='past'||when==='all')request.searchParams.set('when',when);
   const value=await loadPublicCatalog(request,'events');
   return value.available?{kind:'events',cards:value.cards,when:value.when}:unavailable;
  }
  if(tab==='potm'){
   const value=await loadSectionPage(request,'lefteria_fc');
   return {kind:'potm',result:projectPotm(value.sectionsAvailable?value.sections:null)};
  }
  const value=await loadPublicSite(request);
  return value.available&&value.site?{kind:tab,club:value.site.club,organization:value.organization}:unavailable;
 }catch{return unavailable;}
}
