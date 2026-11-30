export type AccessOwner='lefteria_fc'|'lefteria_fc_academy';
const scopeRoles=new Set(['manager','coach','editor','matchday_editor']);
export function managedAccountAccessLinks(account:{id:string;role:string;active:boolean;invitation_pending:boolean;organizations:readonly string[]}, actorId:string, actorRole:string, actorOwners:readonly string[]):{owner:AccessOwner;href:string}[]{
 if(actorRole!=='super_admin'||account.id===actorId||!scopeRoles.has(account.role)||account.invitation_pending||!account.active||
    !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(account.id)||
    !account.organizations.length||!account.organizations.every(o=>actorOwners.includes(o)))return [];
 return [...new Set(account.organizations)].flatMap(owner=>owner==='lefteria_fc'||owner==='lefteria_fc_academy'?[{owner,href:'/admin/territories?organization_id='+encodeURIComponent(owner)+'&account_id='+encodeURIComponent(account.id)+'#delegated-access'}]:[]);
}
/** A stale or inaccessible deep link must never fall back to another account. */
export function scopedAccessAccounts<T extends {id:string}>(accounts:readonly T[],focus:string):T[]{
 return focus?accounts.filter(account=>account.id===focus):[...accounts];
}
export function scopedAccessGrants<T extends {admin_account_id:string}>(grants:readonly T[],focus:string):T[]{
 return focus?grants.filter(grant=>grant.admin_account_id===focus):[...grants];
}
