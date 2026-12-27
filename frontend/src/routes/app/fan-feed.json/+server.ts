import { FOOTVERS_STANDALONE } from '$app/env/private';
import { registeredClient } from '../../../lib/server/footvers';
import { json } from '@sveltejs/kit';
import {readMixPage} from '../../../lib/mobile/fan-feed-mix';
import { publicApi, requestNews } from '../../../lib/server/public-content';
import { requestSections } from '../../../lib/server/public-sections';
import { projectFanPublications, type FanPublishingScope } from '../../../lib/mobile/fan-club-publications';
import type { PublicOrganization } from '../../../lib/public/types';

async function readScope(owner: PublicOrganization): Promise<FanPublishingScope> {
  const [news, sections] = await Promise.all([
    requestNews(owner,0,'',24),
    requestSections(owner)
  ]);
  return { owner, articles: news.status === 200 && Array.isArray(news.value?.items)
    ? news.value.items : null, sections: sections.value };
}

async function publishedMix(){
  try{
    const {response,data}=await publicApi().GET('/api/public/fan-feed-mix',{cache:'no-store',redirect:'error'});
    return response.status===200&&!response.redirected&&data?readMixPage(data):null;
  }catch{return null;}
}

// This endpoint exposes published club content only. Both upstream clients omit credentials.
export async function GET({url}:{url:URL}) {
  const client = FOOTVERS_STANDALONE ? await registeredClient('web',url.origin,true) : null;
  if (FOOTVERS_STANDALONE && !client)
    return json({items:[],mix:null,partial:true},{status:503,headers:{'cache-control':'no-store'}});
  const sources:PublicOrganization[] = client?.public_organizations ?? ['lefteria_fc','lefteria_fc_academy'];
  const [mix,...scopes] = await Promise.all([publishedMix(),...sources.map(readScope)]);
  const unavailable = scopes.every(scope => scope.articles === null && scope.sections === null);
  const feed=projectFanPublications(scopes);
  return json({...feed,mix,partial:feed.partial||!mix}, {
    status: unavailable ? 503 : 200,
    headers: { 'cache-control': 'no-store' }
  });
}
