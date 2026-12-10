export type SportingPublicationReview = {
  player_id: string;
  organization_id: 'lefteria_fc_academy';
  policy_version: 1;
  revision: number;
  consent_revision: string | null;
  approved: boolean;
  has_recorded_approval: boolean;
  can_approve: boolean;
  publication_eligible: boolean;
};

function validUuid(value: unknown): value is string {
  return typeof value === 'string' && value.length === 36
    && /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(value)
    && value !== '00000000-0000-0000-0000-000000000000';
}

export function validSportingPublicationReview(value: unknown, playerId: string): value is SportingPublicationReview {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const r=value as Record<string,unknown>;
  const fields=['player_id','organization_id','policy_version','revision','consent_revision',
    'approved','has_recorded_approval','can_approve','publication_eligible'];
  if(Object.keys(r).length!==fields.length||!fields.every(key=>Object.hasOwn(r,key))
      ||r.player_id!==playerId||r.organization_id!=='lefteria_fc_academy'||r.policy_version!==1
      ||typeof r.revision!=='number'||!Number.isInteger(r.revision)||r.revision<0||r.revision>2147483646
      ||(r.consent_revision!==null&&!validUuid(r.consent_revision))
      ||!['approved','has_recorded_approval','can_approve','publication_eligible'].every(key=>typeof r[key]==='boolean'))return false;
  return !(r.approved&&(r.consent_revision===null||!r.has_recorded_approval))
    && !(r.has_recorded_approval&&r.revision===0)
    && !(r.publication_eligible&&!r.approved)
    && !(r.can_approve&&(r.approved||r.consent_revision===null||r.revision>=2147483646));
}

export function sportingPublicationDecision(record:SportingPublicationReview,
    operation:'approve'|'withdraw',confirmed:boolean,requestId:string) {
  if(!validSportingPublicationReview(record,record.player_id)||!confirmed||!validUuid(requestId)
    ||record.revision>=2147483646)return null;
  if(operation==='approve'&&(!record.can_approve||!record.consent_revision||record.approved))return null;
  if(operation==='withdraw'&&!record.has_recorded_approval)return null;
  return {operation,revision:record.revision,consent_revision:operation==='approve'?record.consent_revision:null,
    request_id:requestId,policy_version:1,confirmed:true};
}
