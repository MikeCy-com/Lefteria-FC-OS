import type { PublicIconName } from '../public/icon-types.ts';

interface WorkspaceArea {
  title: string;
  icon: PublicIconName;
}

const overview = { title: 'Διαχείριση συλλόγου', icon: 'home' } satisfies WorkspaceArea;
const football = { title: 'Αγωνιστικό', icon: 'shield' } satisfies WorkspaceArea;
const academy = { title: 'Ακαδημία', icon: 'academy' } satisfies WorkspaceArea;
const crm = { title: 'Παίκτες & εγγραφές', icon: 'users' } satisfies WorkspaceArea;
const website = { title: 'Ιστοσελίδα & περιεχόμενο', icon: 'news' } satisfies WorkspaceArea;
const app = { title: 'Εφαρμογή & HUB', icon: 'phone' } satisfies WorkspaceArea;
const configuration = { title: 'Διαχείριση & ρυθμίσεις', icon: 'file' } satisfies WorkspaceArea;

export const ADMIN_AREAS = {
  account: overview,
  profile: { title: 'Λογαριασμός', icon: 'users' },
  settings: configuration,
  club: configuration,
  staff: configuration,
  users: configuration,
  onboarding: configuration,
  pos: { title: 'POS & κατάστημα', icon: 'bag' },
  finance: { title: 'Οικονομικά', icon: 'scale' },
  attendance: academy,
  drills: academy,
  schedule: academy,
  documents: football,
  evaluations: football,
  groups: football,
  matches: football,
  territories: football,
  trials: football,
  'academy-office': crm,
  campaigns: crm,
  leads: crm,
  referrals: crm,
  media: website,
  news: website,
  pages: website,
  sponsors: website,
  announcements: app,
  communications: app,
  hub: app,
  'hub-subscriptions': app,
  polls: app
} satisfies Record<string, WorkspaceArea>;

export type AdminWorkspaceId = keyof typeof ADMIN_AREAS;
