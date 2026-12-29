import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
const home=read('src/routes/+page.svelte');
const hero=read('src/lib/public/HomeHero.svelte');
const homeMarkup=home.slice(home.indexOf('<PublicShell'));
const css=read('src/lib/public/club-home.css');
const frame=read('src/lib/public/club-site.css');
const audit=read('scripts/ui-visual-audit.mjs');
const nav=read('src/lib/public/PublicNavigation.svelte');

test('homepage puts the principal club journeys ahead of editorial and supporter sections',()=>{
  assert.doesNotThrow(()=>compile(home,{filename:'routes/+page.svelte',generate:'server'}));
  const required=[
    '<HomeHero','<HomeDestinations','<SidelineBanner','<HomeNews','<HomeAcademySpotlight','data-testid="home-sponsor-bands"'
  ];
  let cursor=-1;
  for(const marker of required){const index=homeMarkup.indexOf(marker);assert.ok(index>cursor,'Missing/out-of-order '+marker);cursor=index;}
  assert.match(home,/data-testid="home-source-unavailable"/);
  assert.match(home,/const sourceUnavailable = \$derived\(!data\.available \|\| data\.homeCmsAvailable === false/);
  assert.match(home,/!data\.newsAvailable && homeSections\.includes\('news'\)/);
  assert.match(home,/\{#if sourceUnavailable \|\| refreshState === 'offline' \|\| refreshState === 'failed'\}\s*<div [^>]*data-testid="home-source-unavailable"/);
  assert.match(home,/onclick=\{\(\) => refresh\?\.retry\(\)\}/);
  assert.match(home,/site=\{data\.site\} groups=\{data\.navigationGroups\}/);
  assert.match(home,/available=\{data\.newsAvailable\}/);
  assert.ok(hero.includes('club?.motto?.trim()'));
  assert.ok(hero.includes('One Team <b aria-hidden="true">•</b> One Dream'));
  assert.match(hero,/class="club-hero-controls"[\s\S]*data-testid="home-brand-interval"/);
  assert.match(home,/section==='match-center'[\s\S]*<HomeMatchShowcase site=\{data\.site\}/);
  assert.doesNotMatch(homeMarkup,/<Fixtures\b/);
  assert.doesNotMatch(home,/Math\.random|dummy|fake fixture/);
});

test('masthead and hero remain usable across the inspected desktop and compact viewports',()=>{
  assert.match(frame,/\.club-masthead\s*\{/);
  assert.match(frame,/\.club-rail-links > :is\(a, button\)/);
  assert.match(css,/\.club-hero-media\s*\{[^}]*position: absolute;[^}]*inset: 0;/);
  assert.match(css,/\.club-fixture-strip\s*\{[^}]*grid-column: 1 \/ -1;[^}]*grid-row: 3;/);
  assert.match(css,/\.club-hero-controls\s*\{[^}]*grid-column: 1 \/ -1;[^}]*grid-row: 2;/);
  assert.match(frame,/@media \(min-width: 1024px\)[\s\S]*?--public-rail: clamp\(212px, 16vw, 264px\);\s*--public-header: 0px;/);
  assert.match(css,/min-height: var\(--lf-layout-motto-height, 80px\)/);
  assert.match(css,/\.club-home-community/);
  assert.match(css,/\.home-brand-motto/);
  assert.match(css,/@media \(max-width: 767px\)[\s\S]*?\.club-hero-layout \{ grid-template-rows: auto auto auto/);
  for(const text of ['homeTiles:rect','homeFixture:rect','homeMotto:rect','homeSupporter:rect','homeNews:rect'])
    assert.ok(audit.includes(text),'No browser measurement: '+text);
  assert.match(nav,/data-testid="public-sidebar"/);
  assert.match(nav,/data-testid="public-menu-drawer"/);
  assert.match(nav,/aria-haspopup="dialog"/);
});

test('Sideline responsive artwork stays within the photograph instead of a stacked text block',()=>{
 const css=readFileSync(new URL('../src/lib/public/public.css',import.meta.url),'utf8');
 const banner=readFileSync(new URL('../src/lib/public/SidelineBanner.svelte',import.meta.url),'utf8');
 const narrow=css.slice(css.indexOf('@container sideline (max-width: 799px)'),css.indexOf('\n.catalog{',css.indexOf('@container sideline (max-width: 799px)')));
 assert.match(narrow,/\.sideline-copy \{ position: absolute; inset: 0 0 60px; \}/);
 assert.doesNotMatch(narrow,/position: static|grid-template-columns/);
 assert.match(narrow,/\.sideline-photo \{ aspect-ratio: 1\.8; object-fit: cover/);
 assert.match(narrow,/top: calc\(100% \+ 8px\)/);
 assert.match(narrow,/min-height: 44px/);
 for(const label of ['headline','brand','journey','passion'])assert.match(narrow,new RegExp('\\.sideline-'+label+' \\{[^}]*width: \\d+%'));
 assert.match(banner,/href="\/shop\?tab=merchandise"/);
});
