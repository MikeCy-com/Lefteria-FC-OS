import { menuTabs, primaryTabs, tabNameFor, type MobileRole, type MobileTab } from './navigation.ts';
import { GUEST_PRIMARY_TABS, GUEST_PUBLIC_LINKS } from './guest-navigation.ts';

export interface MobileSectionGroup {
  readonly id: string;
  readonly title: string;
  readonly tabs: readonly MobileTab[];
  /** The existing Fan community inbox is a view of Home, not another role/tab. */
  readonly communityMessages?: boolean;
}

const groups = [
  { id: 'team', title: 'Ομάδα & πρόγραμμα', tabs: ['calendar', 'team', 'teams', 'matches', 'fixtures', 'standings', 'squad', 'reports'] },
  { id: 'learning', title: 'Σχολή Ποδοσφαίρου', tabs: ['traininghub', 'hub', 'education'] },
  { id: 'communication', title: 'Εφαρμογή & Επικοινωνία', tabs: ['chat', 'announcements', 'notifications', 'social'] },
  { id: 'family', title: 'Οικογένεια', tabs: ['children', 'notifications'] },
  { id: 'club', title: 'Νέα & συμμετοχή', tabs: ['news', 'events', 'gamehub', 'predict', 'potm', 'reels'] },
  { id: 'services', title: 'Υπηρεσίες μελών', tabs: ['financials', 'shop'] },
  { id: 'information', title: 'Ο σύλλογος', tabs: ['academy', 'about', 'contact'] }
] as const satisfies readonly MobileSectionGroup[];

export function sectionLabelFor(tab: MobileTab, role?: MobileRole): string {
  return tab === 'notifications' && role === 'fan' ? 'Προσκλήσεις οικογένειας' : tabNameFor(tab, role);
}

const descriptions: Partial<Record<MobileTab, string>> = {
  calendar: 'Προπονήσεις, αγώνες και εκδηλώσεις',
  team: 'Παίκτες, προπονητές και δραστηριότητες',
  teams: 'Οι ομάδες και τα τμήματά σου',
  matches: 'Το πρόγραμμα και οι αγώνες της ομάδας',
  fixtures: 'Ημερομηνίες και ώρες αγώνων',
  standings: 'Η πορεία στο πρωτάθλημα',
  squad: 'Ρόστερ και ατομική ανατροφοδότηση παικτών',
  reports: 'Οι αναφορές της ομάδας σου',
  traininghub: 'Μαθήματα, κουίζ, Football IQ και πρόοδος',
  education: 'Εκπαιδευτικό υλικό',
  chat: 'Συζητήσεις και επικοινωνία',
  announcements: 'Ενημερώσεις από τον σύλλογο',
  notifications: 'Όλες οι ενημερώσεις σου',
  social: 'Αναρτήσεις και νέα της κοινότητας',
  children: 'Ομάδες και ρυθμίσεις παιδιών',
  news: 'Άρθρα και ιστορίες του συλλόγου',
  events: 'Οι εκδηλώσεις του συλλόγου',
  gamehub: 'Παιχνίδια και συμμετοχή',
  predict: 'Οι δικές σου προβλέψεις',
  potm: 'Ψηφοφορία και αποτελέσματα',
  reels: 'Βίντεο και στιγμές του συλλόγου',
  financials: 'Χρεώσεις και πληρωμές',
  shop: 'Το επίσημο κατάστημα',
  academy: 'Γνώρισε την ακαδημία',
  about: 'Η ιστορία και η ταυτότητά μας',
  contact: 'Πώς θα μας βρεις'
};

export function sectionDescriptionFor(tab: MobileTab, role?: MobileRole): string {
  if (tab === 'financials' && role === 'parent') return 'Χρεώσεις, πληρωμές, τιμολόγια και αποδείξεις';
  if (tab === 'traininghub' && role === 'fan') return 'Μαθήματα, Football IQ, πρόοδος και συνδρομές';
  if (tab === 'hub') return role === 'parent' ? 'Η εκπαιδευτική διαδρομή του γονέα'
    : role === 'player' ? 'Προσωπικά μαθήματα και καθοδήγηση' : 'Εκπαιδευτικό υλικό και συνδρομές';
  if (tab === 'notifications' && role === 'fan') return 'Προσκλήσεις και οικογενειακή σύνδεση';
  return descriptions[tab] ?? '';
}

