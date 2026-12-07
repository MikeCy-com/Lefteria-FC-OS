import type {components} from '../api/schema.d.ts';

type Context = components['schemas']['MobileOrganizationContextDto'];
export const BOTH_ORGANIZATIONS = 'club-and-academy';

export function combinedManagement(context:Context|null|undefined):boolean {
  return context?.scope_mode==='super_admin' && context.organization_id===null &&
    !context.requires_organization_selection && context.available_organizations.length===2 &&
    ['lefteria_fc','lefteria_fc_academy'].every(id=>context.available_organizations.some(row=>row.id===id));
}

export function managementReady(context:Context|null|undefined):boolean {
  return !!context && !context.requires_organization_selection &&
    (combinedManagement(context) || !!context.organization_id);
}

export function managementOwner(context:Context|null|undefined,id:string|null|undefined):boolean {
  return !!id && managementReady(context) && (id===context?.organization_id ||
    combinedManagement(context) && context!.available_organizations.some(row=>row.id===id));
}

export function homeOwner(scope:string|null,id:string):boolean {
  return scope===BOTH_ORGANIZATIONS ? id==='lefteria_fc'||id==='lefteria_fc_academy' : !!scope&&id===scope;
}

type PollOwner = 'lefteria_fc'|'lefteria_fc_academy';

export function managementPollOwners(context:Context|null|undefined):PollOwner[] {
  // Published polls belong to an entire organization. A location grant has no poll audience.
  if (context?.scope_mode!=='super_admin' || context.requires_organization_selection) return [];
  if (combinedManagement(context)) return ['lefteria_fc','lefteria_fc_academy'];
  const owner=context.organization_id;
  return (owner==='lefteria_fc' || owner==='lefteria_fc_academy') && context.available_organizations.length===1 &&
    context.available_organizations[0].id===owner ? [owner] : [];
}
