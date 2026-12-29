import { validRosterSlug } from '../public/public-urls.ts';
import { allowedTabs, isMobileRole, TAB_NAMES, publicAppHref, type MobileTab } from './navigation.ts';

// A guest is an anonymous visitor, never an identity or an API principal.
// Only these destinations are safe to browse without a mobile session.
export const GUEST_PRIMARY_TABS: readonly MobileTab[] = ['home', 'matches', 'news', 'shop', 'more'];

export const GUEST_PUBLIC_LINKS = [
  { tab: 'news', href: publicAppHref('news'), label: 'Νέα & άρθρα' },
  { tab: 'matches', href: publicAppHref('matches'), label: 'Αποτελέσματα αγώνων' },
  { tab: 'fixtures', href: publicAppHref('fixtures'), label: 'Πρόγραμμα αγώνων' },
  { tab: 'standings', href: publicAppHref('standings'), label: 'Βαθμολογία' },
  { tab: 'team', href: publicAppHref('team'), label: 'Παίκτες · Πρώτη ομάδα & Ακαδημία' },
  { tab: 'shop', href: publicAppHref('shop'), label: 'Επίσημο κατάστημα' },
  { tab: 'potm', href: publicAppHref('potm'), label: 'Παίκτης του μήνα · αποτελέσματα' },
  { tab: 'academy', href: publicAppHref('academy'), label: 'Ακαδημία' },
  { tab: 'events', href: publicAppHref('events'), label: 'Εκδηλώσεις' },
  { tab: 'about', href: publicAppHref('about'), label: 'Ο σύλλογος' },
  { tab: 'contact', href: publicAppHref('contact'), label: 'Επικοινωνία' },
] as const satisfies readonly { tab: MobileTab; href: string; label: string }[];

const aliases: Readonly<Record<string, MobileTab>> = {
  family: 'children', education_hub: 'hub', schedule: 'calendar',
  training: 'calendar', event: 'calendar', match: 'matches'
};

export function readMobileTab(value: unknown): MobileTab | null {
  return typeof value === 'string' && Object.hasOwn(TAB_NAMES, value)
    ? value as MobileTab : null;
}

export function guestRequestedTab(location: { pathname: string; search: string }): MobileTab {
  const raw = new URLSearchParams(location.search).get('tab') || location.pathname.split('/')[2];
  return readMobileTab(raw) ?? (raw && Object.hasOwn(aliases, raw) ? aliases[raw] ?? 'home' : 'home');
}

export function guestPublicLink(tab: MobileTab) {
  return GUEST_PUBLIC_LINKS.find(link => link.tab === tab) ?? null;
}

export function isGuestPublicTab(tab: MobileTab): boolean {
  return tab === 'home' || tab === 'more' || guestPublicLink(tab) !== null;
}

export const FAN_MEMBER_CHANNELS = {
  reels: 'Βίντεο συλλόγου',
  members: 'Κερκίδα',
  mine: 'Οι αναρτήσεις μου'
} as const;
export type FanMemberChannel = keyof typeof FAN_MEMBER_CHANNELS;

export function readFanMemberChannel(value: unknown): FanMemberChannel | null {
  return typeof value === 'string' && Object.hasOwn(FAN_MEMBER_CHANNELS, value)
    ? value as FanMemberChannel : null;
}

export type GuestMatchReturn = { slug: string; label: string };

export function guestMatchLoginHref(slug: string): string {
  return '/app/login?' + new URLSearchParams({ return_tab: 'matches', return_match: slug });
}

// Accept one canonical public match selection with no competing destinations.
// The login server still verifies the slug against the currently published fixture.
export function requestedMatchSlug(params: URLSearchParams): string | null {
  const slug = params.get('return_match');
  if (params.size !== 2 || params.get('return_tab') !== 'matches' || !validRosterSlug(slug) ||
      /^[0-9a-f]{24}$/.test(slug)) return null;
  return slug;
}

export function guestLoginHref(tab: MobileTab = 'home', channel: FanMemberChannel | null = null): string {
  const params = new URLSearchParams({ return_tab: tab });
  if (tab === 'home' && channel) params.set('return_channel', channel);
  return '/app/login?' + params;
}

// Only a verified Fan may resume a published match or a member feed channel.
// No raw URL or write operation can be resumed.
export function mobileAfterLogin(returnTab: unknown, role: unknown, currentRoleAvailable: boolean, returnChannel?: unknown, match?: GuestMatchReturn | null): string {
  const tab = readMobileTab(returnTab);
  const channel = readFanMemberChannel(returnChannel);
  if (match) {
    return currentRoleAvailable && role === 'fan' && tab === 'matches' && validRosterSlug(match.slug)
      ? publicAppHref('matches', { match: match.slug }) : '/app';
  }
  if (currentRoleAvailable && role === 'fan' && tab === 'home' && channel)
    return '/app?' + new URLSearchParams({ tab, channel });
  if (!currentRoleAvailable || !tab || !isMobileRole(role) || !allowedTabs(role).includes(tab) || tab === 'home')
    return '/app';
  return '/app?' + new URLSearchParams({ tab }).toString();
}

// A navigation hint only. The caller must pass the roles from the verified
// OTP response; this function never adds roles or requests a role switch.
export function roleCanResumeTab(returnTab: unknown, role: unknown): boolean {
  const tab = readMobileTab(returnTab);
  return tab !== null && isMobileRole(role) && allowedTabs(role).includes(tab);
}
