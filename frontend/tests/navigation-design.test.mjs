import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {NAVIGATION_DESIGN_SLUG,parseNavigationDesign,publishedNavigationDesign,
  withNavigationDesign} from '../src/lib/public/navigation-design.ts';
import {publicNavigation,navigationLinkCurrent} from '../src/lib/public/navigation.ts';
import {isHomepageEditorialSlug,withWebsitePages} from '../src/lib/public/website-pages.ts';
const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');
const api=read('backend/src/LefteriaFc.Api/PublicContent/WebsitePageEndpoints.cs');
const admin=read('frontend/src/routes/admin/website-pages/+page.svelte');
const editor=read('frontend/src/lib/admin/WebsiteNavigationEditor.svelte');
const shell=read('frontend/src/lib/public/PublicShell.svelte');
const navigation=read('frontend/src/lib/public/PublicNavigation.svelte');
const config={links:[
  {id:'custom-test-1',label:'Ιστορία',path:'/about',parent:'club',order:0},
  {id:'custom-test-2',label:'Προπονήσεις',path:'/team?tab=schedule',parent:'root',order:3}
]};
const page=(owner='lefteria_fc')=>({organization_id:owner,slug:NAVIGATION_DESIGN_SLUG,
  published_at:'2026-11-22T00:00:00Z',page:{title:'Navigation',summary:'',seo_title:'',
  seo_description:'',menu_parent:'hidden',menu_order:0,
  blocks:[{type:'paragraph',text:JSON.stringify(config),url:null}]}});
