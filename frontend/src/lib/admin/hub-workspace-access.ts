import type {WebAdminSession} from './controller.ts';
import {isHubOrganization,type HubOrganization} from './hub-editorial.ts';
import {hasAdminPermission} from './permissions.ts';

type HubWorkspaceUser=Pick<WebAdminSession['user'],'role'|'permissions'|'organizations'>;

export function grantedHubOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  const granted=user?.organizations.map(org=>org.id).filter(isHubOrganization)??[];
  return granted.filter((owner,index)=>granted.indexOf(owner)===index);
}

// Entry affordances only. Editorial and School APIs retain their own live
// role, capability and exact-organization authorization checks.
export function hubEditorialOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  if(user?.role==='school_manager')
    return user.permissions.includes('playerx:read')?grantedHubOrganizations(user):[];
  if(!user||!['manager','super_admin','editor'].includes(user.role)||
    !hasAdminPermission(user.permissions,'news:read'))return [];
  return grantedHubOrganizations(user);
}

export function schoolManagementOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  if(user?.role==='school_manager')
    return hubEditorialOrganizations(user).filter(owner=>owner==='lefteria_fc_academy');
  if(!user||!['manager','super_admin'].includes(user.role)||
    !hasAdminPermission(user.permissions,'academy:read'))return [];
  return grantedHubOrganizations(user).filter(owner=>owner==='lefteria_fc_academy');
}

export function trainingHubOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  const permitted=new Set([...hubEditorialOrganizations(user),...schoolManagementOrganizations(user)]);
  return grantedHubOrganizations(user).filter(owner=>permitted.has(owner));
}

export function hubOrganizationHint(query:Pick<URLSearchParams,'getAll'>,permitted:readonly HubOrganization[]):HubOrganization|null{
  const values=query.getAll('organization_id');
  return values.length===1&&isHubOrganization(values[0])&&permitted.includes(values[0])?values[0]:null;
}

// Both child pages order their granted owners by the signed-in user's session.
// A malformed or revoked hint must never silently select the other organization.
export function hubRouteOrganization(query:Pick<URLSearchParams,'has'|'getAll'>,permitted:readonly HubOrganization[]):HubOrganization|null{
  return query.has('organization_id')?hubOrganizationHint(query,permitted):permitted[0]??null;
}

export const academySchoolSettingsHref='/admin/hub?organization_id=lefteria_fc_academy#hub-settings';

export function hubReturnHref(user:HubWorkspaceUser|null,owner:HubOrganization|null,
    source:'hub-settings'|'hub-library'|'hub-fans'):string|null{
  if(!owner)return null;
  const settings=schoolManagementOrganizations(user).includes(owner);
  const editorial=hubEditorialOrganizations(user).includes(owner);
  if(settings&&(source==='hub-settings'||!editorial))return academySchoolSettingsHref;
  if(!editorial)return null;
  return '/admin/hub?organization_id='+owner+(source==='hub-fans'?'#hub-fans':'#hub-library');
}
