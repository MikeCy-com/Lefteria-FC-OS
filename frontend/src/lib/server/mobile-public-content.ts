import {guestRequestedTab} from '../mobile/guest-navigation';
import {isPublicAppTab,publicNewsContext,publicRetryHref,type PublicAppTab} from '../mobile/navigation';
import {loadPublicSite,loadPublicNews,loadPublicArticle,publicApi} from './public-content';
import {loadSectionPage} from './public-sections';
import { lookupPublicMatch } from './public-match';
import { fanMatchEntryKind, type FanMatchEntry } from '../public/fan-match-entry';
import { verifiedPublicSite } from '../public/verified-site';
import {loadPublicShop,loadScopedMobileShop} from './public-shop';
import type {ShopOrganization,ShopTab} from '../public/shop';
import {loadPublicCatalog} from './public-catalog';
import {projectPotm} from '../public/potm';
import type {PublicPageData,PublicArticle,PublicNews,PublicNewsScope,PublicFixture,PublicGroup,PublicTeam,PublicClub} from '../public/types';
import type {PublicSections,SectionPlayer} from '../public/sections-types';
import type {PublicShopData} from './public-shop';
import type {CatalogCard} from './public-catalog';
import type {PotmView} from '../public/potm';

export type MobilePublicView=
 | {kind:'none'}|{kind:'unavailable';tab:PublicAppTab;retryHref:string;organization?:PublicPageData['organization'];shopRetry?:{organization:ShopOrganization|null;tab:ShopTab}|null}
 | {kind:'news';scope:PublicNewsScope;page:number;news:PublicNews}
 | {kind:'article';article:PublicArticle;scope:PublicNewsScope;listScope:PublicNewsScope;page:number}
 | {kind:'football';tab:'matches'|'fixtures'|'standings'|'team'; organization?:PublicPageData['organization']; matchSelector?:string|null; selectedMatch?:PublicFixture|null;matchEntry?:FanMatchEntry|null;memberEntry?:FanMatchEntry|null;fixtures:PublicFixture[];teams:PublicTeam[];players:SectionPlayer[];standings:PublicSections['standings'];sectionsAvailable:boolean}
 | {kind:'shop';organization:ShopOrganization|null;catalog:Pick<PublicShopData,'tab'|'products'|'tickets'>}
 | {kind:'academy';groups:PublicGroup[];club:PublicClub|null}
 | {kind:'events';cards:CatalogCard[];when:'upcoming'|'past'|'all'}
 | {kind:'about'|'contact';club:PublicClub|null;organization:PublicPageData['organization']}
 | {kind:'potm';result:PotmView};

export async function loadFanMatchEntries(fixture: PublicFixture) {
 const fallback = {matchEntry:null,memberEntry:fanMatchEntryKind(fixture,[],true)};
 if (!fallback.memberEntry) return fallback;
 try {
  const result=await publicApi().GET('/api/public/site', {params:{query:{organization_id:'lefteria_fc'}},redirect:'error'});
  const site=verifiedPublicSite(result.data??null,'lefteria_fc');
  if (!result.response.ok || !Array.isArray(site?.teams)) return fallback;
  return {matchEntry:fanMatchEntryKind(fixture,site.teams),memberEntry:fanMatchEntryKind(fixture,site.teams,true)};
 } catch {return fallback;}
}

/** Server uses only existing public API projections and never forwards
 * mobile bearer, cookies, or caller-controlled upstream URLs. */
export async function loadMobilePublicContent(url:URL):Promise<MobilePublicView>{
 const tab=guestRequestedTab(url);
 if(!isPublicAppTab(tab))return {kind:'none'};
 const owner=url.searchParams.get('organization_id');
 const scoped=tab==='contact'||tab==='about'||tab==='news';
 const academy=scoped&&owner==='lefteria_fc_academy'&&
   url.searchParams.getAll('organization_id').length===1;
 const unavailable:MobilePublicView={kind:'unavailable',tab,retryHref:publicRetryHref(tab,url.searchParams),
   ...(academy?{organization:'lefteria_fc_academy' as const}:{})};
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
    let selectedMatch:PublicFixture|null=null;
    if(selected && url.searchParams.getAll('organization_id').length<=1){
      const lookup=await lookupPublicMatch(selected).catch(()=>null);
      if(lookup && (owner===null || owner===lookup.fixture.organization_id)) selectedMatch=lookup.fixture;
    }
    const entries=selectedMatch ? await loadFanMatchEntries(selectedMatch) : {};
    const organization=owner==='lefteria_fc_academy'&&url.searchParams.getAll('organization_id').length===1
      ?owner:undefined;
    return {kind:'football',tab,organization,matchSelector:selected??'',selectedMatch,...entries,fixtures:[],teams:[],players:[],standings:[],sectionsAvailable:false};
   }
   if(url.searchParams.getAll('organization_id').length>1 ||
      owner!==null&&owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy')return unavailable;
   if(owner==='lefteria_fc_academy'){
    if(tab!=='matches'&&tab!=='fixtures')return unavailable;
    const value=await loadPublicSite(request,'lefteria_fc_academy');
    if(!value.available||value.organization!==owner||value.site?.organization_id!==owner||!Array.isArray(value.site.fixtures))
      return {...unavailable,organization:owner};
    return {kind:'football',tab,organization:owner,
     fixtures:value.site.fixtures.filter(row=>row.organization_id===owner).slice(0,50),
     teams:[],players:[],standings:[],sectionsAvailable:false};
   }
   const value=await loadSectionPage(request,'lefteria_fc');
   if(!value.available||!value.site)return unavailable;
   return {kind:'football',tab,
    fixtures:value.site.fixtures.filter(row=>row.organization_id==='lefteria_fc'),
    teams:value.site.teams.filter(row=>row.organization_id==='lefteria_fc'),
    players:(value.sections?.players??[]).filter(row=>row.organization_id==='lefteria_fc'),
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
   const value=await loadPublicSite(request,'lefteria_fc_academy');
   return value.available&&value.site?{kind:'academy',groups:value.site.academy_groups.filter(row=>row.organization_id==='lefteria_fc_academy'),club:value.site.club}:unavailable;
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
