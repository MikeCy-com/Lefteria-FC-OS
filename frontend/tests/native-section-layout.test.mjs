import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {
  defaultNativeSectionLayout, NATIVE_SECTION_CATALOG,
  resolveNativeSectionLayout, validNativeSectionLayout
} from '../src/lib/public/website-pages.ts';

const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');
const api=read('backend/src/LefteriaFc.Api/PublicContent/WebsitePageEndpoints.cs');
const openapi=JSON.parse(read('contracts/openapi.json'));
const home='canonical-home-sections';
const roster='canonical-team-roster-sections';

test('native section layouts resolve legacy records to the current native module order',()=>{
  assert.deepEqual(defaultNativeSectionLayout(home)?.placements.map(item=>item.id),[
    'hero','news','match-center','standings','destinations','editorial',
    'birthdays','player-of-the-month','academy-spotlight','sideline-promo','reviews','sponsors'
  ]);
  assert.deepEqual(defaultNativeSectionLayout(roster)?.placements.map(item=>item.id),[
    'editorial','team-content','sponsors'
  ]);
  assert.deepEqual(resolveNativeSectionLayout(home,undefined),defaultNativeSectionLayout(home));
  assert.equal(resolveNativeSectionLayout('canonical-about-sections',undefined),null);
});

test('native section layouts permit a strict route-specific reorder and optional visibility',()=>{
  const layout=defaultNativeSectionLayout(home);
  assert.ok(layout);
  const reordered={version:1,placements:[
    ...layout.placements.slice(0,1),layout.placements[2],layout.placements[1],...layout.placements.slice(3)
  ]};
  assert.equal(validNativeSectionLayout(home,reordered),true);
  const hidden={version:1,placements:layout.placements.map(item=>
    item.id==='sideline-promo'?{...item,enabled:false}:item)};
  assert.equal(validNativeSectionLayout(home,hidden),true);
  assert.deepEqual(resolveNativeSectionLayout(home,hidden),hidden);
});

test('legacy homepage layouts retain the published order and hidden modules when birthdays are introduced',()=>{
  const original=defaultNativeSectionLayout(home).placements.filter(item=>item.id!=='birthdays');
  const legacy={version:1,placements:[original[0], ...original.slice(1).reverse()].map(item=>
    item.id==='standings'?{...item,enabled:false}:item)};
  assert.ok(validNativeSectionLayout(home,legacy));
  const upgraded=resolveNativeSectionLayout(home,legacy);
  assert.deepEqual(upgraded.placements.filter(item=>item.id!=='birthdays'),legacy.placements);
  assert.deepEqual(upgraded.placements[upgraded.placements.findIndex(item=>item.id==='standings')+1],{id:'birthdays',enabled:true});
  const hidden={version:1,placements:upgraded.placements.map(item=>item.id==='birthdays'?{...item,enabled:false}:item)};
  assert.deepEqual(resolveNativeSectionLayout(home,hidden),hidden);
  assert.ok(validNativeSectionLayout(home,hidden));
  assert.ok(!validNativeSectionLayout(home,{...legacy,placements:legacy.placements.slice(0,-1)}));
});

test('unknown, duplicate, incomplete, cross-route and required-hidden modules are rejected',()=>{
  const homeLayout=defaultNativeSectionLayout(home);
  const rosterLayout=defaultNativeSectionLayout(roster);
  assert.ok(homeLayout&&rosterLayout);
  const invalid=[
    {version:2,placements:homeLayout.placements},
    {version:1,placements:homeLayout.placements.slice(1)},
    {version:1,placements:[...homeLayout.placements.slice(0,-1),{id:'unknown',enabled:true}]},
    {version:1,placements:[...homeLayout.placements.slice(0,-1),homeLayout.placements[0]]},
    {version:1,placements:homeLayout.placements.map(item=>item.id==='hero'?{...item,enabled:false}:item)},
    rosterLayout
  ];
  for(const candidate of invalid){
    assert.equal(validNativeSectionLayout(home,candidate),false);
    assert.deepEqual(resolveNativeSectionLayout(home,candidate),defaultNativeSectionLayout(home));
  }
  assert.equal(validNativeSectionLayout('canonical-about-sections',homeLayout),false);
});

