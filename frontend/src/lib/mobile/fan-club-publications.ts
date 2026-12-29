import type { PublicArticle, PublicOrganization } from '../public/types.ts';
import type { PublicSections } from '../public/sections-types.ts';
import { publicLogoUrl } from './club-branding.ts';
import { articlePublicSlug } from '../public/content.ts';

export const FAN_PUBLICATION_LABELS = {
  story: 'Νέα', announcement: 'Ανακοινώσεις', photo: 'Φωτογραφίες', sponsor: 'Χορηγοί', product: 'Κατάστημα', event: 'Εκδηλώσεις'
} as const;

export type FanPublicationKind = keyof typeof FAN_PUBLICATION_LABELS;

/** Return only to the public feed, never a private community destination. */
export function fanPublicationBackHref(params: Pick<URLSearchParams, 'get'>): string | null {
  const channel = params.get('channel');
  if (!params.get('publication') || channel === 'members' || channel === 'mine') return null;
  const query = new URLSearchParams({tab:'home'});
  if (channel && Object.hasOwn(FAN_PUBLICATION_LABELS,channel)) query.set('channel',channel);
  return '/app?' + query.toString();
}

export type FanPublication = {
  owner: PublicOrganization;
  kind: FanPublicationKind;
  id: string;
  articleSlug?: string;
  title: string;
  summary: string | null;
  image: string | null;
  date: string | null;
  website: string | null;
  priceEur?:number;
  inStock?:boolean;
  sizes?:string[];
  location?:string|null;
};

export type FanPublishingScope = {
  owner: PublicOrganization;
  articles: PublicArticle[] | null;
  sections: PublicSections | null;
};

export type FanPublishingFeed = {
  items: FanPublication[];
  partial: boolean;
  mix?: import('./fan-feed-mix.ts').MixPolicy | null;
};

const clean = (value: unknown, length: number) =>
  typeof value === 'string' && value.trim() && value.length <= length ? value.trim() : null;

function website(value: string | null) {
  try {
    const url = new URL(value ?? '');
    return ['http:', 'https:'].includes(url.protocol) && !url.username && !url.password ? url.href : null;
  } catch { return null; }
}

/** Display a sponsor's external domain as information without creating an app exit. */
export function sponsorWebsiteLabel(value: string | null): string | null {
  try {
    const url = new URL(value ?? '');
    if (!['http:', 'https:'].includes(url.protocol) || url.username || url.password) return null;
    return url.hostname.replace(/^www\./i, '');
  } catch { return null; }
}

export function publicationKey(item: Pick<FanPublication, 'kind' | 'owner' | 'id'>) {
  return [item.kind, item.owner, item.id].join(':');
}

/** Public product facts are optional; unknown values must not become free,
 * in-stock products or invented size options. No checkout authority here. */
export function publicProductFacts(price:unknown,inStock:unknown,sizes:unknown){
  const value=typeof price==='number'?price:
    typeof price==='string'&&/^\d+(?:\.\d+)?$/.test(price.trim())?Number(price.trim()):NaN;
  return {priceEur:Number.isFinite(value)&&value>=0?value:undefined,
    inStock:typeof inStock==='boolean'?inStock:undefined,
    sizes:Array.isArray(sizes)?[...new Set(sizes.flatMap(size=>
      typeof size==='string'&&size.trim()&&size.trim().length<=30&&!/[\u0000-\u001f\u007f]/.test(size)
        ?[size.trim()]:[]))].slice(0,20):[]};
}

export function projectFanPublications(scopes: FanPublishingScope[]): FanPublishingFeed {
  const dated: FanPublication[] = [];
  const partners: FanPublication[] = [];
  const products: FanPublication[] = [];
  const seen = new Set<string>();
  let partial = false;

  for (const { owner, articles, sections } of scopes) {
    const add = (target: FanPublication[], kind: FanPublicationKind,
      row: {id: string; organization_id: string}, title: string, summary: string | null,
      image: string | null, date: string | null = null, link: string | null = null, articleSlug?: string) => {
      if (row.organization_id !== owner || !clean(row.id, 128) || !clean(title, 300)) return;
      const item = { owner, kind, id: row.id, title: title.trim(), summary: clean(summary, 12000),
        image: publicLogoUrl(image), date: date && Number.isFinite(Date.parse(date)) ? date : null,
        website: website(link),articleSlug };
      const key = publicationKey(item);
      if (seen.has(key) || (kind === 'photo' && !item.image)) return;
      seen.add(key);
      target.push(item);
    };

    if (articles === null) partial = true;
    for (const row of articles ?? []) {
      // Only already-public articles can become fan announcements. App/group announcements stay private.
      const category=(row.category??'').trim().normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase();
      const kind=['ανακοινωση','ανακοινωσεις','announcement','announcements'].includes(category)?'announcement':'story';
      add(dated, kind, row, row.title, row.excerpt, row.image_url, row.created_at, null, articlePublicSlug(row) ?? undefined);
    }

    if (sections?.organization_id !== owner) {
      partial = true;
      continue;
    }
    for (const row of sections.gallery)
      add(dated, 'photo', row, row.title, row.description, row.image_url, row.created_at);
    for (const row of [...sections.sponsors].sort((a,b) => Number(a.display_order)-Number(b.display_order)))
      add(partners, 'sponsor', row, row.name, row.description, publicLogoUrl(row.banner_url) ?? row.logo_url, null, row.website);
    for (const row of sections.products){
      const before=products.length;
      add(products, 'product', row, row.name, row.description, row.image_url);
      if(products.length>before){
        const facts=publicProductFacts(row.price,row.in_stock,row.sizes);
        const item=products.at(-1)!;
        if(facts.priceEur!==undefined)item.priceEur=facts.priceEur;
        if(facts.inStock!==undefined)item.inStock=facts.inStock;
        item.sizes=facts.sizes;
      }
    }
    for(const row of sections.events??[]){
      const before=dated.length;
      add(dated,'event',row,row.title,row.description,row.cover_image_url,row.start_at);
      if(dated.length>before)dated.at(-1)!.location=clean(row.location,300);
    }
  }

  dated.sort((a,b) => (b.date ? Date.parse(b.date) : 0) - (a.date ? Date.parse(a.date) : 0));
  const items: FanPublication[] = [];
  // Keep the latest editorial pieces together and weave in real partner and shop publications.
  const length = Math.max(Math.ceil(dated.length / 3), partners.length, products.length);
  for (let index = 0; index < length; index++) {
    items.push(...dated.slice(index * 3, index * 3 + 3));
    if (partners[index]) items.push(partners[index]);
    if (products[index]) items.push(products[index]);
  }
  return { items, partial };
}
