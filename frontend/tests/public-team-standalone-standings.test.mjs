import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {navigationOwner,publicNavigation,navigationLinkCurrent} from '../src/lib/public/navigation.ts';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
test('First Team standings preserve direct URLs under the team navigation',()=>{
 const path='/team/standings';
 assert.equal(navigationOwner(path),'team');
 assert.equal(navigationLinkCurrent(path,path),'page');
 assert.equal(navigationLinkCurrent('/team',path),undefined);
 assert.ok(publicNavigation.find(x=>x.id==='team').items.some(([id,,href])=>id==='standings'&&href===path));
 const team=read('src/routes/team/+page.svelte');
 assert.doesNotThrow(()=>compile(team,{filename:'team/+page.svelte',generate:'server'}));
 assert.match(team,/{:else if data.tab === 'standings'}\s*<div id="standings"/);
 assert.doesNotMatch(team,/href="[^"]*#standings"/);
 assert.match(team,/const destination=withTeam\('\/team\/standings'\); if\(destination&&.*\)window\.location\.replace\(destination\)/);
 assert.match(read('src/lib/server/public-sections.ts'),/url.pathname==='\/team\/standings'\?'standings'/);
});
