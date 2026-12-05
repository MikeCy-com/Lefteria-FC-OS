import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=p=>readFileSync(new URL('../src/lib/public/'+p,import.meta.url),'utf8');
const hero=read('HomeHero.svelte');
const reference=read('home-reference.css');
const styles=read('public.css');
const navigation=read('PublicNavigation.svelte');
const footer=read('PublicFooter.svelte');

test('reference hero uses canonical editorial asset independent of academy groups',()=>{
  assert.match(hero,/const backgrounds = \$derived\(\[publicImages\.hero, firstTeamBanner \|\| club\?\.stadium_image_url/);
  assert.match(hero,/firstTeamHeroBanner\(site\?\.teams\)/);
  assert.match(hero,/data-testid="hero-carousel"/);
  assert.match(hero,/data-testid="public-hero-fixture"/);
  assert.match(hero,/data-testid="hero-slide-controls"/);
  assert.match(reference,/\.public-site \.home-reference \.public-hero-stage/);
  assert.match(reference,/\.public-site \.home-reference \.public-hero-fixture::before/);
  assert.match(reference,/\.public-site \.home-reference \.public-destination\s*\{\s*clip-path:polygon/);
  assert.match(reference,/\.public-site \.home-reference \.public-news-card:hover/);
});
test('homepage still shows an honest next-match panel when future fixtures are unavailable',()=>{
  assert.match(hero, /\{:else\}<aside class="public-hero-fixture public-hero-fixture-empty"/);
  assert.match(hero, /data-state="unavailable"/);
  assert.match(hero, /site \? 'ΔΕΝ ΕΧΕΙ ΔΗΜΟΣΙΕΥΤΕΙ ΕΠΟΜΕΝΟΣ ΑΓΩΝΑΣ'/);
  assert.match(hero, /'ΤΟ ΠΡΟΓΡΑΜΜΑ ΔΕΝ ΕΙΝΑΙ ΔΙΑΘΕΣΙΜΟ'/);
  assert.match(hero, /data-testid="hero-fixture-schedule"/);
  assert.match(hero, /href="\/team\?tab=schedule"/);
  assert.ok(compile(hero,{filename:'HomeHero.svelte',generate:'server'}).js.code.length>100);
});

test('desktop rail suppresses duplicate hamburger, collapsed header restores it',()=>{
  assert.match(styles,/@media \(min-width:768px\)\s*\{\s*\.public-site \.public-header > \[data-testid="public-menu-open"\]\s*\{\s*display:none/);
  assert.match(styles,/@media \(max-width:767px\)\s*\{\s*\.public-site \.public-header > \[data-testid="public-menu-open"\]\s*\{\s*display:inline-flex/);
  assert.match(navigation,/data-testid="public-sidebar"/);
  assert.match(navigation,/data-testid="public-menu-drawer"/);
});
test('public profile entry uses actual standalone OTP login in separate tab',()=>{
  assert.match(navigation,/href="\/app" class="public-icon-button"[^>]+data-testid="public-account-link"/);
  assert.ok(navigation.includes('href="/app"') && navigation.includes('data-testid="public-menu-account"'));
  assert.match(footer,/\['profile','Το προφίλ μου','\/app\/login','user'\]/);
  assert.match(footer,/target=\{id === 'profile' \? '_blank'/);
  for(const [name,source] of [['HomeHero',hero],['PublicNavigation',navigation],['PublicFooter',footer]])
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
});

test('homepage hero starts with the main title, without repeated branding or a numeric slide index',()=>{
  assert.match(hero,/<div class="public-hero-copy"[^>]*>\s*<h1 class="hero-copy-stack"/);
  assert.doesNotMatch(hero,/public-hero-brand|stadium-hero-index/);
  assert.match(hero,/data-testid="hero-slide-controls"/);
  assert.match(hero,/data-testid="hero-slide-toggle"/);
  assert.match(hero,/data-testid="public-hero-countdown"/);
});

test('public app entry is a primary same-context destination and compact header preserves it',()=>{
 assert.match(navigation,/data-testid="public-account-link"><Icon name="user" size=\{21\} \/><span class="public-app-label"/);
 assert.ok(navigation.indexOf('data-testid="public-menu-account"')<navigation.indexOf('data-testid="public-menu-navigation"'));
 assert.match(navigation,/class="public-menu-app-entry" href="\/app"/);
 assert.doesNotMatch(navigation,/href="\/app"[^>]*target="_blank"/);
});