// The rail, drawer and directory all resolve old names to the same entry.
export function schoolSearchTerms(tab: MobileTab, role?: MobileRole): string {
  const aliases = 'Σχολή Ποδοσφαίρου Football School Training Hub';
  if (tab === 'hub' && role === 'parent') return aliases;
  if (tab !== 'traininghub') return '';
  if (role === 'player') return aliases + ' Εκπαίδευση παίκτη προσωπικά μαθήματα τάξη κουίζ καθοδήγηση';
  if (role === 'fan') return aliases + ' Εκπαίδευση συνδρομές ενδιαφέρον συνδρομής μαθήματα κουίζ';
  return '';
}

// Keep alternate wording from the destination searchable without adding menu items.
function taskTerms(tab: MobileTab, role?: MobileRole): string {
  if (tab === 'children' && role === 'parent') return 'οικογενειακές ρυθμίσεις παίκτες';
  return schoolSearchTerms(tab, role);
}

function groupTabs(tabs: readonly MobileTab[], role?: MobileRole, communityMessages = false): MobileSectionGroup[] {
  const allowed = new Set(tabs);
  return groups.map(group => ({
    id: group.id,
    title: group.title,
    tabs: group.tabs.filter(tab => allowed.has(tab))
      .filter(tab => tab !== 'notifications' || (group.id === 'family') === (role === 'fan')),
    ...(group.id === 'communication' && communityMessages ? { communityMessages: true } : {})
  })).filter(group => group.tabs.length > 0 || group.communityMessages);
}

/** Derive every destination from the verified active role; grouping grants no access. */
export function mobileSectionGroups(role: MobileRole, surface: 'directory' | 'desktop' = 'directory'): MobileSectionGroup[] {
  const primary = primaryTabs(role);
  const tabs = menuTabs(role).filter(tab => tab !== 'home' && tab !== 'profile' && tab !== 'more'
    && (surface === 'directory' || !primary.includes(tab) && tab !== 'notifications'));
  return groupTabs(tabs, role, role === 'fan' && surface === 'directory');
}

/** Anonymous navigation is built only from the public guest catalogue. */
export function guestSectionGroups(): MobileSectionGroup[] {
  return groupTabs(GUEST_PUBLIC_LINKS.map(link => link.tab).filter(tab => !GUEST_PRIMARY_TABS.includes(tab)));
}

export function normalizeSectionQuery(value: string): string {
  return value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('el-CY').replace(/ς/g, 'σ').trim();
}

/** Search is in-memory and searches only the already-permitted groups. */
export function filterSectionGroups(sections: readonly MobileSectionGroup[], query: string, role?: MobileRole): MobileSectionGroup[] {
  const terms = normalizeSectionQuery(query).split(/\s+/).filter(Boolean);
  if (!terms.length) return sections.map(group => ({ ...group, tabs: [...group.tabs] }));
  const matches = (text: string) => {
    const normalized = normalizeSectionQuery(text);
    return terms.every(term => normalized.includes(term));
  };
  return sections.map(group => ({
    ...group,
    tabs: group.tabs.filter(tab => matches([group.title, sectionLabelFor(tab, role), sectionDescriptionFor(tab, role), taskTerms(tab, role)].join(' '))),
    communityMessages: group.communityMessages && matches(group.title + ' Μηνύματα Επαφές κοινότητας')
  })).filter(group => group.tabs.length > 0 || group.communityMessages);
}

export function sectionDestinationCount(sections: readonly MobileSectionGroup[]): number {
  return sections.reduce((count, group) => count + group.tabs.length + Number(!!group.communityMessages), 0);
}

/** When no menu label matches, reuse the directory's vocabulary without adding destinations. */
export function menuTaskMatches(role: MobileRole, visible: readonly MobileTab[], query: string): MobileTab[] {
  const groups = filterSectionGroups(mobileSectionGroups(role), query, role);
  const found = new Set(groups.flatMap(group => group.tabs));
  return visible.filter(tab => found.has(tab));
}
