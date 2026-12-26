import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=path=>readFileSync(new URL('../'+path,import.meta.url),'utf8');
const skin=read('src/lib/public/club-polish.css');
const base=read('src/lib/public/public.css');
const person=read('src/lib/public/PublicPersonProfile.svelte');
const shell=read('src/lib/public/PublicShell.svelte');
const nav=read('src/lib/public/navigation.ts');

test('public section and page titles use a single vertical gold accent',()=>{
  const section=skin.match(/\.public-site :is\(\.public-section-heading,\.section-heading\) h2::before,[^{]*\{([^}]+)\}/)?.[1];
  assert.ok(section,'canonical heading accent rule missing');
  assert.match(section,/content:""/);
  assert.match(section,/flex:0 0 var\(--club-title-mark\)/);
  assert.match(section,/background:var\(--public-gold\)/);
  assert.doesNotMatch(section,/box-shadow|skew|gradient/);
  assert.doesNotMatch(base,/\.public-site \.section-heading h2::before/);
  assert.match(read('src/lib/public/club-site.css'),/border-inline-start: var\(--club-title-mark\) solid var\(--lf-color-accent\)/);
  for (const sheet of ['lib/public/club-home.css','routes/team/+page.svelte']) {
    const mark=read('src/'+sheet).match(/\.(?:club-story-label|team-edition)::before\s*\{([^}]+)\}/)?.[1];
    assert.match(mark,/var\(--club-title-mark\)/);
    assert.doesNotMatch(mark,/box-shadow|skew|gradient/);
  }
});

test('player profile preserves the published identity, portrait and verified statistics',()=>{
  assert.match(person,/data-testid=\{player \? "player-hero" : undefined\}/);
  assert.match(person,/data-testid=\{player \? 'player-hero-photo' : undefined\}/);
  assert.match(person,/data-testid="player-stat-bars"/);
  assert.match(person, /grid-template-columns: minmax\(0, 280px\) minmax\(0, 1fr\) minmax\(0, 280px\)/);
  assert.ok(person.indexOf('{@render portrait()}') < person.indexOf('<div class="player-nameplate">'));
  assert.ok(person.indexOf('<div class="player-nameplate">') < person.indexOf('<aside class="player-record">'));
  assert.match(person, /width: min\(224px, 100%\); height: 288px/);
  // Hero metrics must remain sourced from published records: the exact
  // validated Academy response when available, otherwise the existing import.
  assert.match(person,/player && isAcademyPlayer && player\.team_type === 'Academy'\s*\? readAcademySportingProfile\(sportingProfile, player\.id\) : null/);
  assert.match(person,/const heroRecord = \$derived\(officialProfile\s*\? officialProfile\.current_season\?\.statistics \?\? officialProfile\.all_verified : player\?\.statistics\)/);
  assert.match(person,/heroRecord\?\.appearances/);
  assert.match(person,/heroRecord\?\.goals/);
  assert.match(person,/heroRecord\?\.assists/);
  assert.match(person,/heroRecord\?\.minutes_played/);
  assert.match(person,/\{#if officialProfile\}\s*<AcademySportingStatistics profile=\{officialProfile\} \/>/);
  assert.match(person,/item\.value !== null && item\.value !== undefined/);
  assert.match(person,/isAcademyPlayer/);
  assert.match(person,/PlayerStatistics statistics=\{player.statistics\}/);
  assert.match(person,/player-gallery/);
  assert.ok(compile(person,{filename:'PublicPersonProfile.svelte',generate:'server'}).js.code.length>100);
});

test('CMS menu pages are standalone without cross-organization borrowing',()=>{
  assert.match(shell,/legacyWebsiteAnchorDestination\(page.data\?\.websitePages\?\.\[organization\]/);
  assert.doesNotMatch(shell,/data-testid="public-embedded-page"/);
  assert.doesNotMatch(shell,/WebsitePageBlocks blocks=\{section.page.blocks\}/);
  assert.match(nav,/const expected='page-'\+owner\+'-'\+slug/);
  assert.ok(compile(shell,{filename:'PublicShell.svelte',generate:'server'}).js.code.length>100);
});
