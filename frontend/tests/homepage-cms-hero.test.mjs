import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {homepageHeroPage,activeHeroImage} from '../src/lib/public/homepage-editorial.ts';
import {HOMEPAGE_HERO_SLUGS,withWebsitePages,isHomeHeroSlug} from '../src/lib/public/website-pages.ts';
const file=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');
const page=(org)=>({organization_id:org,slug:HOMEPAGE_HERO_SLUGS[org],published_at:'2026-11-15T00:00:00Z',
  page:{title:'Hero',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
    blocks:[{type:'heading',text:'ONE\nTWO',url:null},{type:'paragraph',text:'COPY',url:null}]}});
test('only the correct approved organization hero is read',()=>{
  const academy=page('lefteria_fc_academy'),team=page('lefteria_fc');
  assert.deepEqual(homepageHeroPage([team,academy],'lefteria_fc_academy'),academy.page);
  assert.deepEqual(homepageHeroPage([academy,team],'lefteria_fc'),team.page);
  assert.equal(homepageHeroPage([team],'lefteria_fc_academy'),null);
  assert.equal(homepageHeroPage([{...academy,page:{...academy.page,menu_parent:'root'}}],'lefteria_fc_academy'),null);
  assert.equal(homepageHeroPage([{...team,page:{...team.page,blocks:[...team.page.blocks,{type:'image',text:'',url:'/asset'}]}}],'lefteria_fc'),null);
  assert.equal(homepageHeroPage([],'lefteria_fc'),null);
});
test('hero snapshots never enter public menus or public standalone page routes',()=>{
  const team=page('lefteria_fc');
  assert.ok(isHomeHeroSlug(team.slug));
  assert.deepEqual(withWebsitePages([],[{...team,page:{...team.page,menu_parent:'root'}}],'lefteria_fc'),[]);
  assert.match(file('frontend/src/routes/pages/[slug]/+page.server.ts'),/isHomepageEditorialSlug\(params.slug\)/);
});
test('backend allows only two fixed, hidden, owner-scoped hero text blocks',()=>{
  const api=file('backend/src/LefteriaFc.Api/PublicContent/WebsitePageEndpoints.cs');
  assert.match(api,/ValidateHomeHero\(owner, body.Slug, body.Page\)/);
  assert.match(api,/ValidateHomeHero\(owner, slug, body.Page\)/);
  assert.match(api,/content.MenuParent != "hidden"/);
  assert.match(api,/content.Blocks.Count != 2/);
  assert.match(api,/owner != requiredOwner/);
  assert.match(api,/role is not \("super_admin" or "manager"\)/);
});
test('original hero dynamic carousel and match components are preserved',()=>{
  const hero=file('frontend/src/lib/public/HomeHero.svelte');
  const admin=file('frontend/src/routes/admin/website-pages/+page.svelte');
  assert.match(hero,/upcomingPublicFixtures\(fixtureRows, now\)/);
  assert.match(hero,/hero-fixture-next/);
  assert.match(hero,/hero-fixture-prev/);
  assert.match(hero,/fixtureCountdown/);
  assert.match(hero,/hero-slide-toggle/);
  assert.match(hero,/firstTeamHeroBanner/);
  assert.match(hero,/academyDescription/);
  assert.match(hero,/teamDescription/);
  assert.doesNotMatch(hero,/\{@html\}|innerHTML/);
  assert.match(admin,/openHomepageHero/);
  const tools=admin.slice(admin.indexOf('<div class="cms-block-tools">'),admin.indexOf('{#if isLockedRegion || selectedCanvasBlock===index}'));
  assert.match(tools,/\{#if !isLockedRegion&&canWrite\}\s*<RecordActions\b[\s\S]*?\{#snippet more\(\)\}/);
  assert.match(tools,/disabled=\{index===0 \|\| !canWrite \|\| saving\} onclick=\{\(\)=>moveBlock\(index,-1\)\}/);
});
test('scheduled media respects owner, inclusive Cyprus days and phone crop',()=>{
  const team=page('lefteria_fc');
  const url='/api/media/bbbbbbbb-2222-4222-8222-222222222222/large';
  team.page.blocks.push({type:'image',url,text:'Αγώνας'});
  team.page.hero_window={starts_on:'2026-12-27',ends_on:'2026-12-28',phone_x:18,phone_y:75};
  const source=homepageHeroPage([team],'lefteria_fc');
  assert.ok(source);
  assert.equal(homepageHeroPage([team],'lefteria_fc_academy'),null);
  for(const date of ['2026-12-27','2026-12-28'])assert.deepEqual(activeHeroImage(source,date),{url,position:'18% 75%'});
  for(const date of [null,'2026-12-26','2026-12-29'])assert.equal(activeHeroImage(source,date),null);
  for(const changed of [{phone_x:101},{phone_y:-1},{phone_y:0.1},{starts_on:'2026-02-30'},{ends_on:'2026-12-26'}])
    assert.equal(activeHeroImage({...source,hero_window:{...source.hero_window,...changed}},'2026-12-27'),null);
  for(const path of ['/api/private/preview','https://invalid.example/photo',url+'?draft=true']){
    const copy=structuredClone(team);copy.page.blocks[2].url=path;
    assert.equal(homepageHeroPage([copy],'lefteria_fc'),null);
  }
});
