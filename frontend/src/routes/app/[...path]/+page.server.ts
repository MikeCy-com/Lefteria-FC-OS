import {loadMobilePublicContent} from '../../../lib/server/mobile-public-content';
export async function load({url}:{url:URL}){
 return {publicView:await loadMobilePublicContent(url)};
}
