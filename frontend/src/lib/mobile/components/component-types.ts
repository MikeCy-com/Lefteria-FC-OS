import type { MobileRole } from '../navigation.ts';

export type RememberDays = null | 30 | 60 | 90;
export type MobileLoginStep = 'phone' | 'otp' | 'choose_role' | 'fan_register';
export type UiAction = void | Promise<void>;

export interface MobileIdentityOption {
  role: MobileRole;
  name: string;
}

export interface FanRegistrationForm {
  firstName: string;
  lastName: string;
  phone: string;
  birthday: string;
}

export interface OrganizationOption {
  id: string;
  name: string;
}

export type MobileIconName = 'target' | 'star' | 'clock' | 'settings' | 'book' | 'bag' | 'gamepad' | 'close' | 'film' | 'news' | 'crest' | 'chart' | 'home' | 'calendar' | 'users' | 'messages' | 'menu' |
  'bell' | 'user' | 'plus' | 'chevron' | 'arrow' | 'phone' | 'shield' | 'trophy' |
  'search' | 'refresh' | 'cart' | 'wallet' | 'euro' | 'members' | 'grid' | 'back' | 'check';
