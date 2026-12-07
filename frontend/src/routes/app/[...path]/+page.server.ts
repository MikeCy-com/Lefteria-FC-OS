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
   const scope=publicView.scope ?? (!articlePublicSlug(publicView.article) ? publicView.article.organization_id : null);
   if(scope)parameters.organization_id=scope;
   redirect(articlePublicSlug(publicView.article)?301:307,publicAppHref('news',parameters));
  }
 }
 return {publicView};
}
