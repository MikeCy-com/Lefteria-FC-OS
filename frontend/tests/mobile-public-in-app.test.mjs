import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';
import {PUBLIC_APP_TABS,publicAppHref,fanPublicDestination,publicNewsContext,publicRetryHref} from '../src/lib/mobile/navigation.ts';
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

test('article return context is separate from the record owner and only carries validated pages',()=>{
 const read=q=>publicNewsContext(new URLSearchParams(q));
 assert.deepEqual(read('page=26&list_scope=all&target=bad'),{page:'26',list_scope:'all'});
 assert.deepEqual(read('page=0&list_scope=lefteria_fc'),{});
 assert.deepEqual(read('page=1&page=3&list_scope=all&list_scope=all'),{});
 assert.deepEqual(read('page=1668'),{});
 const href=publicAppHref('news',{article:'training',organization_id:'lefteria_fc_academy',...read('page=2&list_scope=all')});
 assert.equal(href,'/app?tab=news&article=training&organization_id=lefteria_fc_academy&page=2&list_scope=all');
 assert.equal(publicAppHref('shop',{list_scope:'all'}),'/app?tab=shop');
});

test('retry links preserve only the selected destination and its public filters',()=>{
 const retry=(tab,q)=>publicRetryHref(tab,new URLSearchParams(q+'&target=discard&return_tab=chat'));
 assert.equal(retry('events','when=past&catalog=merchandise'),'/app?tab=events&when=past');
 assert.equal(retry('shop','catalog=merchandise&when=past'),'/app?tab=shop&catalog=merchandise');
 assert.equal(retry('news','article=report&organization_id=lefteria_fc_academy&page=2&list_scope=all'),
  '/app?tab=news&article=report&organization_id=lefteria_fc_academy&page=2&list_scope=all');
 assert.equal(retry('fixtures','organization_id=lefteria_fc_academy'),'/app?tab=fixtures&organization_id=lefteria_fc_academy');
 assert.equal(retry('contact','organization_id=lefteria_fc_academy'),'/app?tab=contact&organization_id=lefteria_fc_academy');
 assert.equal(retry('shop','catalog=elsewhere'),'/app?tab=shop');
 assert.equal(retry('news','article=a&article=b'),'/app?tab=news');
 assert.equal(retry('news','article=a&organization_id=unknown'),'/app?tab=news');
});

async function publicComponent(){
 const hooks=registerHooks({resolve(specifier,context,nextResolve){
  if(specifier==='$app/navigation')return {url:'data:text/javascript,export function invalidate(){throw Error("Unexpected SSR navigation")}',shortCircuit:true};
  if(specifier==='$app/state')return {url:'data:text/javascript,export const page={url:new URL("https://fixture.test/app")}',shortCircuit:true};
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
  return (await import('../src/lib/mobile/components/MobilePublicContent.svelte')).default;
 }finally{hooks.deregister();}
}

test('news cards preserve the record owner and return to the same page in each edition',async()=>{
 const Content=await publicComponent();
 const owner='lefteria_fc_academy';
 const article={id:'legacy',public_slug:'training',organization_id:owner,title:'Training',content:'News',created_at:'2026-12-10'};
 const screen=view=>render(Content,{props:{tab:'news',view,guest:true}}).body;
 for(const scope of [null,owner]){
  const list=screen({kind:'news',scope,page:2,news:{total:28,items:[article]}});
  const address='href="/app?tab=news&amp;article=training&amp;organization_id='+owner+'&amp;page=2'+(scope?'':'&amp;list_scope=all')+'"';
  assert.ok(list.includes(address));
  const detail=screen({kind:'article',article,scope:owner,listScope:scope,page:2});
  assert.ok(detail.includes('href="/app?tab=news'+(scope?'&amp;organization_id='+owner:'')+'&amp;page=2"'));
  assert.match(detail,/Σελίδα 2/);
 }
});

test('club contact actions use only valid email and telephone destinations',async()=>{
 const Content=await publicComponent();
 const screen=club=>render(Content,{props:{tab:'about',view:{kind:'about',organization:'lefteria_fc_academy',club},guest:true}}).body;
 const good=screen({name:'Club',email:'club@example.test',phone:'+357 25 000 000'});
 assert.match(good,/href="tel:\+35725000000"/);
 assert.match(good,/href="mailto:club@example.test"/);
 assert.match(good,/tab=contact&amp;organization_id=lefteria_fc_academy/);
 const bad=screen({name:'Club',email:'a@example.test?bcc=other',phone:'+123456;12'});
 assert.doesNotMatch(bad,/href="(?:tel|mailto):/);
});

test('public match routes preserve the fixture ID and render a focused branded match detail',async()=>{
  const MobilePublicContent=await publicComponent();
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
    assert.deepEqual([...html.matchAll(/href="(\/app\?tab=team[^"]*)"/g)].map(match=>match[1]),
      ['/app?tab=team'+scope]);
    assert.doesNotMatch(html,/tab=standings/);
   }
  }
  for (const status of ['Scheduled','Postponed','Cancelled','Live','Half Time','Completed','Other']){
    for (const away_score of [1,-1,null,'?']){
      const selectedMatch={...fixture,status,away_score};
      const html=render(MobilePublicContent,{props:{tab:'matches',guest:true,view:{...view,matchSelector:'match-2026',selectedMatch}}}).body;
      assert.equal(html.includes('2 – 1'),away_score===1 && ['Live','Half Time','Completed'].includes(status));
      assert.doesNotMatch(html,/2 – (?:-1|\?)/);
    }
  }
  assert.equal(detail.includes('public-match-link'),false);
  const member=render(MobilePublicContent,{props:{tab:'matches',memberMatch:true,view:{...view,
    matchSelector:'verified-match-2026',selectedMatch:{...fixture,organization_id:'lefteria_fc_academy'}}}}).body;
  assert.match(member,/data-testid="member-public-match-back"/);
  assert.doesNotMatch(member,/organization_id=|data-testid="guest-match-sign-in"/);
  const listing=render(MobilePublicContent,{props:{tab:'matches',view,guest:true}}).body;
  assert.ok(listing.includes('href="/app?tab=matches&amp;match=verified-match-2026"'));
  const appSource=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
  const guestSource=readFileSync(new URL('../src/lib/mobile/components/MobileGuestHome.svelte',import.meta.url),'utf8');
  assert.match(appSource,/matchId=\{calendarDetail\?\.kind==='match'\?calendarDetail\.id:null\}/);
  assert.match(guestSource,/<MobilePublicContent[^>]*\{matchId\}/);
});
