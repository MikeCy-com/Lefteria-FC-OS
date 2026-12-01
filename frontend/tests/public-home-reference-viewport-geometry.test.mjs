import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
const home=read('src/routes/+page.svelte');
const css=read('src/lib/public/home-reference.css');
const refresh=read('src/lib/public/ui-refresh.css');
const base=read('src/lib/public/public.css');
const audit=read('scripts/ui-visual-audit.mjs');
const nav=read('src/lib/public/PublicNavigation.svelte');

test('homepage follows 1672×941 screenshot region order without hiding CMS and app functions',()=>{
  assert.doesNotThrow(()=>compile(home,{filename:'routes/+page.svelte',generate:'server'}));
  const required=[
    '<HomeHero','<HomeDestinations',
    'data-testid="home-brand-interval"','<SidelineBanner','<HomeNews','<HomeMatchShowcase','<Fixtures','<HomeAcademySpotlight','data-testid="home-sponsor-bands"'
  ];
  let cursor=-1;
  for(const marker of required){const index=home.indexOf(marker);assert.ok(index>cursor,'Missing/out-of-order '+marker);cursor=index;}
  assert.match(home,/data-testid="home-source-unavailable"/);
  assert.match(home,/\{#if !data\.available && data\.newsAvailable\}/);
  assert.match(home,/site=\{data\.site\} groups=\{data\.navigationGroups\}/);
  assert.match(home,/available=\{data\.newsAvailable\}/);
  assert.match(home,/ONE TEAM/); assert.match(home,/ONE DREAM/);
  assert.doesNotMatch(home,/Math\.random|dummy|fake fixture/);
});

test('desktop geometry restores source brand interval before news and mobile remains accessible',()=>{
  assert.match(base,/@media\(min-width:1200px\)/);
  assert.match(base,/--public-rail:154px/);
  assert.match(base,/--public-header:64px/);
  assert.match(base,/\.public-rail nav :is\(a,button\)/);
  assert.match(css,/min-height:var\(--lf-home-hero-min-height,560px\);height:auto/);
  assert.match(css,/--lf-home-news-lead-height,380px/);
  assert.match(home,/data-testid="home-matches-section"/);
  assert.match(css,/height:105px;aspect-ratio:auto/);
  assert.match(css,/min-height:clamp\(260px,21vw,370px\)/);
  assert.match(refresh,/min-height:var\(--ui-motto-height\)/);
  assert.match(css,/\.home-brand-interval/);
  assert.match(css,/\.home-brand-motto/);
  assert.match(css,/@media\(max-width:767px\)/);
  for(const text of ['homeTiles:rect','homeFixture:rect','homeMotto:rect','homeSupporter:rect','homeNews:rect','homeMatchShowcase:rect','hero.height<590','news.y<supporter.bottom-2'])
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
