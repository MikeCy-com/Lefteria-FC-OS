import type { PublicTeam } from './types';
import {isPublishedWebsitePage,type PublishedWebsitePage} from './website-pages.ts';
import type {PublicOrganization} from './types.ts';
import {matchNavigationKey,navigationOwner,type PublicNavigationItem,type PublicMenuLink} from './navigation.ts';

export const NAVIGATION_DESIGN_SLUG='canonical-navigation-design' as const;
export const NAVIGATION_PARENTS=['root','club','team','academy','matches','news','events','shop','contact'] as const;
export type NavigationParent=typeof NAVIGATION_PARENTS[number];
export type NavigationEntry={id:string;label:string;path:string;parent:NavigationParent;order:number};
export const BUILTIN_CATEGORY_IDS=['home','club','team','academy','matches','news','events','shop','contact'] as const;
export type BuiltinCategoryId=typeof BUILTIN_CATEGORY_IDS[number];
export type NavigationDesign={links:NavigationEntry[];category_order?:BuiltinCategoryId[];category_labels?:Partial<Record<BuiltinCategoryId,string>>};
export function validBuiltinCategoryOrder(value:unknown):value is BuiltinCategoryId[] {
  return Array.isArray(value)&&value.length===BUILTIN_CATEGORY_IDS.length&&
    new Set(value).size===BUILTIN_CATEGORY_IDS.length&&
    value.every(id=>typeof id==='string'&&BUILTIN_CATEGORY_IDS.includes(id as BuiltinCategoryId));
}

const academyMatchEscape=(path:string):boolean=>/^\/(vote|polls|calendar|fixtures)(?:\/|\?|$)/.test(path);
const validLink=(link:NavigationEntry,owner:PublicOrganization,allowLegacyMatchAliases:boolean):boolean=>{
  if(!link||Object.keys(link).length!==5 ||
     typeof link.id!=='string'||!/^custom-[a-z0-9-]{3,45}$/.test(link.id)||
     typeof link.label!=='string'||!link.label.trim()||link.label.length>80||
     typeof link.path!=='string'||link.path.length>250||
     !/^\/[a-z0-9-]+(?:\/[a-z0-9-]+)*(?:\?[a-z0-9_=&-]+)?$/.test(link.path)||
     /^\/(admin|api|app|login)(?:\/|\?|$)/.test(link.path)||
     !NAVIGATION_PARENTS.includes(link.parent)||!Number.isInteger(link.order)||
     link.order<0||link.order>100)return false;
  const parsed=new URL(link.path,'https://lefteria.invalid');
  const scope=parsed.searchParams.get('scope');
  const selectedOwner=parsed.searchParams.get('organization_id');
  // Duplicate scope/owner query keys may be interpreted differently by routers.
  if(parsed.searchParams.getAll('scope').length>1||
     parsed.searchParams.getAll('organization_id').length>1)return false;
  if(owner==='lefteria_fc_academy'){
    if(!allowLegacyMatchAliases&&academyMatchEscape(link.path))return false;
    if(selectedOwner!==null&&selectedOwner!=='lefteria_fc_academy')return false;
    if(link.parent==='team'||link.parent==='matches'||link.parent==='shop'||
       /^\/(team|trials|shop)(?:\/|\?|$)/.test(link.path)||
       scope==='first_team'||parsed.pathname==='/sponsors/first-team')return false;
    if(['/news','/about','/contact','/pages'].some(route=>parsed.pathname===route||
       route==='/pages'&&parsed.pathname.startsWith('/pages/')) &&
       selectedOwner!=='lefteria_fc_academy')return false;
    if(['/events','/partners','/sponsors'].includes(parsed.pathname)&&scope!=='academy')return false;
  }else if(link.parent==='academy'||/^\/academy(?:\/|\?|$)/.test(link.path)||
    scope==='academy'||parsed.pathname==='/sponsors/academy'||
    (selectedOwner!==null&&selectedOwner!=='lefteria_fc'))return false;
  return true;
};
export function parseNavigationDesign(raw:string,owner:PublicOrganization,allowLegacyMatchAliases=false):NavigationDesign|null{
  if(typeof raw!=='string'||raw.length>5000)return null;
  let value:unknown;try{value=JSON.parse(raw)}catch{return null}
  if(!value||typeof value!=='object'||Array.isArray(value)||
     ![1,2,3].includes(Object.keys(value).length)||!Object.hasOwn(value,'links')||
     Object.keys(value).some(key=>key!=='links'&&key!=='category_order'&&key!=='category_labels'))return null;
  const savedLinks=(value as NavigationDesign).links;
  if(!Array.isArray(savedLinks)||savedLinks.length>24||!savedLinks.every(x=>validLink(x,owner,allowLegacyMatchAliases))||
    new Set(savedLinks.map(x=>x.id)).size!==savedLinks.length)return null;
  const links=owner==='lefteria_fc_academy'&&allowLegacyMatchAliases
    ? savedLinks.filter(link=>!academyMatchEscape(link.path)) : savedLinks;
  const order=(value as NavigationDesign).category_order;
  if(order!==undefined&&!validBuiltinCategoryOrder(order))return null;
  const labels=(value as NavigationDesign).category_labels;
  if(labels!==undefined&&(!labels||typeof labels!=='object'||Array.isArray(labels)||
    Object.entries(labels).some(([id,label])=>!BUILTIN_CATEGORY_IDS.includes(id as BuiltinCategoryId)||
      typeof label!=='string'||!label.trim()||label.length>40)))return null;
  return {...(order===undefined?{links}:{links,category_order:[...order]}),
    ...(labels===undefined?{}:{category_labels:{...labels}})};
}
export function publishedNavigationDesign(pages:readonly PublishedWebsitePage[],owner:PublicOrganization):NavigationDesign|null{
  const row=pages.find(item=>item.slug===NAVIGATION_DESIGN_SLUG&&isPublishedWebsitePage(item,owner));
  const page=row?.page;
  return page?.menu_parent==='hidden'&&page.menu_order===0&&page.blocks.length===1&&
    page.blocks[0].type==='paragraph'&&page.blocks[0].url===null
    ?parseNavigationDesign(page.blocks[0].text,owner,true):null;
}
/** Custom links only supplement existing verified public navigation and CMS
 * pages. A submenu can be attached to existing categories without replacing
 * operational destinations or their permission checks. */
