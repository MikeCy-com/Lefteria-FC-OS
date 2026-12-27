import { groupSelector } from '../public/academy-enquiries.ts';
import { readShopEnquiry } from './shop-enquiry.ts';
import { publicAppHref, publicFixturePage } from './navigation.ts';

export type PublicMatchReturn = { tab:'fixtures'|'matches'; href:string; page:number };

// Keep deep archive pages reachable after a reload or a fresh tab. Only a
// fixed public list, organization and page can be reconstructed from a link.
export function matchArchiveReturn(detail:URL): PublicMatchReturn|null {
  const query=detail.searchParams;
  if (detail.pathname!=='/app' || query.get('tab')!=='matches' || query.getAll('tab').length!==1 ||
      query.getAll('match').length!==1 || query.getAll('organization_id').length>1 ||
      query.getAll('list_tab').length!==1) return null;
  const tab=query.get('list_tab');
  const owner=query.get('organization_id')??'lefteria_fc';
  const page=publicFixturePage(query);
  if ((tab!=='fixtures' && tab!=='matches') || page===1 ||
      (owner!=='lefteria_fc' && owner!=='lefteria_fc_academy')) return null;
  const params:Record<string,string>={page:String(page)};
  if(owner==='lefteria_fc_academy')params.organization_id=owner;
  return {tab,page,href:publicAppHref(tab,params)};
}

// One position per mounted app. No history URLs or private notification data
// are written to storage. Only currently rendered, published cards can resume.
const links = '[data-mobile-public-card]';
function cardFor(href:string) {
  const cards=Array.from(document.querySelectorAll<HTMLAnchorElement>(links));
  const exact=cards.find(card=>card.href===href);
  if(exact)return exact;
  // A date boundary can change the action while the visitor is writing.
  // Restore focus only to the same group still in the public directory.
  const detail=new URL(href);
  const target=detail.origin===location.origin && detail.pathname==='/app' && groupSelector(detail.searchParams,true);
  if(!target)return undefined;
  return cards.find(card=>card.origin===detail.origin && card.pathname==='/app' &&
    groupSelector(new URLSearchParams(card.search),true)?.slug===target.slug);
}
const selector = (url: URL) => {
  const tab=url.searchParams.get('tab');
  if(tab==='contact')return readShopEnquiry(url.searchParams)?.id??groupSelector(url.searchParams,true)?.slug??null;
  return tab==='matches' ? url.searchParams.get('match') : tab==='news' ? url.searchParams.get('article') : null;
};

// A shared link may specify the default ticket tab or order its query
// differently. Restore only the same public shop and catalogue category.
function sameList(expected:string, actual:URL) {
  if (expected===actual.href) return true;
  const before=new URL(expected);
  if (before.origin!==actual.origin) return false;
  function shopKey(url:URL) {
    const params=url.searchParams;
    if (url.pathname!=='/app' || params.get('tab')!=='shop' || params.getAll('tab').length!==1 ||
      params.getAll('catalog').length>1 || params.getAll('organization_id').length>1 ||
      [...params.keys()].some(key=>!['tab','catalog','organization_id'].includes(key))) return null;
    const owner=params.get('organization_id');
    const tab=params.get('catalog')??'tickets';
    if ((owner!==null && owner!=='lefteria_fc' && owner!=='lefteria_fc_academy') ||
        (tab!=='tickets' && tab!=='merchandise'))return null;
    return (owner??'all')+'-'+tab;
  }
  const shop=shopKey(before);
  return shop!==null && shop===shopKey(actual);
}

export function publicCardReturn() {
  let origin: { list:string; detail:string; top:number; scope:string } | undefined;
  let frame:number|undefined;
  return {
    leave(from:URL, to:URL, scope:string) {
      if(frame!==undefined)cancelAnimationFrame(frame);
      const card=selector(to) && cardFor(to.href);
      if(card)origin={list:from.href,detail:to.href,top:card.getBoundingClientRect().top,scope};
      else if(origin && (origin.detail!==from.href || !sameList(origin.list,to) || origin.scope!==scope))origin=undefined;
    },
    matchList(detail:URL, scope:string): PublicMatchReturn|null {
      if (!origin || origin.detail!==detail.href || origin.scope!==scope ||
          detail.searchParams.get('tab')!=='matches' || !detail.searchParams.has('match')) return null;
      const list=new URL(origin.list);
      const query=list.searchParams;
      const tab=query.get('tab');
      const owner=query.get('organization_id')??'lefteria_fc';
      const page=publicFixturePage(query);
      // Never replay unrelated app parameters or a return URL from the caller.
      if (list.origin!==detail.origin || list.pathname!=='/app' || list.hash ||
          (tab!=='fixtures' && tab!=='matches') || query.getAll('tab').length!==1 ||
          query.getAll('organization_id').length>1 || (owner!=='lefteria_fc' && owner!=='lefteria_fc_academy') ||
          owner!==(detail.searchParams.get('organization_id')??'lefteria_fc') ||
          query.getAll('page').length>1 || (query.has('page') && query.get('page')!==String(page)) ||
          [...query.keys()].some(key=>!['tab','page','organization_id'].includes(key))) return null;
      return {tab, page, href:list.pathname+list.search};
    },
    arrive(from:URL,to:URL,scope:string) {
      if(!origin || origin.detail!==from.href || !sameList(origin.list,to) || origin.scope!==scope)return;
      const {detail,top}=origin;
      origin=undefined;
      // Let the shell padding and browser scroll anchoring settle after a tab change.
      frame=requestAnimationFrame(()=>{ frame=requestAnimationFrame(()=>{
        frame=undefined;
        const card=cardFor(detail);
        if(!card || location.href!==to.href)return;
        card.focus({preventScroll:true});
        const bounds=card.getBoundingClientRect();
        // Re-anchor to the card even when a new story has changed its row.
        if(top>=0 && top<innerHeight-60)window.scrollBy({top:bounds.top-top,behavior:'instant'});
        else card.scrollIntoView({block:'center',behavior:'instant'});
      }); });
    },
    clear(){
      origin=undefined;
      if(frame!==undefined)cancelAnimationFrame(frame);
      frame=undefined;
    }
  };
}
