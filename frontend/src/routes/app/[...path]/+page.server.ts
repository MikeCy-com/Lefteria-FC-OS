import {ACADEMY_MOBILE_AGE_PATHWAY_ENABLED} from '$app/env/private';
import {playerXOrigins} from '../../../lib/server/playerx';
import {redirect} from '@sveltejs/kit';
import {publicAppHref,publicNewsContext} from '../../../lib/mobile/navigation';
import {articlePublicSlug,articleSegment} from '../../../lib/public/content';
import {guestRequestedTab} from '../../../lib/mobile/guest-navigation';
import {publicReadTab} from '../../../lib/public/refresh-football';
import {loadMobilePublicContent} from '../../../lib/server/mobile-public-content';
export async function load({url,setHeaders,depends}:{url:URL;depends?:(key:string)=>void;setHeaders:(headers:Record<string,string>)=>void}){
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
 const readOnly=publicView.kind!=='none' && publicReadTab(guestRequestedTab(url));
 const academy=publicView.kind==='academy'||(publicView.kind==='unavailable'&&publicView.tab==='academy');
 if(readOnly||academy)depends?.('public:football');
 if(academy)depends?.('academy:registration-pricing');
 const shopping=publicView.kind==='shop'||publicView.kind==='contact'||
  (publicView.kind==='unavailable' && (publicView.tab==='shop'||publicView.tab==='contact'));
 if(academyAgePathwayEnabled||readOnly||shopping||academy)setHeaders({'Cache-Control':'private, no-store',
   ...(url.searchParams.has('player')?{'X-Robots-Tag':'noindex, nofollow, noarchive'}:{})});
 return {publicView,academyAgePathwayEnabled,playerXOrigin:playerXOrigins()?.school??null};
}
