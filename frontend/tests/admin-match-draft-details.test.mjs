import test from 'node:test';
import assert from 'node:assert/strict';
import {validMatchQueueRow} from '../src/lib/admin/group-match-queue.ts';
const id='11111111-1111-4111-8111-111111111111';
const row={opponent_id:id,playing_field_id:id,match_date:'2027-04-10',kickoff_local:'17:00',home_game:true,competition:'Friendly',arrival_local:'16:30',match_type:'friendly',google_maps_url:'https://maps.app.goo.gl/test'};
test('match metadata travels in validated single and bulk draft input',()=>{
 assert.equal(validMatchQueueRow(row),true);
 assert.equal(validMatchQueueRow({...row,arrival_local:'18:00'}),false);
 assert.equal(validMatchQueueRow({...row,match_type:'invalid'}),false);
 assert.equal(validMatchQueueRow({...row,google_maps_url:'javascript:alert(1)'}),false);
});

import {readFileSync} from 'node:fs';
test('new opponents and fields are created in the existing authorized shared catalog, not as free text',()=>{
 const panel=readFileSync(new URL('../src/lib/admin/AdminGroupMatchDraftPanel.svelte',import.meta.url),'utf8');
 assert.match(panel,/canCreateCatalog=\$derived\(mayWrite&&scope\?\.can_write_catalog===true\)/);
 assert.match(panel,/scope_id:selectedScope,name:catalogName.trim\(\)/);
 assert.match(panel,/row.id===savedId&&row.scope_id===selectedScope&&row.is_active/);
 assert.match(panel,/if\(kind==='opponent'\)opponentId=savedId/);
});
