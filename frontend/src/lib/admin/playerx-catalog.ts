import type {HubOrganization,HubState,HubEditorialItem} from './hub-editorial.ts';
import {validHubItem} from './hub-editorial.ts';
import {hasAdminPermission} from './permissions.ts';
import type {WebAdminSession} from './controller.ts';

export const contentStates={
  ai_draft:'Πρόχειρα',review_required:'Για έλεγχο',approved:'Εγκεκριμένα',
  published:'Δημοσιευμένα',rejected:'Απορριφθέντα'
} as const;
export const contentKinds={course:'Μάθημα',article:'Άρθρο',drill:'Άσκηση',video:'Βίντεο',visual:'Εικαστικό'} as const;
const fields={ai_draft:'drafts',review_required:'review',approved:'approved',published:'published',rejected:'rejected',all:'total'} as const;
export type Selection=HubState|'all';
export type CatalogFilter={organization_id:HubOrganization,q:string,kind:string,audience:string,status:Selection,offset:number};
export type CatalogPage=Record<typeof fields[Selection],number>&{organization_id:HubOrganization,offset:number,items:HubEditorialItem[]};
export function countFor(page:CatalogPage,status:Selection){return page[fields[status]];}
export function schoolOperator(user:WebAdminSession['user']|null,owner:HubOrganization|null){
  return !!user && !!owner && (user.role==='super_admin'||user.role==='school_manager') &&
    user.organizations.some(org=>org.id===owner) && hasAdminPermission(user.permissions,'playerx:read');
}
export function schoolDraft(query:Pick<URLSearchParams,'get'|'getAll'>,owner:HubOrganization){
  const values=query.getAll('draft_id');
  return query.getAll('organization_id').length===1 && query.get('organization_id')===owner &&
    values.length===1 && /^[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}$/i.test(values[0]) ? values[0].toLowerCase():null;
}
// A draft from an assistant is a one-time selection. Leave the organization,
// section and other filters in the current history entry.
export function takeSchoolDraft(url:Pick<URL,'href'>,owner:HubOrganization){
  const clean=new URL(url.href);
  const id=schoolDraft(clean.searchParams,owner);
  if(!id)return null;
  clean.searchParams.delete('draft_id');
  return {id,clean};
}

export function asCatalog(value:unknown,filter:CatalogFilter):CatalogPage|null{
  const page=value as CatalogPage;
  if(!page||page.organization_id!==filter.organization_id||page.offset!==filter.offset||
    !Array.isArray(page.items)||page.items.length>20||
    Object.values(fields).some(k=>!Number.isSafeInteger(page[k])||page[k]<0)||
    page.total!==page.drafts+page.review+page.approved+page.published+page.rejected||
    page.items.length!==Math.max(0,Math.min(20,countFor(page,filter.status)-filter.offset)))return null;
  const seen=new Set<string>();
  for(const item of page.items){
    if(!validHubItem(item,filter.organization_id)||seen.has(item.id)||
       filter.status!=='all'&&item.status!==filter.status||filter.kind!=='all'&&item.kind!==filter.kind||
       filter.audience==='parent'&&!item.audience_parent||filter.audience==='player'&&!item.audience_player)return null;
    seen.add(item.id);
  }
  return page;
}
