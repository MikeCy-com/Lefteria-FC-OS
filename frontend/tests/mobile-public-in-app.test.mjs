import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {PUBLIC_APP_TABS,publicAppHref,fanPublicDestination} from '../src/lib/mobile/navigation.ts';
import {GUEST_PUBLIC_LINKS} from '../src/lib/mobile/guest-navigation.ts';
test('every public menu destination stays within the application shell',()=>{
 for(const tab of PUBLIC_APP_TABS){
  assert.equal(publicAppHref(tab),'/app?tab='+tab);
  assert.ok(GUEST_PUBLIC_LINKS.some(link=>link.tab===tab&&link.href==='/app?tab='+tab));
 }
 assert.equal(publicAppHref('news',{article:'x&tab=admin',target:'https://example.test'}),'/app?tab=news&article=x%26tab%3Dadmin');
 assert.equal(fanPublicDestination('matches','parent'),null);
});
test('public content loader does not use mobile identities; app renders real content rather than website link',()=>{
 const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
 const loader=read('lib/server/mobile-public-content.ts');
 const app=read('routes/app/[...path]/+page.svelte');
 const guest=read('lib/mobile/components/MobileGuestHome.svelte');
 const component=read('lib/mobile/components/MobilePublicContent.svelte');
 assert.match(loader,/loadPublicArticle/);assert.match(loader,/loadSectionPage/);assert.match(loader,/loadPublicShop/);
 assert.doesNotMatch(loader,/\/api\/mobile\/|Authorization|localStorage/);
 assert.match(app,/<MobilePublicContent tab=\{activeTab\}/);
 assert.match(guest,/<MobilePublicContent tab=\{destination.tab\}/);
 assert.doesNotMatch(app,/goto\(destination\)|href=\{publicDestination\}/);
 assert.doesNotMatch(component,/PublicShell|target="_blank"|window\.open|href="\/(?:news|team|shop|events|academy)/);
});
