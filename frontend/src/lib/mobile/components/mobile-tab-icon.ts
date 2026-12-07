import type { MobileTab } from '../navigation.ts';
import type { MobileIconName } from './component-types.ts';

const tabIcons: Record<MobileTab, MobileIconName> = {
  home: 'home', calendar: 'calendar', matches: 'trophy', chat: 'messages',
  profile: 'user', notifications: 'bell', more: 'menu', social: 'members',
  financials: 'euro', reels: 'film', gamehub: 'gamepad', news: 'news',
  announcements: 'news', shop: 'bag', team: 'crest', teams: 'crest',
  squad: 'users', reports: 'chart', children: 'users', education: 'book', hub: 'book',
  traininghub: 'book', fixtures: 'calendar', standings: 'chart',
  predict: 'gamepad', potm: 'trophy', academy: 'crest', events: 'calendar',
  about: 'crest', contact: 'phone'
};

export function mobileTabIcon(tab: MobileTab): MobileIconName {
  return tabIcons[tab];
}
