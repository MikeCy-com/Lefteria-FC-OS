export type MobileRole = 'fan' | 'player' | 'parent' | 'coach' | 'management';

export const ROLE_NAMES = {
  parent: 'Γονέας', player: 'Παίκτης', coach: 'Προπονητής',
  management: 'Διοίκηση', fan: 'Φίλαθλος'
} as const satisfies Record<MobileRole, string>;

export const TAB_NAMES = {
  home: 'Αρχική', calendar: 'Πρόγραμμα', matches: 'Αγώνες', chat: 'Μηνύματα',
  profile: 'Προφίλ', notifications: 'Ειδοποιήσεις', more: 'Ενότητες συλλόγου',
  social: 'Lefteria', financials: 'Οικονομικά', reels: 'Στιγμές', gamehub: 'Παιχνίδια',
  news: 'Νέα', announcements: 'Ανακοινώσεις', shop: 'Κατάστημα', team: 'Ομάδα & Ακαδημία',
  teams: 'Ομάδες', squad: 'Ρόστερ', reports: 'Αναφορές', children: 'Παιδιά', education: 'Εκπαίδευση', hub: 'Εκπαίδευση', traininghub: 'Training Hub', fixtures: 'Πρόγραμμα αγώνων',
  standings: 'Βαθμολογία', predict: 'Προβλέψεις', potm: 'Παίκτης του μήνα',
  academy:'Ακαδημία', events:'Εκδηλώσεις', about:'Ο σύλλογος', contact:'Επικοινωνία'
} as const;

export type MobileTab = keyof typeof TAB_NAMES;

/** The coach's original, unqualified squad URL opens the feedback workspace. */
export function tabNameFor(tab: MobileTab, role?: MobileRole | null): string {
  if (role === 'parent' && tab === 'hub') return 'Εκπαίδευση γονέων';
  if (role === 'player' && tab === 'hub') return 'Εκπαίδευση παίκτη';
  if (role === 'fan' && tab === 'hub') return 'Εκπαίδευση & συνδρομές';
  if (role === 'player' && tab === 'team') return 'Ομάδα';
  return tab === 'squad' && role === 'coach' ? 'Καθοδήγηση' : TAB_NAMES[tab];
}

export interface MobileRoleDefinition {
  readonly label: string;
  readonly defaultTab: MobileTab;
  readonly primaryTabs: readonly MobileTab[];
  readonly allowedTabs: readonly MobileTab[];
}

const commonTabs = ['home', 'profile', 'notifications', 'more'] as const;
const memberTabs = ['calendar', 'matches', 'chat', 'announcements', 'social'] as const;

// Only the active role contributes navigation. Other identities require an
// explicit switch. These affordances do not replace server authorization.
export const MOBILE_ROLE_DEFINITIONS = {
  fan: {
    label: ROLE_NAMES.fan,
    defaultTab: 'home',
    primaryTabs: ['home', 'matches', 'gamehub', 'shop'],
    allowedTabs: [...commonTabs, 'matches', 'gamehub', 'news', 'shop', 'team', 'fixtures', 'standings', 'predict', 'potm', 'hub', 'traininghub','academy','events','about','contact']
  },
  player: {
    label: ROLE_NAMES.player,
    defaultTab: 'home',
    primaryTabs: ['home', 'calendar', 'traininghub', 'team', 'profile'],
    allowedTabs: [...commonTabs, ...memberTabs, 'shop', 'hub', 'traininghub', 'team']
  },
  parent: {
    label: ROLE_NAMES.parent,
    defaultTab: 'home',
    primaryTabs: ['home', 'calendar', 'announcements', 'chat', 'financials'],
    allowedTabs: [...commonTabs, ...memberTabs, 'children', 'hub', 'financials']
  },
  coach: {
    label: ROLE_NAMES.coach,
    defaultTab: 'home',
    primaryTabs: ['home', 'calendar', 'squad', 'chat', 'matches'],
    allowedTabs: [...commonTabs, ...memberTabs, 'squad', 'reports']
  },
  management: {
    label: ROLE_NAMES.management,
    defaultTab: 'home',
    primaryTabs: ['home', 'calendar', 'teams', 'financials', 'chat'],
    allowedTabs: [...commonTabs, ...memberTabs, 'teams', 'financials']
  }
} as const satisfies Record<MobileRole, MobileRoleDefinition>;

