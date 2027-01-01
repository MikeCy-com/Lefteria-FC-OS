import type { PublicIconName } from '../public/icon-types.ts';

interface WorkspaceArea {
  title: string;
  icon: PublicIconName;
}

const overview = { title: 'Επισκόπηση', icon: 'home' } satisfies WorkspaceArea;
const football = { title: 'Αγωνιστικό', icon: 'shield' } satisfies WorkspaceArea;
const academy = { title: 'Ακαδημία', icon: 'academy' } satisfies WorkspaceArea;
const crm = { title: 'Παίκτες & εγγραφές', icon: 'users' } satisfies WorkspaceArea;
const marketing = { title: 'Marketing', icon: 'news' } satisfies WorkspaceArea;
const education = { title: 'Σχολή Ποδοσφαίρου', icon: 'academy' } satisfies WorkspaceArea;
const app = { title: 'Εφαρμογή & Επικοινωνία', icon: 'phone' } satisfies WorkspaceArea;
const configuration = { title: 'Διαχείριση & ρυθμίσεις', icon: 'file' } satisfies WorkspaceArea;

export const ADMIN_AREAS = {
  account: overview,
  zaevrox: { title: 'Zaevrox', icon: 'zap' },
  zev: { title: 'ZÆVROX', icon: 'shield' },
  footvers: { title: 'Οικονομικά FootVers', icon: 'scale' },
  profile: { title: 'Λογαριασμός', icon: 'users' },
  settings: configuration,
  club: configuration,
  staff: configuration,
  users: configuration,
  onboarding: configuration,
  pos: { title: 'POS & κατάστημα', icon: 'bag' },
  'shop-images': { title: 'Εικόνες ηλεκτρονικού καταστήματος', icon: 'bag' },
  finance: { title: 'Οικονομικά', icon: 'scale' },
  attendance: academy,
  drills: academy,
  'academy-methodology': academy,
  schedule: academy,
  documents: football,
  evaluations: football,
  groups: football,
  matches: football,
  territories: football,
  trials: football,
  'academy-office': crm,
  campaigns: marketing,
  leads: marketing,
  referrals: marketing,
  media: marketing,
  news: marketing,
  pages: marketing,
  sponsors: marketing,
  'website-contact': marketing,
  announcements: app,
  communications: app,
  'family-reports': app,
  hub: education,
  'hub-subscriptions': education,
  polls: app
} satisfies Record<string, WorkspaceArea>;

export type AdminWorkspaceId = keyof typeof ADMIN_AREAS;
