import type {WebAdminSession} from './controller.ts';
import {hasAdminPermission} from './permissions.ts';

export const academyArchiveHref='/admin/groups?organization_id=lefteria_fc_academy&view=archive';
export function academyArchiveRequested(view:string|null,hash:string):boolean {
  return view==='archive'||(view==='players'&&hash==='#archived-players');
}
export function canOpenAcademyArchive(user:WebAdminSession['user'],owner:string|null):boolean {
  return owner==='lefteria_fc_academy'&&user.role==='super_admin'&&
    user.organizations.some(org=>org.id===owner)&&
    ['academy:read','academy:write','finance:read'].every(permission=>hasAdminPermission(user.permissions,permission));
}
