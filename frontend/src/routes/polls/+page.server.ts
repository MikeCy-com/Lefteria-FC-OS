import { loadPublicPolls } from '../../lib/server/public-content';
export const load = ({ url }: { url: URL }) => loadPublicPolls(url);
