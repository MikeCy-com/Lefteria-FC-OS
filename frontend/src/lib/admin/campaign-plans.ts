export const campaignTypes=['recruitment','camp','trials','event','promo','other'] as const;
export const campaignChannels=['website','social','email','sms','print','other'] as const;
export type CampaignType=typeof campaignTypes[number];
export type CampaignChannel=typeof campaignChannels[number];
export type CampaignOwner='lefteria_fc'|'lefteria_fc_academy';
export type CampaignFields={title:string;objective:string;campaign_type:CampaignType;start_date:string;end_date:string;budget_cents:number;target_audience:string;channels:CampaignChannel[];notes:string;archived:boolean};
export type Campaign=CampaignFields&{id:string;organization_id:CampaignOwner;revision:number;created_at:string;updated_at:string};
export type CampaignPage={organization_id:CampaignOwner;offset:number;limit:number;total:number;items:Campaign[]};
const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
function date(value:unknown):value is string {
 if(typeof value!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(value)||value<'2000-01-01'||value>'2100-12-31')return false;
 const parsed=new Date(value+'T00:00:00Z');return Number.isFinite(parsed.getTime())&&parsed.toISOString().slice(0,10)===value;
}
export function validCampaignFields(value:unknown):value is CampaignFields{
 if(!value||typeof value!=='object'||Array.isArray(value))return false;
 const x=value as Record<string,unknown>;
 return typeof x.title==='string'&&x.title.length>=1&&x.title.length<=160&&x.title.trim()===x.title&&!/[\x00-\x1f\x7f]/.test(x.title)&&
 typeof x.objective==='string'&&x.objective.length<=1000&&campaignTypes.includes(x.campaign_type as CampaignType)&&
 date(x.start_date)&&date(x.end_date)&&x.start_date<=x.end_date&&Number.isSafeInteger(x.budget_cents)&&(x.budget_cents as number)>=0&&(x.budget_cents as number)<=100000000&&
 typeof x.target_audience==='string'&&x.target_audience.length<=240&&Array.isArray(x.channels)&&x.channels.length>=1&&x.channels.length<=6&&new Set(x.channels).size===x.channels.length&&x.channels.every(c=>campaignChannels.includes(c))&&
 typeof x.notes==='string'&&x.notes.length<=2000&&typeof x.archived==='boolean';
}
export function validCampaign(value:unknown,owner:CampaignOwner):value is Campaign{
 if(!validCampaignFields(value))return false;
 const x=value as unknown as Campaign;
 return typeof x.id==='string'&&uuid.test(x.id)&&x.organization_id===owner&&Number.isInteger(x.revision)&&x.revision>0&&x.revision<=2147483647&&typeof x.created_at==='string'&&Number.isFinite(Date.parse(x.created_at))&&typeof x.updated_at==='string'&&Number.isFinite(Date.parse(x.updated_at));
}
export function validCampaignPage(value:unknown,owner:CampaignOwner,offset:number,limit:number):value is CampaignPage{
 if(!value||typeof value!=='object'||Array.isArray(value))return false;
 const x=value as CampaignPage;
 return x.organization_id===owner&&x.offset===offset&&x.limit===limit&&Number.isSafeInteger(x.total)&&x.total>=0&&Array.isArray(x.items)&&x.items.length===Math.min(limit,Math.max(0,x.total-offset))&&x.items.every(item=>validCampaign(item,owner))&&new Set(x.items.map(item=>item.id)).size===x.items.length;
}
export function campaignBudgetCents(euros:string):number|null{
 if(!/^\d{1,7}(?:\.\d{1,2})?$/.test(euros))return null;
 const [whole,fraction='']=euros.split('.');
 const cents=Number(whole)*100+Number(fraction.padEnd(2,'0'));
 return cents<=100000000?cents:null;
}
export function sameCampaignFields(a:CampaignFields,b:CampaignFields):boolean{
 return a.title===b.title&&a.objective===b.objective&&a.campaign_type===b.campaign_type&&a.start_date===b.start_date&&a.end_date===b.end_date&&a.budget_cents===b.budget_cents&&a.target_audience===b.target_audience&&a.notes===b.notes&&a.archived===b.archived&&a.channels.length===b.channels.length&&a.channels.every((c,i)=>c===b.channels[i]);
}