const legacyTabAliases: Readonly<Partial<Record<string, MobileTab>>> = {
  education_hub: 'hub', schedule: 'calendar', training: 'calendar', event: 'calendar', match: 'matches',
  parent: 'home', player: 'home', coach: 'home', management: 'home'
};

export function isMobileRole(value: unknown): value is MobileRole {
  return typeof value === 'string' && Object.hasOwn(MOBILE_ROLE_DEFINITIONS, value);
}

export function primaryTabs(role: MobileRole): readonly MobileTab[] {
  return MOBILE_ROLE_DEFINITIONS[role].primaryTabs;
}

export function allowedTabs(role: MobileRole): readonly MobileTab[] {
  return MOBILE_ROLE_DEFINITIONS[role].allowedTabs;
}

// Keep both URLs addressable. When this role can open the learning journey,
// its classroom or subscriptions are a view inside that same School entry.
export function menuTabFor(tab: MobileTab, role: MobileRole): MobileTab {
  return tab === 'hub' && allowedTabs(role).includes('traininghub') ? 'traininghub' : tab;
}

export function menuTabs(role: MobileRole): readonly MobileTab[] {
  return allowedTabs(role).filter(tab => menuTabFor(tab, role) === tab);
}

export function canComposePost(role: MobileRole): boolean {
  // Parent mode has no composer, even when a separate fan identity is available.
  // This is a capability; the player's composer is contextual, not a primary tab.
  return role === 'fan' || role === 'player';
}

export function isParentEducationAlias(value: string | null | undefined) {
  return value === 'hub' || value === 'education' || value === 'education_hub';
}

export function normalizeTab(rawTab: string | null | undefined, role: MobileRole): MobileTab {
  const fallback = MOBILE_ROLE_DEFINITIONS[role].defaultTab;
  if (!rawTab) return fallback;
  if (role === 'parent' && isParentEducationAlias(rawTab)) return 'hub';
  // Preserve the old family-settings URL without granting another role access.
  if (rawTab === 'family') return role === 'parent' ? 'children' : fallback;
  const candidate = role === 'fan' && (rawTab === 'social' || rawTab === 'reels')
    ? 'home'
    : legacyTabAliases[rawTab] ?? rawTab;
  return allowedTabs(role).find((tab) => tab === candidate) ?? fallback;
}

export function tabFromLocation(
  location: { readonly pathname: string; readonly search: string },
  role: MobileRole
): MobileTab {
  // Only application URLs may supply mobile navigation intent.
  if (location.pathname !== '/app' && !location.pathname.startsWith('/app/')) {
    return MOBILE_ROLE_DEFINITIONS[role].defaultTab;
  }
  const query = new URLSearchParams(location.search);
  const segment = location.pathname.split('/')[2];
  // An empty query falls back to the path; an invalid nonempty query goes home.
  return normalizeTab(query.get('tab') || segment, role);
}

export type CalendarDeepLink = { readonly kind: 'match' | 'training' | 'event'; readonly id: string };

/** Preserve a calendar event identity when legacy app links resolve to a tab. */
export function calendarDeepLinkFromLocation(
  location: { readonly pathname: string; readonly search?: string }
): CalendarDeepLink | null {
  const parts = location.pathname.split('/');
  if (parts[1] !== 'app' || parts.length !== 4) return null;
  const kind = parts[2];
  if (kind !== 'match' && kind !== 'training' && kind !== 'event') return null;
  let id: string;
  try { id = decodeURIComponent(parts[3]); } catch { return null; }
  if (!/^[A-Za-z0-9_-]{1,128}$/.test(id)) return null;
  const requestedTab = new URLSearchParams(location.search ?? '').get('tab');
  if (requestedTab && normalizeTab(requestedTab, 'player') !== normalizeTab(kind, 'player')) return null;
  return { kind, id };
}

export function bottomTabFor(activeTab: string, role: MobileRole): MobileTab | null {
  return primaryTabs(role).find((tab) => tab === activeTab) ?? null;
}


