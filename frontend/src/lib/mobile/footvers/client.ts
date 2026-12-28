import type { PublicOrganization } from '../../public/types';
import type { MobileTab } from '../navigation.ts';

export type ClientId = 'web' | 'ios' | 'android';
export type FootVersClient = {
  client_id: ClientId;
  club_id: string;
  club_name: string;
  public_organizations: PublicOrganization[];
  issuer_origin: string;
  redirect_uri: string;
};

export function clientId(value: unknown): value is ClientId {
  return value === 'web' || value === 'ios' || value === 'android';
}

export const FOOTVERS_CONTEXT = Symbol('FootVers client');
// Academy is an editorial source, not a separate identity realm.
export const approvedClub = 'lefteria_fc';
export function webStoragePrefix(client: FootVersClient) {
  const registration = [client.club_id, client.issuer_origin, client.redirect_uri];
  return 'footvers.v2.' + encodeURIComponent(JSON.stringify(registration)) + '.';
}

export const socialHref = (view: 'discover'|'friends'|'activity') =>
  '/app?tab=home&channel=community&view=' + view;

// A football club is not an OS organization. These tabs are also constrained by
// the existing role and guest catalogues. Family invitations stay in the OS.
const tabs = new Set<MobileTab>(['home','matches','news','shop','team','fixtures','standings',
  'gamehub','predict','potm','academy','events','about','contact','profile','more']);
export const footVersTab = (tab: MobileTab) => tabs.has(tab);

export function playerEntry(client: FootVersClient) {
  return new URL('/app/login?via=player', client.redirect_uri).href;
}
