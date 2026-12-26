import {adminOrganizationsFor, type AdminOrganizationId as Owner} from './admin-organization.ts';
import type {WebAdminSession} from './controller.ts';
import {hasAdminPermission} from './permissions.ts';

type User = WebAdminSession['user'];
export const contactSubjects = {
  general:'Γενική ερώτηση',academy:'Εγγραφή Ακαδημίας',tickets:'Εισιτήρια',
  partnership:'Συνεργασία / Χορηγία',other:'Άλλο'
} as const;
export type ContactMessage = {
  id:string;organization_id:Owner;sender_name:string;sender_email:string;
  subject:keyof typeof contactSubjects;message:string;received_at:string;archived:boolean;
};
export type ContactPage = {organization_id:Owner;offset:number;limit:number;total:number;items:ContactMessage[]};
export type PosSites = {organization_id:Owner;sites:{
  pos_location_id:string;name:string;city_name:string;academy_city_id:string|null;academy_location_id:string|null;
}[]};
export type PosSale = {
  sale_id:string;register_id:string;register_label:string;
  status:'awaiting_payment'|'partially_paid'|'paid'|'voided';total_cents:number;
  created_at:string;paid_at:string|null;receipt_number:number|null;receipt_id:string|null;
};
export type PosHistory = {organization_id:Owner;pos_location_id:string;limit:50;sales:PosSale[]};
export type InboxSource = 'orders'|'contact';
export type InboxScope = {owner:Owner;source:InboxSource};
export type InboxEntry = {
  id:string;date:string;title:string;description:string;href:string;
  message?:{email:string;body:string};
};
export type InboxGroup = InboxScope & {entries:InboxEntry[];limited:boolean;unavailable:boolean;unassigned?:boolean;denied?:boolean};
export type InboxRequest = (url:string,options:RequestInit)=>Promise<Response>;
const unique = (ids:string[]) => new Set(ids).size===ids.length;
const uuid = (id:unknown) => typeof id==='string' && /^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(id);
const validId = (id:unknown) => typeof id==='string' && /^[A-Za-z0-9_-]{1,80}$/.test(id);
const date = (value:unknown) => typeof value==='string' && Number.isFinite(Date.parse(value));
const amount = new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'});
const shortDate = new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'short',timeStyle:'short'});
export const inboxDate = (value:string) => shortDate.format(new Date(value));
export const inboxOwner = (owner:Owner) => owner==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία';

// The POS site directory has no First Team mapping for managers. The API
// independently filters Academy locations down to current city/site grants.
export function canReadPosSiteSales(user:User|null|undefined,owner:Owner|null):boolean {
  return !!user?.id && !!owner && adminOrganizationsFor(user).includes(owner) &&
    (user.role==='super_admin'||(user.role==='manager'&&owner==='lefteria_fc_academy')) &&
    hasAdminPermission(user.permissions,'shop:read') && hasAdminPermission(user.permissions,'finance:read');
}

export function inboxScopes(user:User): InboxScope[] {
  if (!user.id) return [];
  const scopes:InboxScope[]=[];
  for (const owner of adminOrganizationsFor(user)) {
    if (user.role==='super_admin') scopes.push({owner,source:'contact'});
    if (canReadPosSiteSales(user,owner)) scopes.push({owner,source:'orders'});
  }
  return scopes;
}

export function validContactPage(value:unknown,scope:Owner,skip:number,limit:number):value is ContactPage {
  if (!value||typeof value!=='object'||Array.isArray(value)) return false;
  const x=value as ContactPage;
  return x.organization_id===scope && x.offset===skip && x.limit===limit && Number.isSafeInteger(x.total) && x.total>=0 &&
    Array.isArray(x.items) && x.items.length===Math.min(limit,Math.max(0,x.total-skip)) &&
    x.items.every(row=>row && row.organization_id===scope && uuid(row.id) &&
      typeof row.sender_name==='string' && row.sender_name.length<=120 &&
      typeof row.sender_email==='string' && row.sender_email.length<=254 &&
      typeof row.subject==='string' && Object.hasOwn(contactSubjects,row.subject) &&
      typeof row.message==='string' && row.message.length<=2000 && date(row.received_at) &&
      typeof row.archived==='boolean') && unique(x.items.map(row=>row.id.toLowerCase()));
}

export function validSites(raw:unknown,owner:Owner):raw is PosSites {
  if (!raw||typeof raw!=='object'||Array.isArray(raw)) return false;
  const v=raw as PosSites;
  return v.organization_id===owner && Array.isArray(v.sites) && v.sites.length<=80 &&
    v.sites.every(site=>site && validId(site.pos_location_id) && typeof site.name==='string' &&
      typeof site.city_name==='string' && (site.academy_location_id===null||uuid(site.academy_location_id)) &&
      (site.academy_city_id===null||uuid(site.academy_city_id))) && unique(v.sites.map(s=>s.pos_location_id));
}

export function validHistory(raw:unknown,owner:Owner,site:string):raw is PosHistory {
  if (!raw||typeof raw!=='object'||Array.isArray(raw)) return false;
  const v=raw as PosHistory;
  return v.organization_id===owner && v.pos_location_id===site && v.limit===50 && Array.isArray(v.sales) &&
    v.sales.length<=50 && v.sales.every(x=>x && uuid(x.sale_id) && validId(x.register_id) &&
      typeof x.register_label==='string' && ['awaiting_payment','partially_paid','paid','voided'].includes(x.status) &&
      Number.isSafeInteger(x.total_cents) && x.total_cents>0 && date(x.created_at) &&
      (x.paid_at===null||date(x.paid_at)) && (x.receipt_number===null||Number.isSafeInteger(x.receipt_number)&&x.receipt_number>0) &&
      (x.receipt_id===null||uuid(x.receipt_id))) && unique(v.sales.map(row=>row.sale_id.toLowerCase()));
}

