export type SportingConsent = {
  player_id: string;
  status: 'granted' | 'not_granted';
  revision: number;
  policy_version: 1;
  can_grant: boolean;
};

export type SportingConsentDecision = {
  operation: 'grant' | 'withdraw';
  policy_version: 1;
  revision: number;
  request_id: string;
};

function exact(value: unknown, fields: string[]): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value)
    && Object.keys(value).length === fields.length
    && fields.every(field => Object.hasOwn(value, field));
}

function revision(value: unknown, limit: number): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 0 && value <= limit;
}

export function validSportingConsent(value: unknown, playerId: string): value is SportingConsent {
  return exact(value, ['player_id','status','revision','policy_version','can_grant'])
    && value.player_id === playerId
    && (value.status === 'granted' || value.status === 'not_granted')
    && revision(value.revision, 2147483646)
    && (value.revision > 0 || value.status === 'not_granted')
    && value.policy_version === 1 && typeof value.can_grant === 'boolean';
}

export function validSportingDecision(value: unknown): value is SportingConsentDecision {
  return exact(value, ['operation','policy_version','revision','request_id'])
    && (value.operation === 'grant' || value.operation === 'withdraw')
    && value.policy_version === 1 && revision(value.revision, 2147483645)
    && typeof value.request_id === 'string'
    && /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(value.request_id)
    && value.request_id.length === 36 && value.request_id !== '00000000-0000-0000-0000-000000000000';
}