test('validated menu entries insert without deleting original functional destinations',()=>{
  assert.deepEqual(parseNavigationDesign(JSON.stringify(config),'lefteria_fc'),config);
  const nav=withNavigationDesign(publicNavigation,config);
  assert.equal(nav.length,publicNavigation.length);
  const club=nav.find(item=>item.id==='club');
  assert.ok(club?.items?.some(item=>item[0]==='custom-test-1'));
  const team=nav.find(item=>item.id==='team');
  assert.ok(team?.items?.some(item=>item[0]==='custom-test-2'&&item[2]==='/team?tab=schedule'));
  for(const id of ['home','team','academy','news','events','shop','contact'])
    assert.ok(nav.some(item=>item.id===id),id);
  assert.ok(!nav.some(item=>item.id==='matches'));
  assert.equal(withNavigationDesign(publicNavigation,null).length,publicNavigation.length);
});
test('stored category order remains compatible while match links appear only within First Team',()=>{
  const order=['contact','shop','events','news','matches','academy','team','club','home'];
  const revised={...config,category_order:order};
  assert.deepEqual(parseNavigationDesign(JSON.stringify(revised),'lefteria_fc'),revised);
  const nav=withNavigationDesign(publicNavigation,revised);
  assert.equal(nav[0].id,'contact');
  assert.equal(nav[nav.length-1].id,'home');
  assert.equal(new Set(nav.map(item=>item.id)).size,publicNavigation.length);
  for(const item of publicNavigation){
    const found=nav.find(entry=>entry.id===item.id);
    assert.ok(found,'native category '+item.id);
    if(item.items){for(const link of item.items){
      if(item.id==='team'&&link[0]==='schedule')continue;
      assert.ok(found.items?.some(row=>row[0]===link[0]&&row[2]===link[2]),'native link '+link[0]);
    }}
    else assert.equal(found.path,item.path);
  }
  for(const invalid of [
    [...order.slice(0,8),'contact'],order.slice(0,8),[...order,'fake'],
    [...order.slice(0,8),42]
  ]){
    assert.equal(parseNavigationDesign(JSON.stringify({...config,category_order:invalid}),'lefteria_fc'),null);
  }
  assert.match(api,/categoryOrder.GetArrayLength\(\) != 9/);
  assert.match(editor,/data-testid="cms-menu-category-order"/);
  assert.match(editor,/function moveCategory/);
});
test('builtin names are customizable but identity and destinations are immutable',()=>{
  const renamed={...config,category_labels:{team:'ΠΡΩΤΗ ΟΜΑΔΑ',news:'ΕΙΔΗΣΕΙΣ'}};
  assert.deepEqual(parseNavigationDesign(JSON.stringify(renamed),'lefteria_fc'),renamed);
  const nav=withNavigationDesign(publicNavigation,renamed);
  assert.equal(nav.find(x=>x.id==='team')?.label,'ΠΡΩΤΗ ΟΜΑΔΑ');
  assert.equal(nav.find(x=>x.id==='team')?.items?.[0]?.[2],publicNavigation.find(x=>x.id==='team')?.items?.[0]?.[2]);
  assert.equal(nav.find(x=>x.id==='home')?.path,'/');
  for(const bad of [
    {admin:'Untrusted'}, {team:''},{team:'X'.repeat(41)},{team:'   '}
  ]) assert.equal(parseNavigationDesign(JSON.stringify({...config,category_labels:bad}),'lefteria_fc'),null);
  assert.match(api,/root.TryGetProperty\("category_labels"/);
  assert.match(editor,/function renameCategory/);
  assert.match(editor,/Ετικέτα κατηγορίας/);
});
test('owner boundaries and private routes fail closed',()=>{
  assert.equal(parseNavigationDesign(JSON.stringify(config),'lefteria_fc_academy'),null);
  for(const path of ['/admin','/api/public','/app','//evil','/login','javascript:alert(1)','/academy','/team?tab=roster#x']){
    const copy=structuredClone(config);
    copy.links[0].path=path;
    assert.equal(parseNavigationDesign(JSON.stringify(copy),'lefteria_fc'),null,path);
  }
  const dup={links:[config.links[0],config.links[0]]};
  assert.equal(parseNavigationDesign(JSON.stringify(dup),'lefteria_fc'),null);
  const academy={links:[{id:'custom-academy-1',label:'Academy News',
    path:'/news?organization_id=lefteria_fc_academy',parent:'academy',order:0}]};
  assert.ok(parseNavigationDesign(JSON.stringify(academy),'lefteria_fc_academy'));
  assert.equal(parseNavigationDesign(JSON.stringify({links:[{...academy.links[0],
    path:'/news'}]}),'lefteria_fc_academy'),null);
  for(const unsafe of ['/news?x=organization_id=lefteria_fc_academy',
    '/news?organization_id=lefteria_fc&organization_id=lefteria_fc_academy',
    '/news?organization_id=lefteria_fc_academy&organization_id=lefteria_fc',
    '/news?organization_id=lefteria_fc_academy&organization_id=lefteria_fc_academy',
    '/events?scope=academy&scope=first_team',
    '/academy?organization_id=lefteria_fc',
    '/sponsors/first-team','/events?scope=first_team','/partners?scope=first_team']) {
    const malicious={links:[{...academy.links[0],path:unsafe}]};
    assert.equal(parseNavigationDesign(JSON.stringify(malicious),'lefteria_fc_academy'),null,unsafe);
  }
  const teamLinks={links:[{...config.links[0],path:'/sponsors/academy'}]};
  assert.equal(parseNavigationDesign(JSON.stringify(teamLinks),'lefteria_fc'),null);
  assert.equal(parseNavigationDesign(JSON.stringify({links:Array(25).fill(config.links[0])}),'lefteria_fc'),null);
});
test('navigation configuration is a published-only hidden owner-specific CMS record',()=>{
  const fc=page();
  assert.deepEqual(publishedNavigationDesign([fc],'lefteria_fc'),config);
  assert.equal(publishedNavigationDesign([fc],'lefteria_fc_academy'),null);
  assert.equal(publishedNavigationDesign([{...fc,published_at:null}],'lefteria_fc'),null);
  assert.equal(isHomepageEditorialSlug(NAVIGATION_DESIGN_SLUG),true);
  assert.deepEqual(withWebsitePages(publicNavigation,[fc],'lefteria_fc'),[...publicNavigation]);
  assert.match(shell,/withNavigationDesign\(\s*withWebsitePages\(publicNavigation, publishedPages, organization\),\s*publishedNavigationDesign\(publishedPages, organization\), site\?\.teams \?\? \[\]/);
  assert.match(shell,/<PublicNavigation [^>]*\{websiteNavigation\}/);
  assert.match(shell,/<PublicFooter [^>]*\{websiteNavigation\}/);
});
test('admin menu editor persists a private validated draft with separate publication',()=>{
  assert.match(api,/ValidateNavigationDesign\(owner, body\.Slug, body\.Page\)/);
  assert.match(api,/ValidateNavigationDesign\(owner, slug, body\.Page\)/);
  assert.match(api,/page\.MenuParent != "hidden"/);
  assert.match(admin,/data-testid="edit-navigation-design"/);
  assert.match(admin,/parseNavigationDesign\(draft\.blocks\[0\]\.text,organization\)/);
  assert.match(admin,/expected_version:selected\?\.version,page:draft/);
  assert.match(admin,/expected_version:selected\.version,publish/);
  assert.match(editor,/data-testid="cms-menu-editor"/);
  assert.ok(compile(admin,{filename:'admin/website-pages/+page.svelte',generate:'server'}).js.code.length>100);
  assert.ok(compile(editor,{filename:'WebsiteNavigationEditor.svelte',generate:'server'}).js.code.length>100);
  assert.ok(compile(shell,{filename:'PublicShell.svelte',generate:'server'}).js.code.length>100);
  assert.ok(compile(navigation,{filename:'PublicNavigation.svelte',generate:'server'}).js.code.length>100);
});

test('one visible exact Matches destination, preserving the saved placement and distinct team scopes',()=>{
  const links=[
    {id:'custom-calendar',label:'Πρόγραμμα συλλόγου',path:'/calendar',parent:'root',order:0},
    {id:'custom-overlap',label:'Διπλό',path:'/team?tab=schedule',parent:'matches',order:1},
    {id:'custom-scoped',label:'Άλλη ομάδα',path:'/team?tab=schedule&team_id=one',parent:'matches',order:2},
  ];
  const nav=withNavigationDesign(publicNavigation,{links,category_labels:{matches:'Αγώνες συλλόγου'}});
  const firstTeam = nav.find(x=>x.id==='team');
  assert.ok(firstTeam.items.some(([, , path])=>path==='/calendar'));
  assert.equal(firstTeam.label,'Αγώνες συλλόγου');
  assert.equal(nav.some(x=>x.id==='matches'),false);
  const all=nav.flatMap(x=>x.items?.map(x=>[x[0],x[2]])??[[x.id,x.path]]);
  assert.deepEqual(all.filter(([,path])=>navigationLinkCurrent(path,'/team?tab=schedule')).map(x=>x[0]),['custom-calendar']);
  assert.deepEqual(all.filter(([,path])=>navigationLinkCurrent(path,'/team?tab=schedule&team_id=one')).map(x=>x[0]),['custom-scoped']);
  assert.equal(all.some(x=>x[0]==='custom-overlap'),false);
});
test('Academy rejects new First Team aliases and drops only unsafe legacy rows at render',()=>{
  const owner='lefteria_fc_academy';
  const keep={id:'custom-academy-safe',label:'Εγγραφή',path:'/academy/registration',parent:'academy',order:1};
  const escaped=['/vote','/polls','/calendar','/fixtures'].map((path,i)=>
    ({id:'custom-escape-'+i,label:'Παλιά θέση',path,parent:'root',order:i+2}));
  const legacy={links:[keep,...escaped],category_labels:{academy:'Η Ακαδημία μας'}};
  assert.equal(parseNavigationDesign(JSON.stringify(legacy),owner),null);
  const stored=page(owner);stored.page.blocks[0].text=JSON.stringify(legacy);
  assert.deepEqual(publishedNavigationDesign([stored],owner),{...legacy,links:[keep]});
});
