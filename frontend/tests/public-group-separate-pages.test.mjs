import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {GROUP_PAGES,groupPagePath,isGroupPage,legacyGroupSection} from '../src/lib/public/group-pages.ts';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
test('group pages have distinct canonical paths and legacy section bookmarks map safely',()=>{
 const group={id:'u12',name:'U12'};
 const paths=GROUP_PAGES.map(([key])=>groupPagePath(group,key));
 assert.equal(new Set(paths).size,6);
 assert.equal(paths[0],'/academy/u12--u12');
 assert.equal(paths[1],paths[0]+'/training');
 assert.equal(legacyGroupSection('#statistics'),'statistics');
 assert.equal(legacyGroupSection('#//evil.test'),null);
 assert.equal(isGroupPage('private'),false);
});
test('group pages render one selected section with independent titles and keep existing scoped projection',()=>{
 const ui=read('src/routes/academy/[slug]/+page.svelte'),loader=read('src/routes/academy/[slug]/+page.server.ts');
 assert.doesNotThrow(()=>compile(ui,{filename:'+page.svelte',generate:'server'}));
 for(const [section] of GROUP_PAGES)assert.ok(ui.includes("data.section==='"+section+"'"),section);
 assert.doesNotMatch(ui,/href="#(?:roster|training|matches|results|statistics|gallery)"/);
 assert.match(loader,/isGroupPage\(section\)/);
 assert.match(loader,/groupPagePath\(group,section\)/);
 assert.match(loader,/player\.academy_group_ids\.includes\(group.id\)/);
 assert.match(loader,/needsSections \? await requestSections\('lefteria_fc_academy'\)/);
 assert.match(ui,/canonicalPath=\{data.canonicalPath\}/);
});
