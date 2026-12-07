import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';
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

test('public match routes preserve the fixture ID and render a focused branded match detail',async()=>{
 const hooks=registerHooks({resolve(specifier,context,nextResolve){
  if(specifier.startsWith('.')&&!/\.[a-z0-9]+$/i.test(specifier)){
   try{return nextResolve(specifier+'.ts',context);}catch{}
  }
  return nextResolve(specifier,context);
 },load(url,context,nextLoad){
  if(url.endsWith('.svelte')){const filename=fileURLToPath(url);return{format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};}
  if(url.endsWith('.css'))return{format:'module',source:'export {};',shortCircuit:true};
  return nextLoad(url,context);
 }});
 try{
  const {default:MobilePublicContent}=await import('../src/lib/mobile/components/MobilePublicContent.svelte');
  const fixture={id:'match-2026',public_slug:'verified-match-2026',organization_id:'lefteria_fc',academy_group_id:null,team_id:null,
   match_date:'2026-10-25',match_time:'16:00',home_team:'Lefteria FC',away_team:'AEL Limassol',
   home_team_logo:'/club.svg',away_team_logo:null,home_score:2,away_score:1,status:'Completed',competition:'League',venue:'Limassol'};
  const view={kind:'football',tab:'matches',fixtures:[fixture],teams:[],players:[],standings:[],sectionsAvailable:true};
  const detail=render(MobilePublicContent,{props:{tab:'matches',view:{...view,matchSelector:'match-2026',selectedMatch:fixture},guest:true,matchId:'match-2026'}}).body;
  assert.ok(detail.includes('data-testid="public-match-detail"'));
  assert.ok(detail.includes('Lefteria FC'));
  assert.ok(detail.includes('2 – 1'));
  assert.ok(detail.includes('Limassol'));
  assert.match(detail,/href="\/app\?tab=matches" data-testid="public-match-back"/);
  for(const [status,owner,target] of [
   ['Scheduled','lefteria_fc','fixtures'],
   ['Cancelled','lefteria_fc_academy','fixtures'],
   ['Scheduled','lefteria_fc_academy','fixtures'],
   ['Completed','lefteria_fc_academy','matches']
  ]){
   const selectedMatch={...fixture,status,organization_id:owner};
   const html=render(MobilePublicContent,{props:{tab:'matches',view:{...view,matchSelector:'match-2026',selectedMatch}}}).body;
   const scope=owner==='lefteria_fc_academy'?'&amp;organization_id='+owner:'';
   assert.ok(html.includes('href="/app?tab='+target+scope+'" data-testid="public-match-back"'));
   if(scope){
    assert.ok(html.includes('href="/app?tab=matches'+scope+'"'));
    assert.ok(html.includes('href="/app?tab=fixtures'+scope+'"'));
    assert.doesNotMatch(html,/tab=(?:team|standings)/);
   }
  }
  assert.equal(detail.includes('public-match-link'),false);
  const listing=render(MobilePublicContent,{props:{tab:'matches',view,guest:true}}).body;
  assert.ok(listing.includes('href="/app?tab=matches&amp;match=verified-match-2026"'));
  const appSource=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
  const guestSource=readFileSync(new URL('../src/lib/mobile/components/MobileGuestHome.svelte',import.meta.url),'utf8');
  assert.match(appSource,/matchId=\{calendarDetail\?\.kind==='match'\?calendarDetail\.id:null\}/);
  assert.match(guestSource,/<MobilePublicContent[^>]*\{matchId\}/);
 }finally{hooks.deregister();}
});
