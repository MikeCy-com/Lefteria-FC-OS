import { error } from '@sveltejs/kit';
import { loadPublicSite, publicApi } from './public-content';
import { fixtureSegment } from '../public/public-urls';
import type { PublicFixture, PublicPageData } from '../public/types';

export type PublicMatchData = PublicPageData & { report?:{fixture:string;href:string}|null; fixture: PublicFixture; kickoffAt: string | null };

export async function lookupPublicMatch(selector:string):Promise<{fixture:PublicFixture;kickoffAt:string|null}>{
  if (!selector || selector.length > 400 || /[\u0000-\u001f\u007f/\\]/.test(selector)) error(404,'Ο αγώνας δεν βρέθηκε.');
  const result=await (async()=>{
    try{return await publicApi().GET('/api/public/matches/lookup',{params:{query:{selector}}});}
    catch {error(503,'Ο αγώνας δεν είναι προσωρινά διαθέσιμος.');}
  })();
  if(result.response.status===404) error(404,'Ο αγώνας δεν βρέθηκε.');
  const fixture=result.data?.fixture;
  if(result.response.status!==200 || !fixture || !fixtureSegment(fixture) || !fixture.id ||
     (fixture.organization_id!=='lefteria_fc'&&fixture.organization_id!=='lefteria_fc_academy'))
    error(503,'Ο αγώνας δεν είναι προσωρινά διαθέσιμος.');
  return {fixture,kickoffAt:result.data?.kickoff_at??null};
}

export async function loadPublicMatch(url: URL, id: string): Promise<PublicMatchData> {
  const match=await lookupPublicMatch(id);
  const owner=match.fixture.organization_id;
  if(owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy') error(503,'Ο αγώνας δεν είναι προσωρινά διαθέσιμος.');
  const ownerSelectors=url.searchParams.getAll('organization_id');
  if(ownerSelectors.length>1 || ownerSelectors.length===1 && ownerSelectors[0]!==owner) error(404,'Ο αγώνας δεν βρέθηκε.');
  const scope=await loadPublicSite(url,owner);
  if(!scope.available || !scope.site || scope.site.organization_id!==owner) error(503,'Ο αγώνας δεν είναι προσωρινά διαθέσιμος.');
  return {...scope,...match};
}
