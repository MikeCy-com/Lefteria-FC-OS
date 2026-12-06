import {redirect} from '@sveltejs/kit';
import {publicAppHref} from '../../../lib/mobile/navigation';
import {articlePublicSlug,articleSegment} from '../../../lib/public/content';
import {loadMobilePublicContent} from '../../../lib/server/mobile-public-content';
export async function load({url}:{url:URL}){
 const publicView=await loadMobilePublicContent(url);
 if(publicView.kind==='article'){
  const article=articleSegment(publicView.article);
  if(url.searchParams.get('article')!==article){
   const parameters:Record<string,string>={article};
   if(publicView.scope)parameters.organization_id=publicView.scope;
   redirect(articlePublicSlug(publicView.article)?301:307,publicAppHref('news',parameters));
  }
 }
 return {publicView};
}