export function withNavigationDesign(base:readonly PublicNavigationItem[],design:NavigationDesign|null,teams?:readonly PublicTeam[]):PublicNavigationItem[]{
  const result=base.map(item=>item.items?{...item,items:[...item.items]}:{...item}) as PublicNavigationItem[];
  if(!design)return result;
  if(design.category_labels){
    for(let i=0;i<result.length;i++){
      const label=design.category_labels[result[i].id as BuiltinCategoryId] ||
        (result[i].id === 'team' ? design.category_labels.matches : undefined);
      if(label&&label.trim()&&label.length<=40)result[i]={...result[i],label};
    }
  }
  if(design.category_order&&validBuiltinCategoryOrder(design.category_order)){
    const rank=new Map<string,number>(design.category_order.map((id,i)=>[id,i]));
    result.sort((a,b)=>(rank.get(a.id)??100)-(rank.get(b.id)??100));
  }
  // First explicit placement wins for an equivalent native Matches destination.
  // Leave the stored configuration unchanged and retain distinct team scopes.
  const orderedLinks=[...design.links].sort((a,b)=>a.order-b.order||a.id.localeCompare(b.id));
  const explicitMatchKeys=new Set(orderedLinks.map(link=>matchNavigationKey(link.path,teams)).filter((key):key is string=>key!==null));
  const projectedMatches=new Set<string>();
  // An explicit CMS match placement owns its exact destination and replaces
  // the built-in duplicate. Distinct team_id destinations remain available.
  for(let i=0;i<result.length;i++){
    const item=result[i];
    if(!item.items)continue;
    const links=item.items.filter(([, ,path])=>{
      const key=matchNavigationKey(path,teams);
      return !key||!explicitMatchKeys.has(key);
    });
    if(links.length!==item.items.length)result[i]={...item,items:links};
  }
  for(const link of orderedLinks){
    const parent = link.parent === 'matches' || (link.parent === 'root' && navigationOwner(link.path, 'lefteria_fc') === 'team')
      ? 'team' : link.parent;
    if(parent==='root'){
      result.splice(Math.min(link.order,result.length),0,{id:link.id,label:link.label,path:link.path,icon:'info'});
      continue;
    }
    const i=result.findIndex(item=>item.id===parent);
    if(i<0)continue;
    const item=result[i];
    const links:PublicMenuLink[]=item.items?[...item.items]:item.path?[[item.id+'-home',item.label,item.path]]:[];
    const matchKey=matchNavigationKey(link.path,teams);
    if(matchKey&&projectedMatches.has(matchKey))continue;
    if(matchKey)projectedMatches.add(matchKey);
    links.splice(Math.min(link.order,links.length),0,[link.id,link.label,link.path]);
    result[i]={id:item.id,label:item.label,icon:item.icon,items:links};
  }
  return result;
}
