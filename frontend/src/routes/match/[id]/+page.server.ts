import { error, redirect } from '@sveltejs/kit';
import { fixtureSegment } from '../../../lib/public/public-urls';
import { loadPublicMatch } from '../../../lib/server/public-match';

export const load = async ({ url, params, depends, setHeaders }: {
  url: URL; depends?: (id: 'public:football') => void; params: { id: string }; setHeaders?: (values:Record<string,string>)=>void;
}) => {
  depends?.('public:football');
  setHeaders?.({'cache-control':'no-store'});
  const data=await loadPublicMatch(url,params.id);
  const canonical=fixtureSegment(data.fixture);
  if(!canonical) error(503,'Ο αγώνας δεν είναι προσωρινά διαθέσιμος.');
  if(params.id!==canonical) redirect(301,'/match/'+canonical);
  return data;
};
