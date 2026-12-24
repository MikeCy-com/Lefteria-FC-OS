export const FAN_MODERATION_CATEGORIES = [
  'sexual','sexual/minors','harassment','harassment/threatening','hate','hate/threatening',
  'violence','violence/graphic','self-harm','self-harm/intent','self-harm/instructions','illicit','illicit/violent'
] as const;
export type FanModerationCategory = typeof FAN_MODERATION_CATEGORIES[number];
export type FanModerationPolicy = {
  version:number;blocked_terms:string[];review_categories:FanModerationCategory[];updated_at:string;
  worker_last_seen_at:string|null;queued_count:number;unavailable_count:number;
};
export type FanModerationPolicyInput = Pick<FanModerationPolicy,'blocked_terms'|'review_categories'> & {expected_version:number};
export const FAN_MODERATION_POLICY_PATH='/api/admin/social/fan-content/policy';

const labels:Record<FanModerationCategory,string>={
  sexual:'Σεξουαλικό περιεχόμενο','sexual/minors':'Σεξουαλικό περιεχόμενο που αφορά ανηλίκους',
  harassment:'Υβριστικό ή προσβλητικό περιεχόμενο','harassment/threatening':'Απειλές ή εκφοβισμός',
  hate:'Ρητορική μίσους','hate/threatening':'Απειλές με ρητορική μίσους',
  violence:'Βία','violence/graphic':'Παραστατική περιγραφή ή εικόνες βίας',
  'self-harm':'Αυτοτραυματισμός','self-harm/intent':'Πρόθεση αυτοτραυματισμού','self-harm/instructions':'Οδηγίες αυτοτραυματισμού',
  illicit:'Παράνομες δραστηριότητες','illicit/violent':'Βίαιες παράνομες δραστηριότητες'
};
export const fanModerationCategoryLabel=(category:FanModerationCategory)=>labels[category];
export function fanModerationReasonLabel(reason:string):string {
  if(Object.hasOwn(labels,reason))return labels[reason as FanModerationCategory];
  if(reason==='word_filter')return 'Λέξη ή φράση από τους κανόνες ελέγχου';
  if(reason==='media_invalid')return 'Το αρχείο δεν μπόρεσε να αναλυθεί';
  if(reason==='video_analysis_unavailable')return 'Η ανάλυση βίντεο δεν είναι διαθέσιμη';
  if(['provider_unavailable','provider_invalid_response','analysis_unavailable'].includes(reason))return 'Ο αυτόματος έλεγχος δεν ολοκληρώθηκε';
  return 'Επισήμανση περιεχομένου';
}
const record=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
const integer=(value:unknown,max=Number.MAX_SAFE_INTEGER):value is number=>typeof value==='number'&&Number.isSafeInteger(value)&&value>=0&&value<=max;
const timestamp=(value:unknown):value is string=>typeof value==='string'&&value.length<=64&&Number.isFinite(Date.parse(value));
function validTerms(value:unknown):value is string[]{
  return Array.isArray(value)&&value.length<=100&&new Set(value).size===value.length&&value.every(term=>
    typeof term==='string'&&term===term.trim()&&[...term].length>=1&&[...term].length<=80&&/[\p{L}\p{Nd}]/u.test(term.normalize('NFKC'))&&!/\p{Cc}/u.test(term));
}
function validCategories(value:unknown):value is FanModerationCategory[]{
  return Array.isArray(value)&&value.length<=FAN_MODERATION_CATEGORIES.length&&new Set(value).size===value.length&&
    value.every(category=>FAN_MODERATION_CATEGORIES.includes(category))&&value.includes('sexual/minors');
}
export function readFanModerationPolicy(value:unknown):FanModerationPolicy {
  if(!record(value)||!integer(value.version,2147483647)||value.version<1||!validTerms(value.blocked_terms)||!validCategories(value.review_categories)||
    !timestamp(value.updated_at)||!(value.worker_last_seen_at===null||timestamp(value.worker_last_seen_at))||
    !integer(value.queued_count)||!integer(value.unavailable_count))throw Error('Οι κανόνες ελέγχου δεν επαληθεύτηκαν.');
  return {version:value.version,blocked_terms:[...value.blocked_terms],review_categories:[...value.review_categories],updated_at:value.updated_at,
    worker_last_seen_at:value.worker_last_seen_at,queued_count:value.queued_count,unavailable_count:value.unavailable_count};
}
export function fanModerationTermsFromText(value:string):string[]{
  const terms=value.split(/\r?\n/).map(term=>term.trim()).filter(Boolean);
  if(!validTerms(terms))throw Error('Χρησιμοποίησε έως 100 διαφορετικές λέξεις ή φράσεις, με 1–80 χαρακτήρες η καθεμία και μία ανά γραμμή. Κάθε κανόνας πρέπει να περιέχει γράμμα ή ψηφίο.');
  return terms;
}
export function fanModerationPolicyInput(version:number,blocked_terms:string[],review_categories:string[]):FanModerationPolicyInput {
  if(!integer(version,2147483647)||version<1||!validTerms(blocked_terms))throw Error('Οι αλλαγές των κανόνων δεν είναι έγκυρες.');
  if(!validCategories(review_categories))throw Error('Επίλεξε έγκυρες κατηγορίες. Ο έλεγχος σεξουαλικού περιεχομένου που αφορά ανηλίκους παραμένει ενεργός.');
  return {expected_version:version,blocked_terms:[...blocked_terms],review_categories:[...review_categories]};
}
export class FanModerationHttpError extends Error {
  readonly status:number;
  constructor(status:number,message:string){super(message);this.status=status;}
}