// Public screens stay inside the app. A route is never an authorization grant.
export const PUBLIC_APP_TABS = ['news','matches','fixtures','standings','team','shop','potm','academy','events','about','contact'] as const;
export type PublicAppTab=typeof PUBLIC_APP_TABS[number];
export function isPublicAppTab(tab:unknown):tab is PublicAppTab {
  return typeof tab==='string'&&(PUBLIC_APP_TABS as readonly string[]).includes(tab);
}
export function publicAppHref(tab:PublicAppTab,parameters:Record<string,string>={}):string {
  const query=new URLSearchParams({tab});
  for(const key of ['article','match','organization_id','page','catalog','when']){
    const value=parameters[key];
    if(typeof value==='string'&&value.length<=(key==='match'?400:210))query.set(key,value);
  }
  if(tab==='news'&&query.has('article')&&parameters.list_scope==='all')query.set('list_scope','all');
  return '/app?'+query.toString();
}

function singleParam(query:URLSearchParams,key:string){
  const values=query.getAll(key);
  return values.length===1?values[0]:null;
}

// The original list is a return destination only. It never selects the article owner.
export function publicNewsContext(query:URLSearchParams):Record<string,string>{
  const context:Record<string,string>={};
  const page=singleParam(query,'page');
  if(page&&/^[1-9][0-9]{0,3}$/.test(page)&&Number(page)<=1667)context.page=page;
  if(singleParam(query,'list_scope')==='all')context.list_scope='all';
  return context;
}

export function publicRetryHref(tab:PublicAppTab,query:URLSearchParams):string{
  const parameters:Record<string,string>={};
  const owner=singleParam(query,'organization_id');
  if(owner==='lefteria_fc'||owner==='lefteria_fc_academy')parameters.organization_id=owner;
  else if(query.has('organization_id'))return publicAppHref(tab);
  if(tab==='news'){
    Object.assign(parameters,publicNewsContext(query));
    const article=singleParam(query,'article');
    if(article&&article.length<=210)parameters.article=article;
  }else if(tab==='shop'&&singleParam(query,'catalog')==='merchandise'){
    parameters.catalog='merchandise';
  }else if(tab==='events'){
    const when=singleParam(query,'when');
    if(when==='past'||when==='all')parameters.when=when;
  }
  return publicAppHref(tab,parameters);
}
export function fanPublicDestination(tab: string, role: MobileRole | null): string | null {
  return role==='fan'&&isPublicAppTab(tab)&&tab!=='potm'?publicAppHref(tab):null;
}

// A secondary destination may highlight its *own* parent section, but never
// borrow another role's tab. A header destination is selected only when the
// active role explicitly includes it in primary navigation (the player profile).
const CONTEXTUAL_PRIMARY_TABS: Readonly<Partial<Record<MobileRole, Partial<Record<MobileTab, MobileTab>>>>> = {
  fan: {team:'matches', fixtures:'matches', standings:'matches', potm:'gamehub', predict:'gamehub'},
  player: {hub:'traininghub'},
  parent: {children:'home', hub:'home'},
  coach: {announcements:'chat'},
  management: {matches:'calendar', announcements:'chat'}
};

export function contextualBottomTabFor(activeTab: MobileTab, role: MobileRole): MobileTab | null {
  const direct = bottomTabFor(activeTab, role);
  if (direct) return direct;
  if (!allowedTabs(role).includes(activeTab)) return null;
  const contextual = CONTEXTUAL_PRIMARY_TABS[role]?.[activeTab];
  return contextual && primaryTabs(role).includes(contextual) ? contextual : null;
}

// Desktop exposes more of the verified active role's navigation without
// changing the role's capabilities. Header account actions stay in the header.
export function desktopSecondaryTabs(role: MobileRole): readonly MobileTab[] {
  const primary = primaryTabs(role);
  return menuTabs(role).filter(tab => !primary.includes(tab) && tab !== 'profile' && tab !== 'notifications');
}

// Hash-only jumps keep the same form mounted. For a document unload the
// browser supplies the prompt after cancellation, so never show a second one.
export function protectSchoolAnswers(
  navigation: Pick<import('@sveltejs/kit').BeforeNavigate, 'from' | 'to' | 'willUnload' | 'type' | 'cancel'>,
  mayDiscard: () => boolean
) {
  const from = navigation.from?.url, to = navigation.to?.url;
  if (!navigation.willUnload && from && to && from.origin === to.origin &&
    from.pathname === to.pathname && from.search === to.search) return;
  if (navigation.type === 'leave' || !mayDiscard()) navigation.cancel();
}

export function confirmDiscardSchoolAnswers() {
  return window.confirm('Να φύγεις από το κουίζ; Οι απαντήσεις που δεν υπέβαλες θα χαθούν.');
}
