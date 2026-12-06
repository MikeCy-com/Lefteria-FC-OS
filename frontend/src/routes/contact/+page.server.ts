import { loadPublicSite } from '../../lib/server/public-content';
import { readWebsitePages } from '../../lib/server/website-pages';
import { canonicalContactLead } from '../../lib/public/canonical-contact';

// Private contact/registration workflows are unchanged. Only published text
// from the exact selected organization may replace the static introduction.
export async function load({url}: {url:URL}) {
  const hintedTeam=url.searchParams.get('team');
  const hintedOrganization=url.searchParams.get('organization_id')??
    (hintedTeam==='academy'?'lefteria_fc_academy':hintedTeam==='first_team'?'lefteria_fc':null);
  const scopedUrl=new URL(url);
  if(hintedOrganization==='lefteria_fc'||hintedOrganization==='lefteria_fc_academy')
    scopedUrl.searchParams.set('organization_id',hintedOrganization);
  const site=await loadPublicSite(scopedUrl);
  const pages=await readWebsitePages(site.organization);
  const topic=url.searchParams.get('topic');
  const initialSubject=topic==='partnership'?'Συνεργασία/Χορηγία':topic==='academy'?'Εγγραφή Ακαδημίας':
    topic==='tickets'?'Πληροφορίες Εισιτηρίων':'';
  return {...site,contactLead:canonicalContactLead(pages,site.organization),initialSubject};
}
