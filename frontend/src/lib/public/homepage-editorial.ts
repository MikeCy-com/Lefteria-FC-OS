import { validMatchDate } from './fixture-clock.ts';
import type {PublicOrganization} from './types';
import {resolveNativeSectionLayout, HOMEPAGE_HERO_SLUGS, HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG, isPublishedWebsitePage,
  type PublishedWebsitePage, type WebsitePageContent} from './website-pages.ts';

export function activeHomeSections(pages: readonly PublishedWebsitePage[], available = true) {
  // Retain core navigation and public football information during a CMS outage.
  if (!available) return ['news', 'match-center', 'standings', 'destinations'];
  const home = pages.find(row => row.organization_id === 'lefteria_fc' && row.slug === 'canonical-home-sections');
  return resolveNativeSectionLayout('canonical-home-sections', home?.page.native_sections)
    ?.placements.filter(item => item.enabled && item.id !== 'hero').map(item => item.id) ?? [];
}

export function validHeroImage(content:WebsitePageContent):boolean{
  const window=content.hero_window;
  if(window==null)return content.blocks.length===2;
  const image=content.blocks[2];
  return content.blocks.length===3 && image?.type==='image' && !!image.text.trim() &&
    /^\/api\/media\/[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\/(?:original|large|medium|small)$/.test(image.url??'') &&
    validMatchDate(window.starts_on) && validMatchDate(window.ends_on) && window.starts_on<=window.ends_on &&
    [window.phone_x,window.phone_y].every(n=>Number.isInteger(n)&&n>=0&&n<=100);
}

export function activeHeroImage(content:WebsitePageContent|null,today:string|null){
  const window=content?.hero_window;
  if(!content||!today||!window||!validHeroImage(content)||today<window.starts_on||today>window.ends_on)return null;
  return {url:content.blocks[2].url!,position:window.phone_x+'% '+window.phone_y+'%'};
}

// A fixed, minimal projection is rendered in existing homepage markup; no HTML
// from CMS is executed and no First Team content is borrowed into Academy.
export function homepageHeroPage(
  pages: readonly PublishedWebsitePage[], owner: PublicOrganization
): WebsitePageContent | null {
  const record=pages.find(item=>item.slug===HOMEPAGE_HERO_SLUGS[owner] &&
    isPublishedWebsitePage(item,owner));
  const content=record?.page;
  if(!content || content.menu_parent!=='hidden' || content.menu_order!==0 ||
      !validHeroImage(content) ||
      content.blocks[0]?.type!=='heading' || content.blocks[1]?.type!=='paragraph' ||
      content.blocks[0].text.length>180 || content.blocks[1].text.length>500 ||
      content.blocks[0].text.split('\n').length>3) return null;
  return content;
}

/** Only Academy-approved, two-block editorial text can replace the existing
 * spotlight copy. The background, destinations and verified group count remain
 * owned by the original dynamic component.
 */
export function homepageAcademySpotlightPage(
  pages: readonly PublishedWebsitePage[], owner: PublicOrganization
): WebsitePageContent | null {
  if (owner !== 'lefteria_fc_academy') return null;
  const record = pages.find(item => item.slug === HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG &&
    isPublishedWebsitePage(item, 'lefteria_fc_academy'));
  const content = record?.page;
  if (!content || content.menu_parent !== 'hidden' || content.menu_order !== 0 ||
      content.blocks.length !== 2 || content.blocks[0]?.type !== 'heading' ||
      content.blocks[1]?.type !== 'paragraph' ||
      content.blocks[0].text.length > 180 || content.blocks[1].text.length > 500 ||
      /[\r\n]/.test(content.blocks[0].text) ||
      content.blocks[0].text.split('·').length !== 3 ||
      content.blocks[0].text.split('·').some(part => !part.trim() || part.length > 60) ||
      !content.blocks[1].text.trim()) return null;
  return content;
}
