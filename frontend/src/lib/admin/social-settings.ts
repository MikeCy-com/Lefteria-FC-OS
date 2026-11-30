export const socialProviders=['facebook','instagram','google_business','tiktok','youtube','linkedin','x'] as const;
export type SocialProvider=typeof socialProviders[number];
export type SocialOwner='lefteria_fc'|'lefteria_fc_academy';
export type SocialCandidate={id:string;name:string;tasks:string[];instagram_id:string|null};
export type SocialConnection={id:string;organization_id:SocialOwner;provider:SocialProvider;external_account_id:string;display_name:string;revision:number;authorized:boolean;tasks:string[];linked_instagram_id:string|null;updated_at:string};
export type SocialSettings={organization_id:SocialOwner;meta_configured:boolean;candidates:SocialCandidate[];connections:SocialConnection[]};
const numeric=/^[0-9]{1,32}$/;
const uuid=/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i;
const object=(x:unknown):x is Record<string,unknown>=>!!x&&typeof x==='object'&&!Array.isArray(x);
const text=(x:unknown,max:number):x is string=>typeof x==='string'&&x.length>0&&x.length<=max&&!/[\x00-\x1f\x7f]/.test(x);
const tasks=(x:unknown):x is string[]=>Array.isArray(x)&&x.length<=50&&x.every(t=>typeof t==='string'&&/^[A-Z_]{1,64}$/.test(t));
const ig=(x:unknown)=>x===null||typeof x==='string'&&numeric.test(x);
function exact(x:Record<string,unknown>,keys:string[]){return Object.keys(x).length===keys.length&&keys.every(k=>Object.hasOwn(x,k));}
export function validSocialSettings(raw:unknown,owner:SocialOwner):raw is SocialSettings{
 if(!object(raw)||!exact(raw,['organization_id','meta_configured','candidates','connections'])||raw.organization_id!==owner||typeof raw.meta_configured!=='boolean'||!Array.isArray(raw.candidates)||raw.candidates.length>100||!Array.isArray(raw.connections)||raw.connections.length>1000)return false;
 return raw.candidates.every(x=>object(x)&&exact(x,['id','name','tasks','instagram_id'])&&typeof x.id==='string'&&numeric.test(x.id)&&text(x.name,200)&&tasks(x.tasks)&&ig(x.instagram_id))&&
 new Set(raw.candidates.map(x=>x.id)).size===raw.candidates.length&&
 raw.connections.every(x=>object(x)&&exact(x,['id','organization_id','provider','external_account_id','display_name','revision','authorized','tasks','linked_instagram_id','updated_at'])&&
 typeof x.id==='string'&&uuid.test(x.id)&&x.organization_id===owner&&socialProviders.includes(x.provider as SocialProvider)&&
 typeof x.external_account_id==='string'&&/^[A-Za-z0-9_:.\-]{1,160}$/.test(x.external_account_id)&&text(x.display_name,200)&&Number.isSafeInteger(x.revision)&&(x.revision as number)>0&&typeof x.authorized==='boolean'&&tasks(x.tasks)&&ig(x.linked_instagram_id)&&typeof x.updated_at==='string'&&Number.isFinite(Date.parse(x.updated_at)))&&new Set(raw.connections.map(x=>x.id)).size===raw.connections.length;
}
export function officialMetaAuthorization(value:unknown):string|null{
 if(typeof value!=='string'||value.length>4096)return null;
 try{const u=new URL(value);return u.protocol==='https:'&&u.hostname==='www.facebook.com'&&!u.port&&!u.username&&!u.password&&!u.hash&&/^\/v\d{1,2}\.\d{1,2}\/dialog\/oauth$/.test(u.pathname)&&u.searchParams.get('response_type')==='code'&&/^[a-f0-9]{64}$/.test(u.searchParams.get('state')??'')?u.href:null;}catch{return null;}
}
