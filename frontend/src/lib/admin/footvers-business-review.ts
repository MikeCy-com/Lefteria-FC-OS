import type { components } from '../api/schema';
import { networkId } from '../mobile/fan-community-network.ts';
import type { Business, Campaign } from '../mobile/footvers/world.ts';

export type ListedMember = {
  member_id:string; revision:number; state:string; current_version:boolean; age_eligible:boolean;
};
type Verification = components['schemas']['FootVersBusinessVerification'] & {member_revision:number; revision:number};

export const validId = (value:unknown) => networkId(value) && value!=='00000000-0000-0000-0000-000000000000';
const integer = (value:unknown, min:number):value is number =>
  typeof value==='number' && Number.isSafeInteger(value) && value>=min && value<=2_147_483_647;

// Network membership and the separate business attestation have independent
// revisions. A response for either an older member or an older check is unusable.
export function readVerification(member:ListedMember, input:unknown, change?:Verification):Verification|null {
  if (!input || typeof input!=='object' || member.state!=='listed' || !validId(member.member_id) ||
      !integer(member.revision,1)) return null;
  const {member_id,member_revision,revision,verified}=input as Record<string,unknown>;
  if (member_id!==member.member_id || member_revision!==member.revision || typeof verified!=='boolean' ||
      !integer(revision,verified?1:0)) return null;
  if (change && (change.member_id!==member_id || change.member_revision!==member_revision ||
      change.revision>=revision || change.verified!==verified)) return null;
  return {member_id,member_revision,revision,verified};
}

export function verificationChange(member:ListedMember, state:Verification|null, identity:boolean, age19:boolean) {
  const prior=readVerification(member,state);
  if (!prior || (!prior.verified && (member.current_version!==true || member.age_eligible!==true || identity!==true || age19!==true))) return null;
  return {...prior,verified:!prior.verified};
}

export const validInvoiceReference = (value:string) => /^INV-[A-Z0-9-]{3,60}$/.test(value.trim());
export const validCents = (value:unknown):value is number => integer(value,1) && value<=10_000_000;
// Old fixed-price ads may have a budget too. The metered projection is
// identified by its counters, including zero. A partial response must never
// revert to invoicing the original face amount.
export function meteredAd(c:Campaign) {
  return c.kind==='ad' && (c.funding_due_cents!=null || c.reserved_cents!=null ||
    c.spend_cents!=null || c.unit_cost_cents!=null || c.funding_received===true);
}

export function adFunds(c:Campaign) {
  const {budget_cents:cap,spend_cents:spent,reserved_cents:reserved,funding_due_cents:due,unit_cost_cents:rate}=c;
  // A rate belongs to the submitted ad. Neither the current page price nor
  // a fixed-price invoice can supply a missing rate for a metered campaign.
  if (c.kind!=='ad' || !validCents(cap) || !validCents(rate) || !integer(spent,0) ||
      !integer(reserved,0) || !integer(due,0) || spent+reserved+due>cap || spent%rate!==0 || cap<rate) return null;
  return {cap,spent,reserved,due,rate,remainder:cap%rate,received:c.funding_received===true};
}

export function pageCredit(b:Business) {
  const value=b.available_cents;
  return typeof value==='number' && Number.isSafeInteger(value) && value>=0 ? value : null;
}

export function validCampaignTerms(c:Campaign) {
  if (c.audience!=null && !campaignAudience(c)) return false;
  const linked=c.post_id!=null || c.post_revision!=null;
  if (c.kind!=='ad' && c.kind!=='listing') return false;
  if (linked && (!validId(c.post_id) || !integer(c.post_revision,1) || c.budget_cents==null)) return false;
  if (c.budget_cents!=null && (c.kind!=='ad' || !validCents(c.budget_cents))) return false;
  if (meteredAd(c)) return adFunds(c)!==null;
  if (c.state==='quoted' || c.state==='active')
    return validCents(c.amount_cents) && (c.budget_cents==null || c.amount_cents===c.budget_cents);
  return true;
}

// Approve the full cap once. Subsequent invoice checks cover only the exact
// shortfall returned by the server, including top-ups to an existing run.
export function campaignAmount(c:Campaign, manualCents:number):number|null {
  if (!validCampaignTerms(c)) return null;
  if (meteredAd(c)) {
    const funds=adFunds(c);
    if (!funds) return null;
    if (c.state==='pending') return funds.cap;
    // A credit recorded before closure can still need staff verification.
    // Verifying that invoice does not revive a stopped or expired campaign.
    return ['quoted','active','expired','revoked','rejected'].includes(c.state) &&
      funds.received && funds.due>0 ? funds.due : null;
  }
  // Old ads and map listings retain the fixed-price review path.
  const cents = c.state==='pending' ? c.budget_cents??manualCents : c.state==='quoted' ? c.amount_cents : null;
  return validCents(cents) ? cents : null;
}

const districts: Record<string,string> = {
  nicosia:'Λευκωσία', limassol:'Λεμεσός', larnaca:'Λάρνακα', paphos:'Πάφος',
  famagusta:'Αμμόχωστος', kyrenia:'Κερύνεια'
};
const ages: Record<string,string> = {
  '18_24':'18–24', '25_34':'25–34', '35_44':'35–44', '45_54':'45–54', '55_plus':'55+'
};
const interests: Record<string,string> = {
  matches:'Αγώνες', local:'Κυπριακό ποδόσφαιρο', international:'Διεθνές ποδόσφαιρο',
  transfers:'Μεταγραφές', training:'Προπόνηση', tactics:'Τακτική',
  goalkeeping:'Τερματοφύλακες', equipment:'Εξοπλισμός'
};
const describe = (values:unknown, labels:Record<string,string>, all:string) => {
  if (!Array.isArray(values) || values.length>Object.keys(labels).length || new Set(values).size!==values.length ||
      !values.every(key=>typeof key==='string' && Object.hasOwn(labels,key))) return null;
  return values.length ? values.map(key=>labels[key]).join(', ') : all;
};

// Only the advertiser's choices are returned to reviewers. Reject unknown
// filters for pricing so a malformed audience cannot appear unrestricted.
export function campaignAudience(c:Campaign) {
  const filter=c.audience;
  if (filter==null)
    return c.kind==='ad' ? {targeted:false,areas:'Όλες',ages:'18+',topics:'Όλα'} : null;
  if (c.kind!=='ad' || !validCents(c.budget_cents) || typeof filter!=='object' ||
      Object.keys(filter).length!==3) return null;
  const areas=describe(filter.districts,districts,'Όλες');
  const bands=describe(filter.age_bands,ages,'18+');
  const topics=describe(filter.interests,interests,'Όλα');
  if (!areas || !bands || !topics) return null;
  return {targeted:!!(filter.districts.length || filter.age_bands.length || filter.interests.length),
    areas,ages:bands,topics};
}
