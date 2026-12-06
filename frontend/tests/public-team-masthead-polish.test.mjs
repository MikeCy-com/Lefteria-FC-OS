import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const team=readFileSync(new URL('../src/routes/team/+page.svelte',import.meta.url),'utf8');
const browser=readFileSync(new URL('../scripts/ui-visual-audit.mjs',import.meta.url),'utf8');

test('First Team hero compiles and never borrows an Academy banner',()=>{
  assert.ok(compile(team,{filename:'routes/team/+page.svelte',generate:'server'}).js.code.length>100);
  assert.match(team,/const teamHeadingPhoto = \$derived\(/);
  assert.match(team,/selectedTeam\?\.organization_id === 'lefteria_fc' \? selectedTeam\.banner_url : null/);
  assert.match(team,/data\.site\?\.club\?\.stadium_image_url \|\| publicImages\.pitch/);
  assert.match(team,/data-testid="team-heading-photo"/);
  assert.match(team,/<PublicImage src=\{teamHeadingPhoto\} alt="" eager/);
  assert.doesNotMatch(team,/teamHeadingPhoto[^;]*publicImages\.academy/);
  assert.match(team,/organization="lefteria_fc" sponsors=\{data\.sections\?\.sponsors \?\? \[\]\}/);
});

test('First Team shares one tab bar across its editorial overview and functional views',()=>{
  assert.match(team,/class:team-secondary-page=\{data\.tab !== 'overview'\}/);
  assert.match(team,/\.team-heading-photo :global\(img\[data-fallback="true"\]\)/);
  assert.match(team,/@media\(max-width:767px\)/);
  assert.match(team,/overflow-x:auto/);
  assert.match(team,/focus-visible/);
  assert.match(team,/\['overview','Η ΟΜΑΔΑ'\]/);
  assert.match(team,/\['venues','ΓΗΠΕΔΑ'\]/);
});

test('real Chromium screenshots measure the Team masthead and its tab bar',()=>{
  assert.match(browser,/teamHeading:rect\('\.team-heading:not\(\.team-secondary-page\)'\)/);
  assert.match(browser,/teamCover:rect\('\[data-testid="team-heading-photo"\]'\)/);
  assert.match(browser,/teamTabs:rect\('\.team-heading \.team-tabs'\)/);
  assert.match(browser,/route\.name==='first-team'/);
  assert.match(browser,/first-team: photographic club hero and working tabs/);
});
