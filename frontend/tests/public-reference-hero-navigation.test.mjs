import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=p=>readFileSync(new URL('../src/lib/public/'+p,import.meta.url),'utf8');
const hero=read('HomeHero.svelte');
const reference=read('club-home.css');
const styles=read('club-site.css');
const navigation=read('PublicNavigation.svelte');
const footer=read('PublicFooter.svelte');

test('homepage opens with the Academy player and keeps separate published covers for both slides',()=>{
  assert.ok(hero.includes('src: academyBanner, fallback: publicImages.hero'));
  assert.ok(hero.includes('src: firstTeamBanner || club?.stadium_image_url, fallback: publicImages.pitch'));
  assert.match(hero,/firstTeamHeroBanner\(site\?\.teams\)/);
  assert.match(hero,/const academySlide = \$derived\(index === 0\)/);
  assert.match(hero,/data-testid="hero-carousel"/);
  assert.match(hero,/data-testid="public-hero-fixture"/);
  assert.match(hero,/data-testid="hero-slide-controls"/);
  assert.match(reference,/\.club-hero-layout\s*\{[^}]*display: grid/);
  assert.match(reference,/\.club-hero-image\.is-active\s*\{\s*opacity: 1/);
  assert.match(reference,/\.club-fixture-strip \.public-hero-fixture/);
});
test('homepage still shows an honest next-match panel when future fixtures are unavailable',()=>{
  assert.match(hero, /class:public-hero-fixture-empty=\{!fixture\}/);
  assert.match(hero, /data-state=\{fixture \? undefined : 'unavailable'\}/);
  assert.match(hero, /site \? 'Δεν έχει δημοσιευτεί επόμενος αγώνας'/);
  assert.match(hero, /'Το πρόγραμμα δεν είναι διαθέσιμο'/);
  assert.match(hero, /data-testid="hero-fixture-schedule"/);
  assert.match(hero, /href="\/team\?tab=schedule"/);
  assert.ok(compile(hero,{filename:'HomeHero.svelte',generate:'server'}).js.code.length>100);
});

test('one next-match strip follows the hero controls and stacks its contents on compact screens',()=>{
  assert.equal((hero.match(/data-testid="public-hero-fixture"/g) ?? []).length, 1);
  assert.match(hero, /href="\/team\?tab=schedule" class="club-fixture-overview" aria-label="Όλο το πρόγραμμα της πρώτης ομάδας"/);
  assert.match(hero, /class="club-hero-layout"[\s\S]*class="club-hero-media"[\s\S]*class="club-fixture-strip"/);
  assert.match(reference, /\.club-fixture-strip \{\s*grid-column: 1 \/ -1;\s*grid-row: 3;/);
  assert.match(reference, /\.club-fixture-strip \.public-hero-fixture \{[^}]*grid-template-columns: minmax\(0, 1fr\);[\s\S]*@container \(min-width: 640px\)/);
});

test('compact masthead preserves a usable menu trigger while desktop shows a labeled side rail',()=>{
  assert.match(styles,/\.club-main-navigation \{\s*display: none/);
  assert.match(styles,/@media \(min-width: 1024px\)[\s\S]*?\.club-main-navigation \{ display: flex; \}/);
  assert.match(navigation,/class="public-icon-button club-menu-trigger"[^>]+aria-haspopup="dialog"/);
  assert.match(navigation,/data-testid="public-sidebar"/);
  assert.match(navigation,/data-testid="public-menu-drawer"/);
});
test('public app entry opens the PWA and the mobile sign-in link reaches dedicated OTP login',()=>{
  assert.match(navigation,/href="\/app" class="public-icon-button"[^>]+data-testid="public-account-link"/);
  assert.ok(navigation.includes('href="/app"') && navigation.includes('data-testid="public-menu-account"'));
  assert.match(footer,/\['profile','Σύνδεση με κινητό','\/app\/login','user'\]/);
  assert.match(footer,/target=\{id === 'profile' \? '_blank'/);
  for(const [name,source] of [['HomeHero',hero],['PublicNavigation',navigation],['PublicFooter',footer]])
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
});

test('homepage hero starts with the main title, without repeated branding or a numeric slide index',()=>{
  assert.match(hero,/<div class="club-hero-copy"[^>]*>\s*<h1 class="club-slide-stack"/);
  assert.doesNotMatch(hero,/public-hero-brand|stadium-hero-index|stadium-hero-chapter/);
  assert.match(hero,/data-testid="hero-slide-controls"/);
  assert.match(hero,/data-testid="hero-slide-toggle"/);
  assert.match(hero,/data-testid="public-hero-countdown"/);
});
