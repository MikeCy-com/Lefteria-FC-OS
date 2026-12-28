import type { components } from '../api/schema';
import { networkId } from '../mobile/fan-community-network.ts';
import type { Campaign } from '../mobile/footvers/world.ts';

export type ListedMember = {
  member_id:string; revision:number; state:string; current_version:boolean; age_eligible:boolean;
};
type Verification = components['schemas']['FootVersBusinessVerification'] & {member_revision:number; revision:number};

const validId = (value:unknown) => networkId(value) && value!=='00000000-0000-0000-0000-000000000000';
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

const validCents = (value:unknown):value is number => integer(value,1) && value<=10_000_000;
export function validCampaignTerms(c:Campaign) {
  if (c.audience!=null && !campaignAudience(c)) return false;
  const linked=c.post_id!=null || c.post_revision!=null;
  if (c.kind!=='ad' && c.kind!=='listing') return false;
  if (linked && (!validId(c.post_id) || !integer(c.post_revision,1) || c.budget_cents==null)) return false;
  if (c.budget_cents!=null && (c.kind!=='ad' || !validCents(c.budget_cents))) return false;
  if (c.state==='quoted' || c.state==='active')
    return validCents(c.amount_cents) && (c.budget_cents==null || c.amount_cents===c.budget_cents);
  return true;
}

// Legacy requests without a budget can still receive a manual price. Never
// substitute that price for a member's agreed total or a recorded quote.
export function campaignAmount(c:Campaign, manualCents:number):number|null {
  if (!validCampaignTerms(c)) return null;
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
