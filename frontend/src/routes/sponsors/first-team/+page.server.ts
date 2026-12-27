import { loadPublicCatalog } from '../../../lib/server/public-catalog';
export const load = ({ url, depends }: { url: URL; depends?: (id:'public:football')=>void }) => {
  depends?.('public:football');
  return loadPublicCatalog(url, 'sponsors', 'first_team');
};
