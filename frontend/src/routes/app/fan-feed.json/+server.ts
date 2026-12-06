import { json } from '@sveltejs/kit';
import { publicApi } from '../../../lib/server/public-content';
import { requestSections } from '../../../lib/server/public-sections';
import { projectFanPublications, type FanPublishingScope } from '../../../lib/mobile/fan-club-publications';
import type { PublicOrganization } from '../../../lib/public/types';

async function readScope(owner: PublicOrganization): Promise<FanPublishingScope> {
  const [news, sections] = await Promise.all([
    publicApi().GET('/api/public/news', { params: { query: { organization_id: owner, limit: 24, offset: 0 } } })
      .catch(() => null),
    requestSections(owner)
  ]);
  return { owner, articles: news?.response.status === 200 && Array.isArray(news.data?.items)
    ? news.data.items : null, sections: sections.value };
}

// This endpoint exposes published club content only. Both upstream clients omit credentials.
export async function GET() {
  const scopes = await Promise.all([readScope('lefteria_fc'), readScope('lefteria_fc_academy')]);
  const unavailable = scopes.every(scope => scope.articles === null && scope.sections === null);
  return json(projectFanPublications(scopes), {
    status: unavailable ? 503 : 200,
    headers: { 'cache-control': 'no-store' }
  });
}
