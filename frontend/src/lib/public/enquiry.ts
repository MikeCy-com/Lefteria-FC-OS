import { academyGroupSegment, resolveAcademyGroup, validGroupSlug } from './academy-group-urls.ts';
import { buildAcademyTerritoryDirectory } from './academy-territory-directory.ts';
import type { PublicGroup, PublicOrganization } from './types';
import type { ShopProduct, ShopTicket } from './shop';

export const enquirySubjects = [
  { code: 'general', label: 'Γενική Ερώτηση' },
  { code: 'academy', label: 'Εγγραφή Ακαδημίας' },
  { code: 'tickets', label: 'Πληροφορίες Εισιτηρίων' },
  { code: 'partnership', label: 'Συνεργασία/Χορηγία' },
  { code: 'other', label: 'Άλλο' }
] as const;

export function contactRoute(params: URLSearchParams) {
  const team = params.get('team');
  const topic = params.get('topic') ?? (params.has('ticket_id') ? 'tickets' :
    params.has('group') ? 'academy' : params.has('product_id') ? 'general' : '');
  const organization = params.get('organization_id') ??
    (team === 'academy' || (team !== 'first_team' && topic === 'academy') ? 'lefteria_fc_academy' : 'lefteria_fc');
  return { organization, initialSubject: enquirySubjects.find(item => item.code === topic)?.label ?? '' };
}

// Changes within the form carry only a recipient and a public topic. References
// belong to the original owner. Neither the message nor sender enters the URL.
export function recipientHref(organization: PublicOrganization, topic: string) {
  const params = new URLSearchParams({ organization_id: organization });
  if (enquirySubjects.some(item => item.code === topic)) params.set('topic', topic);
  return '/contact?' + params + '#contact-compose';
}

export function academyTrialHref(group: PublicGroup) {
  return '/contact?organization_id=lefteria_fc_academy&topic=academy&group=' +
    encodeURIComponent(academyGroupSegment(group)) + '#contact-compose';
}

function academyTrialContext(group: PublicGroup) {
  const location = buildAcademyTerritoryDirectory([group]).cities[0];
  const details = [group.name, group.age_range, group.season, location?.name, location?.locations[0].name]
    .filter(Boolean).join(' · ');
  return 'Δοκιμαστικά — ' + details + ' (/academy/' + academyGroupSegment(group) + ')';
}

type Catalog = { products: ShopProduct[]; tickets: ShopTicket[] };
export function hasReference(params: URLSearchParams) {
  return params.has('group') || params.has('ticket_id') || params.has('product_id');
}

// Resolve a single selector against the same public projection that produced
// the link. Query strings are never used as message text or email addresses.
export function publishedReference(params: URLSearchParams, owner: PublicOrganization,
  groups: PublicGroup[], catalog: Catalog | null): string | null {
  const references = ['group', 'ticket_id', 'product_id'].flatMap(key =>
    params.getAll(key).map(value => ({ key, value })));
  if (references.length !== 1 || ['team', 'organization_id', 'topic'].some(key => params.getAll(key).length > 1)
      || contactRoute(params).organization !== owner) return null;
  const { key, value } = references[0];
  let reference: string;
  if (key === 'group') {
    if (owner !== 'lefteria_fc_academy' || !validGroupSlug(value)) return null;
    const group = resolveAcademyGroup(value, groups.filter(item => item.organization_id === owner));
    if (!group || !group.name?.trim() ||
        (value !== academyGroupSegment(group) && !group.public_slug_aliases?.includes(value))) return null;
    reference = academyTrialContext(group);
  } else {
    if (!catalog || !value || value.length > 128) return null;
    const ticket = key === 'ticket_id';
    const items = (ticket ? catalog.tickets : catalog.products)
      .filter(item => item.id === value && item.organization_id === owner);
    if (items.length !== 1 || !items[0].name.trim()) return null;
    reference = (ticket ? 'Εισιτήριο' : 'Προϊόν') + ' — ' + items[0].name + ' (' + items[0].id + ')';
  }
  return reference.length <= 640 && !/[\p{Cc}]/u.test(reference) ? reference : null;
}

export function enquiryMessage(reference: string | null, message: string) {
  const prefix = reference ? reference + '\n\n' : '';
  return { body: prefix + message.trim(), limit: 2000 - prefix.length };
}
