import type {requestArticle} from './public-content';
import {articlePublicSlug} from '../public/content.ts';
import {fixtureSegment} from '../public/public-urls.ts';
import {validReportLink,type PublishedWebsitePage} from '../public/website-pages.ts';
import type {PublicFixture} from '../public/types';

// The CMS records editorial intent only. Recheck both identities at read time.
export async function publishedReport(pages:readonly PublishedWebsitePage[],fixtures:readonly PublicFixture[],read:typeof requestArticle){
  const link=pages.find(page=>page.slug==='canonical-home-sections'&&page.organization_id==='lefteria_fc')
    ?.page.native_sections?.match_report;
  if(!link||!validReportLink(link))return null;
  const matches=fixtures.filter(row=>row.status==='Completed'&&row.organization_id==='lefteria_fc'&&
    !row.academy_group_id&&fixtureSegment(row)===link.fixture_slug);
  if(matches.length!==1)return null;
  const {status,value}=await read('lefteria_fc',link.article_slug);
  if(status!==200||value?.organization_id!=='lefteria_fc'||articlePublicSlug(value)!==link.article_slug)return null;
  return {fixture:matches[0].id,href:'/news/'+link.article_slug+'?organization_id=lefteria_fc'};
}
