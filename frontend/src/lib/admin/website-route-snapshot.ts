import { nativeEditorialPublicPath, NATIVE_SECTION_CATALOG, type NativeEditorialRegion } from '../public/website-pages';
import type { PublicOrganization } from '../public/types';
import { managedWebsiteMediaUrl } from './website-media-upload';
import { publishedMediaUrl } from './published-media';

const tags = new Set(('div span p section article aside nav main header footer h1 h2 h3 h4 h5 h6 ' +
  'a button label img picture figure figcaption ul ol li dl dt dd b strong em i small time br hr ' +
  'details summary fieldset legend input select option textarea ' +
  'table caption thead tbody tfoot tr th td svg g path rect circle line polyline polygon title').split(' '));

function stripActions(source:Element) {
  // Preserve form layout without a destination, values or interactive controls.
  for (const form of source.querySelectorAll('form')) {
    const box = form.ownerDocument.createElement('div');
    box.className = form.className;
    box.append(...form.childNodes);
    form.replaceWith(box);
  }
  for (const node of [source,...source.querySelectorAll('*')]) {
    if (!tags.has(node.localName) || (node.localName==='input' && node.getAttribute('type')==='hidden')) {
      node.remove();
      continue;
    }
    if (node.localName==='textarea') node.textContent='';
    for (const attr of Array.from(node.attributes)) {
      if (node.localName==='input' && attr.name==='type' && /^(?:checkbox|radio|text|number|email|tel|date|search)$/.test(attr.value)) continue;
      if (node.localName==='img' && attr.name==='src' &&
          (managedWebsiteMediaUrl(attr.value) || publishedMediaUrl(attr.value))) continue;
      if (attr.name==='style' && !/url\s*\(|@import/i.test(attr.value)) continue;
      if (!/^(?:id|class|lang|alt|width|height|role|hidden|viewBox|d|fill|stroke|colspan|rowspan|aria-[\w-]+|data-[\w-]+)$/.test(attr.name))
        node.removeAttribute(attr.name);
    }
    if (node.localName==='img') node.setAttribute('referrerpolicy','no-referrer');
  }
  return source;
}

export type RouteSnapshot = {
  owner:PublicOrganization;
  region:NativeEditorialRegion;
  source:Element;
  styles:Element[];
  selector:string;
};

export async function readRouteSnapshot(owner:PublicOrganization, region:NativeEditorialRegion,
  signal:AbortSignal):Promise<RouteSnapshot> {
  const path = NATIVE_SECTION_CATALOG[region] && nativeEditorialPublicPath(region, owner);
  if (!path) throw new Error('Unsupported public route');
  const response = await fetch(path, {
    mode:'same-origin', credentials:'omit', cache:'no-store', redirect:'error', referrerPolicy:'no-referrer',
    headers:{Accept:'text/html'}, signal
  });
  if (response.status!==200 || response.redirected || !response.headers.get('content-type')?.startsWith('text/html'))
    throw new Error('Public route unavailable');

  // A template keeps resource-bearing elements inert during parsing. Retain
  // only the approved root and styles, never scripts or serialized page data.
  const template = document.createElement('template');
  template.innerHTML = await response.text();
  signal.throwIfAborted();
  const roots = template.content.querySelectorAll('.public-site');
  const root = roots[0];
  if (roots.length!==1 || root.getAttribute('data-organization')!==owner)
    throw new Error('Unexpected public organization');
  const selector = region==='canonical-home-sections' ? '.club-home-inner' :
    region.startsWith('canonical-team-') ? '#public-main' : '[data-native-flow="'+region+'"]';
  if (root.querySelectorAll(selector).length!==1) throw new Error('Expected native layout unavailable');

  const styles:Element[] = [];
  for (const style of template.content.querySelectorAll('style,link[rel="stylesheet"]')) {
    if (root.contains(style)) continue;
    if (style.localName==='style') {
      const css = document.createElement('style');
      css.textContent=style.textContent;
      styles.push(css);
    } else {
      const href = new URL(style.getAttribute('href') ?? '', response.url || location.href);
      if (href.origin!==location.origin || href.username || href.password || !href.pathname.endsWith('.css')) continue;
      const link = document.createElement('link');
      link.rel='stylesheet';
      link.href=href.href;
      link.referrerPolicy='no-referrer';
      styles.push(link);
    }
  }
  root.remove();
  return {owner,region,source:stripActions(root),styles,selector};
}

export function paintRouteSnapshot(doc:Document, snapshot:RouteSnapshot, published:boolean,
  order:readonly {id:string;enabled:boolean}[], editorial:Element|null) {
  const {region,source,selector}=snapshot;
  const missing:string[]=[];
  // Clone for both modes. Draft order and blocks never mutate the original.
  const copy = doc.importNode(source,true);
  const root = copy.querySelector(selector);
  if (!root) throw new Error('Native layout unavailable');
  if (!published) {
    const nodes = new Map(Array.from(root.querySelectorAll<HTMLElement>('[data-native-section]'),
      node => [node.dataset.nativeSection, node]));
    const columns = nodes.get('match-center')?.querySelector('.centre-columns');
    const ordered = order.filter(row => row.enabled).map(row => row.id);
    const adjacent = ordered.includes('match-center') && ordered.indexOf('standings')===ordered.indexOf('match-center')+1;
    columns?.classList.toggle('with-standings',adjacent && nodes.has('standings'));
    for (const node of nodes.values()) node.remove();
    if (editorial) {
      const section = nodes.get('editorial') ?? doc.createElement('section');
      section.dataset.nativeSection='editorial';
      if (region.startsWith('canonical-team-')) section.classList.add('public-section','team-cms-region');
      if (region==='canonical-news-sections') section.classList.add('public-section','news-cms-region');
      section.replaceChildren(stripActions(doc.importNode(editorial,true)));
      nodes.set('editorial',section);
    } else nodes.delete('editorial');
    for (const id of ordered) {
      if (id==='hero') continue;
      const node=nodes.get(id);
      if (!node) {
        if (id!=='editorial') missing.push(NATIVE_SECTION_CATALOG[region]?.find(row => row.id===id)?.label ?? id);
        continue;
      }
      if (id==='standings') node.querySelector('.home-standings')?.classList.toggle('compact',adjacent);
      (id==='standings' && adjacent && columns ? columns : root).append(node);
    }
  }
  const top = doc.scrollingElement?.scrollTop ?? 0;
  doc.body.inert=true;
  doc.body.replaceChildren(copy);
  if (doc.scrollingElement) doc.scrollingElement.scrollTop=top;
  return missing;
}
