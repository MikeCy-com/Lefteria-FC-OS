import { approvedClub, clientId, webStoragePrefix, type FootVersClient } from './client.ts';
import { fanSocialId } from '../fan-social.ts';
import { sharedPostHref } from '../fan-social-text.ts';
import { mobileAfterLogin, requestedMatchSlug } from '../guest-navigation.ts';

const proof = /^[A-Za-z0-9_-]{43}$/;
function webRegistration(client: FootVersClient, origin: string) {
  return client.client_id === 'web' && client.club_id === approvedClub &&
    client.redirect_uri === origin + '/app/footvers/callback/web';
}
export const authorizePath = '/app/footvers/authorize';

export function authorizationRequest(params:URLSearchParams) {
  const client_id = params.get('client_id'), club_id = params.get('club_id');
  const state = params.get('state'), code_challenge = params.get('code_challenge');
  if (params.size !== 4 || !clientId(client_id) || club_id !== approvedClub ||
      !state || !proof.test(state) || !code_challenge || !proof.test(code_challenge)) return null;
  return {client_id,club_id,state,code_challenge};
}

export type AuthorizationRequest = NonNullable<ReturnType<typeof authorizationRequest>>;

function encode(bytes:Uint8Array) {
  return btoa(String.fromCharCode(...bytes)).replaceAll('+','-').replaceAll('/','_').replace(/=+$/,'');
}

function destination(params:URLSearchParams) {
  const ref = params.get('return_share');
  if (params.size===2 && params.get('return_tab')==='home' && fanSocialId(ref)) return sharedPostHref(ref);
  const match = requestedMatchSlug(params);
  const view = params.get('fv_view');
  if (view === 'world' || view === 'discover' || view === 'friends' || view === 'activity')
    return '/app?tab=home&channel=community&view='+view;
  return mobileAfterLogin(params.get('return_tab'),'fan',true,params.get('return_channel'),
    match ? {slug:match,label:''} : null);
}

export { destination as footVersDestination };

// Only the verifier and bounded navigation intent stay in the originating tab.
// The OS receives a challenge, never the verifier, a bearer token or a URL to follow.
export async function beginHandoff(client:FootVersClient, params:URLSearchParams) {
  if (!webRegistration(client,location.origin))
    throw new Error('Wrong client');
  const verifier = encode(crypto.getRandomValues(new Uint8Array(32)));
  const state = encode(crypto.getRandomValues(new Uint8Array(32)));
  const challenge = encode(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(verifier))));
  const request = new URL(authorizePath,client.issuer_origin);
  request.search = new URLSearchParams({client_id:'web',club_id:client.club_id,state,code_challenge:challenge}).toString();
  const intent = new URLSearchParams();
  for (const key of ['return_tab','return_channel','return_share','return_match','fv_view']) {
    const values = params.getAll(key);
    if (values.length===1 && /^[a-zA-Z0-9_-]{1,160}$/.test(values[0])) intent.set(key,values[0]);
  }
  sessionStorage.setItem(webStoragePrefix(client)+'sso',JSON.stringify({state,verifier,club:client.club_id,created:Date.now(),
    intent:intent.toString()}));
  location.assign(request.href);
}

export function takeHandoff(client:FootVersClient, url:URL) {
  const params = new URLSearchParams(url.hash.slice(1));
  const code = params.get('code'), state = params.get('state');
  if (!webRegistration(client,url.origin) || client.redirect_uri!==url.origin+url.pathname || url.search ||
      params.size!==2 || !code || !proof.test(code) || !state || !proof.test(state)) return null;
  const pendingKey = webStoragePrefix(client)+'sso';
  const raw = sessionStorage.getItem(pendingKey);
  if (!raw) return null;
  const saved = JSON.parse(raw);
  if (saved?.state!==state || saved.club!==client.club_id) return null;
  sessionStorage.removeItem(pendingKey);
  if (typeof saved.verifier!=='string' || !proof.test(saved.verifier) || !Number.isSafeInteger(saved.created) ||
      saved.created>Date.now() || Date.now()-saved.created>600000 || typeof saved.intent!=='string') return null;
  return { body:{client_id:'web',club_id:client.club_id,state,code,code_verifier:saved.verifier},
    target:destination(new URLSearchParams(saved.intent)) };
}

export function returnToConsent(params:URLSearchParams) {
  if (params.get('via')!=='footvers' || params.size!==5) return null;
  const rest = new URLSearchParams(params);
  rest.delete('via');
  return authorizationRequest(rest) ? authorizePath+'?'+rest : null;
}