test('published API contract and server validate native layout on the matching page owner',()=>{
  const schemas=openapi.components.schemas;
  assert.ok(schemas.WebsiteNativeSectionLayout);
  assert.ok(schemas.WebsiteNativeSectionPlacement);
  assert.ok(schemas.WebsitePageContent.properties.native_sections.oneOf.some(item=>
    item.$ref==='#/components/schemas/WebsiteNativeSectionLayout'));
  assert.match(api,/ValidateNativeSectionLayout\(owner,\s*body\.Slug,\s*body\.Page\)/);
  assert.match(api,/content\.NativeSections\.Version\s*!=\s*1/);
  assert.match(api,/definition\.Ids\.Contains\(placement\.Id,\s*StringComparer\.Ordinal\)/);
  assert.match(api,/placement\.Id\s*==\s*definition\.Required\s*&&\s*\(!placement\.Enabled\s*\|\|\s*index != requiredIndex\)/);
  assert.match(api,/Blocks\.Count == 0 && NativeSections is null/,
    'A section-only draft may omit editorial blocks without weakening ordinary page validation');
});

test('homepage and every First Team tab use their published native module order',()=>{
  const homePage=read('frontend/src/routes/+page.svelte');
  const teamPage=read('frontend/src/routes/team/+page.svelte');
  const teamLoader=read('frontend/src/routes/team/+page.server.ts');
  const editorial=read('frontend/src/lib/public/homepage-editorial.ts');
  assert.match(homePage,/activeHomeSections\(websitePages\?\.lefteria_fc \?\? \[\], data\.homeCmsAvailable\)/);
  assert.match(editorial,/resolveNativeSectionLayout\('canonical-home-sections', home\?\.page\.native_sections\)/);
  assert.match(editorial,/placements\.filter\(item => item\.enabled && item\.id !== 'hero'\)\.map\(item => item\.id\)/);
  assert.match(homePage,/#each homeSections as section/);
  assert.match(teamLoader,/nativeSectionOrder:nativeSections\?\.placements\.filter\(item=>item\.enabled\)\.map\(item=>item\.id\)/);
  assert.match(teamPage,/#each teamSectionOrder as section/);
  assert.match(teamPage,/@render teamContent\(\)/);
  assert.match(teamPage,/@render teamEditorial\(\)/);
  assert.match(teamPage,/@render teamSponsors\(\)/);
  assert.equal(Object.keys(NATIVE_SECTION_CATALOG).length,15);
  for(const section of ['roster','next-match','results','standings','statistics','staff'])
    assert.match(teamPage,new RegExp('data-testid="team-overview-'+section+'"'),
      'The First Team overview keeps its ' + section + ' preview inside Team.');
});

import {shopPlacement} from '../src/lib/public/website-pages.ts';
test('the merchandise slot uses an approved artwork choice and an inclusive Cyprus date window',()=>{
  const window={starts_on:'2026-12-27',ends_on:'2026-12-28',artwork:'catalog'};
  const site=generated_at=>({generated_at,time_zone:'Asia/Nicosia'});
  assert.equal(shopPlacement(window,site('2026-12-26T21:59:59Z')),null);
  assert.equal(shopPlacement(window,site('2026-12-26T22:00:00Z')),'catalog');
  assert.equal(shopPlacement(window,site('2026-12-28T21:59:59Z')),'catalog');
  assert.equal(shopPlacement(window,site('2026-12-28T22:00:00Z')),null);
  assert.equal(shopPlacement(window,null),null);
  assert.equal(shopPlacement(null,null),'sideline');
  assert.ok(validNativeSectionLayout(home,{...defaultNativeSectionLayout(home),shop_window:window}));
  assert.ok(!validNativeSectionLayout(roster,{...defaultNativeSectionLayout(roster),shop_window:window}));
  assert.ok(!validNativeSectionLayout(home,{...defaultNativeSectionLayout(home),shop_window:{...window,artwork:'external'}}));
});

import {isPublishedWebsitePage} from '../src/lib/public/website-pages.ts';
test('published layout-only pages retain disabled sections without allowing empty ordinary or foreign pages',()=>{
  const owner='lefteria_fc';
  const layout=defaultNativeSectionLayout(home);
  layout.placements.find(row=>row.id==='sideline-promo').enabled=false;
  const page={title:'Home',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
    blocks:[],native_sections:layout};
  const record={organization_id:owner,slug:home,page,published_at:'2026-12-27T13:00:00Z'};
  assert.ok(isPublishedWebsitePage(record,owner));
  assert.equal(resolveNativeSectionLayout(home,page.native_sections).placements.find(row=>row.id==='sideline-promo').enabled,false);
  for (const invalid of [{...record,slug:'custom'},{...record,page:{...page,native_sections:null}},
    {...record,page:{...page,menu_parent:'root'}},{...record,page:{...page,native_sections:{version:1,placements:[]}}}])
    assert.equal(isPublishedWebsitePage(invalid,owner),false);
  assert.equal(isPublishedWebsitePage({...record,organization_id:'lefteria_fc_academy'},'lefteria_fc_academy'),false);
});
