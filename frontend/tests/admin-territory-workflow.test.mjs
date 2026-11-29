import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {territorySlug} from '../src/lib/admin/territory-slug.ts';
const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
test('town and site URL identifiers are suggested from names without a mandatory technical field',()=>{
 assert.equal(territorySlug('Λεμεσός'),'lemesos');
 assert.equal(territorySlug('Κάτω Πολεμίδια'),'kato-polemidia');
 assert.equal(territorySlug('  Pafos Centre  '),'pafos-centre');
 assert.equal(territorySlug('!!!'),'');
});
test('territory workspaces switch inside the same verified town and site',()=>{
 const page=read('routes/admin/territories/+page.svelte');
 const groups=read('routes/admin/groups/+page.svelte');
 assert.doesNotThrow(()=>compile(page,{filename:'territories.svelte',generate:'server'}));
 assert.doesNotThrow(()=>compile(groups,{filename:'groups.svelte',generate:'server'}));
 for(const name of ['cities','locations','groups','opponents','fields','bases','matches','finance','access'])assert.ok(page.includes("id:'"+name+"'"),name);
 assert.match(page,/tab='locations';showLocationForm=true/);
 assert.match(page,/tab='groups'/);
 assert.match(page,/selectedScope\.academy_city_id!==cityId/);
 assert.match(page,/g.scope_id===selectedScope\?\.id && g.location_id===locationId/);
 assert.match(page,/scope_id:selectedScope.id,name:enteredName.trim\(\)/);
 assert.match(page,/crest_url:academyOpponentCrest.trim\(\)/);
 assert.match(page,/new=1&location_id=/);
 assert.match(groups,/creationLocations.find\(item=>item.id===creationLocationId\)/);
 assert.match(groups,/pendingLocationId=\(raw as Record<string,unknown>\).id as string/);
});
