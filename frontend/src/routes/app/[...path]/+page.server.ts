import {ACADEMY_MOBILE_AGE_PATHWAY_ENABLED} from '$app/env/private';
import {playerXOrigins} from '../../../lib/server/playerx';
import {redirect} from '@sveltejs/kit';
import {publicAppHref,publicNewsContext} from '../../../lib/mobile/navigation';
import {articlePublicSlug,articleSegment} from '../../../lib/public/content';
import {loadMobilePublicContent} from '../../../lib/server/mobile-public-content';
export async function load({url,setHeaders}:{url:URL;setHeaders:(headers:Record<string,string>)=>void}){
 const publicView=await loadMobilePublicContent(url);
 if(publicView.kind==='article'){
  const article=articleSegment(publicView.article);
  if(url.searchParams.get('article')!==article){
   const parameters:Record<string,string>={article,...publicNewsContext(url.searchParams)};
   const scope=publicView.scope ?? (!articlePublicSlug(publicView.article) ? publicView.article.organization_id : null);
   if(scope)parameters.organization_id=scope;
   redirect(articlePublicSlug(publicView.article)?301:307,publicAppHref('news',parameters));
  }
 }
 const academyAgePathwayEnabled=ACADEMY_MOBILE_AGE_PATHWAY_ENABLED === true;
 if(academyAgePathwayEnabled)setHeaders({'Cache-Control':'private, no-store'});
 return {publicView,academyAgePathwayEnabled,playerXOrigin:playerXOrigins()?.school??null};
}
