import type {WebAdminSession} from './controller.ts';
import {isHubOrganization,type HubOrganization} from './hub-editorial.ts';
import {hasAdminPermission} from './permissions.ts';

type HubWorkspaceUser=Pick<WebAdminSession['user'],'role'|'permissions'|'organizations'>;

function grantedOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  const granted=user?.organizations.map(org=>org.id).filter(isHubOrganization)??[];
  return granted.filter((owner,index)=>granted.indexOf(owner)===index);
}

// Entry affordances only. Editorial and School APIs retain their own live
// role, capability and exact-organization authorization checks.
export function hubEditorialOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  if(!user||!['manager','super_admin','editor'].includes(user.role)||
    !hasAdminPermission(user.permissions,'news:read'))return [];
  return grantedOrganizations(user);
}

export function schoolManagementOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  if(!user||!['manager','super_admin'].includes(user.role)||
    !hasAdminPermission(user.permissions,'academy:read'))return [];
  return grantedOrganizations(user).filter(owner=>owner==='lefteria_fc_academy');
}

export function trainingHubOrganizations(user:HubWorkspaceUser|null):HubOrganization[]{
  const permitted=new Set([...hubEditorialOrganizations(user),...schoolManagementOrganizations(user)]);
  return grantedOrganizations(user).filter(owner=>permitted.has(owner));
}

export function hubOrganizationHint(query:Pick<URLSearchParams,'getAll'>,permitted:readonly HubOrganization[]):HubOrganization|null{
  const values=query.getAll('organization_id');
  return values.length===1&&isHubOrganization(values[0])&&permitted.includes(values[0])?values[0]:null;
}
