import { approvedClub, clientId } from './client.ts';

const proof = /^[A-Za-z0-9_-]{43}$/;
export const authorizePath = '/app/footvers/authorize';

export function authorizationRequest(params:URLSearchParams) {
  const client_id = params.get('client_id'), club_id = params.get('club_id');
  const state = params.get('state'), code_challenge = params.get('code_challenge');
  if (params.size !== 4 || !clientId(client_id) || club_id !== approvedClub ||
      !state || !proof.test(state) || !code_challenge || !proof.test(code_challenge)) return null;
  return {client_id,club_id,state,code_challenge};
}

export type AuthorizationRequest = NonNullable<ReturnType<typeof authorizationRequest>>;

export function returnToConsent(params:URLSearchParams) {
  if (params.get('via')!=='footvers' || params.size!==5) return null;
  const rest = new URLSearchParams(params);
  rest.delete('via');
  return authorizationRequest(rest) ? authorizePath+'?'+rest : null;
}