export class InboxAccessError extends Error {
  status:number;
  constructor(status:number){super('Inbox access changed');this.status=status;}
}
export function inboxDestination({owner,source}:InboxScope) {
  return source==='orders'?'/admin/pos?organization_id='+owner+'#pos-sites':
    '/admin/marketing/contact-inbox?organization_id='+owner;
}
/** A malformed or ambiguous review link must never default to a different owner. */
export function inboxReview(search:string,source:InboxSource){
  const query=new URLSearchParams(search);
  const keys=['organization_id','offset','pos_location_id','sale_id'];
  if(keys.some(key=>query.getAll(key).length>1))return null;
  const owner=query.get('organization_id'),site=query.get('pos_location_id'),sale=query.get('sale_id');
  const skip=query.get('offset');
  if(owner!==null&&owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy')return null;
  if(site!==null&&(!owner||source!=='orders'||!validId(site)))return null;
  if(sale!==null&&(!site||!uuid(sale)))return null;
  if(skip!==null&&(!owner||source!=='contact'||!/^\d{1,5}$/.test(skip)||Number(skip)>20000||Number(skip)%25))return null;
  return {owner,site,sale,offset:Number(skip??0)};
}

/** Source APIs authorize each owner and site. No external checkout or internal Academy requisition is a POS sale. */
export async function readInbox(user:User,signal:AbortSignal,request:InboxRequest=fetch,
  revalidate?:()=>Promise<boolean>):Promise<InboxGroup[]> {
  async function get(url:string):Promise<unknown>{
    signal.throwIfAborted();
    const response=await request(url,{method:'GET',credentials:'same-origin',cache:'no-store',signal});
    signal.throwIfAborted();
    if(response.status===401||response.status===403)throw new InboxAccessError(response.status);
    if(!response.ok)throw Error('Unavailable');
    const result:unknown=await response.json();
    signal.throwIfAborted();
    return result;
  }
  const groups=await Promise.all(inboxScopes(user).map(async (scope):Promise<InboxGroup>=>{
    const {owner,source}=scope;
    const group:InboxGroup={...scope,entries:[],limited:false,unavailable:false};
    try {
      if(source==='contact'){
        const page=await get('/api/admin/website/contact-inbox?organization_id='+owner+'&offset=0&limit=50');
        if(!validContactPage(page,owner,0,50))throw Error('Invalid inbox');
        group.limited=page.total>page.items.length;
        page.items.forEach((row,index)=>{
          if(!row.archived)group.entries.push({
            id:row.id,date:row.received_at,title:contactSubjects[row.subject],description:row.sender_name,
            href:inboxDestination(scope)+'&offset='+Math.floor(index/25)*25+'#message-'+row.id,
            message:{email:row.sender_email,body:row.message}
          });
        });
      }else{
        const directory=await get('/api/admin/pos/sites?organization_id='+owner);
        if(!validSites(directory,owner))throw Error('Invalid sites');
        if(!directory.sites.length)return {...group,unassigned:true};
        const pending=[...directory.sites];
        // Bound concurrent requests per owner, independently of the size of its site directory.
        async function readSites(){
          while(pending.length){
            const site=pending.shift()!;
            const id=site.pos_location_id;
            const history=await get('/api/admin/pos/sites/'+encodeURIComponent(id)+'/sales?organization_id='+owner);
            if(!validHistory(history,owner,id))throw Error('Invalid sales history');
            if(history.sales.length===history.limit)group.limited=true;
            for(const sale of history.sales){
              if(sale.status!=='awaiting_payment'&&sale.status!=='partially_paid')continue;
              if(sale.paid_at!==null||sale.receipt_id!==null||sale.receipt_number!==null)throw Error('Inconsistent POS state');
              const params=new URLSearchParams({organization_id:owner,pos_location_id:id,sale_id:sale.sale_id});
              group.entries.push({id:sale.sale_id,date:sale.created_at,
                title:sale.status==='partially_paid'?'Μερική πληρωμή':'Αναμονή πληρωμής',
                description:site.name+' · '+sale.register_label+' · Σύνολο '+amount.format(sale.total_cents/100),
                href:'/admin/pos?'+params+'#pos-sites'});
            }
          }
        }
        // A network failure in one worker must not hide a revocation returned by the other.
        async function worker(){
          try{await readSites();}
          catch(error){
            if(signal.aborted||error instanceof InboxAccessError&&error.status===401)throw error;
            if(error instanceof InboxAccessError)group.denied=true;
            pending.length=0;group.unavailable=true;
          }
        }
        await Promise.all([worker(),worker()]);
        if(group.denied)throw new InboxAccessError(403);
        if(group.unavailable)throw Error('Incomplete history');
        if(!unique(group.entries.map(entry=>entry.id.toLowerCase())))throw Error('Duplicate sale');
        group.entries.sort((a,b)=>Date.parse(b.date)-Date.parse(a.date)||a.id.localeCompare(b.id));
      }
      return group;
    }catch(error){
      if(signal.aborted||error instanceof InboxAccessError&&error.status===401)throw error;
      if(error instanceof InboxAccessError)return {...scope,entries:[],limited:false,unavailable:true,denied:true};
      return {...scope,entries:[],limited:false,unavailable:true};
    }
  }));
  // A single site's 403 invalidates all rows for that owner/source. Release
  // independently authorized results only after rechecking the live session.
  if(groups.some(group=>group.denied)){
    signal.throwIfAborted();
    const confirmed=await revalidate?.();
    signal.throwIfAborted();
    if(!confirmed||groups.every(group=>group.denied))throw new InboxAccessError(403);
  }
  return groups;
}
