import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {compile} from 'svelte/compiler';
import {filterRegistrations,registrationPageSummary} from '../src/lib/admin/academy-registration-triage.ts';

const sample = {applicant_first_name:'Άρης',applicant_last_name:'Ιωάννου',guardian_name:'Ελένη Ιωάννου'};
const rows = [
  {...sample,id:'A',status:'approved',onboarded_player_id:'player-a'},
  {...sample,id:'B',status:'approved',onboarded_player_id:null},
  {...sample,id:'C',status:'needs_information'},
  {...sample,id:'D',status:'pending'}
];

test('every page summary shortcut selects precisely the applications it counts',()=>{
  const totals=registrationPageSummary(rows);
  for(const [queue,count] of [['all',totals.loaded],['action',totals.needsAttention],
    ['linked',totals.linked],['needs_information',totals.awaitingGuardianInfo]]) {
    assert.equal(filterRegistrations(rows,queue,'').length,count,queue);
  }
  assert.deepEqual(filterRegistrations(rows,'linked','').map(row=>row.id),['A']);
  assert.deepEqual(filterRegistrations(rows,'approved','').map(row=>row.id),['A','B']);
  assert.equal(filterRegistrations(rows.slice(1),'linked','').length,0);
});

test('Greek searches handle accents, case, spaces and final sigma while keeping the queue filter',()=>{
  for(const query of ['ΑΡΗΣ','αρησ','Αρης   Ιωαννου','ΕΛΕΝΗ ΙΩΑΝΝΟΥ']) {
    assert.deepEqual(filterRegistrations(rows,'linked',query).map(row=>row.id),['A']);
  }
  assert.deepEqual(filterRegistrations(rows,'linked','other child'),[]);
});

test('compact CRM navigation and registration filters expose their state to keyboard users',()=>{
  const read=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
  const menu=read('lib/admin/AdminCrmWorkspaceNav.svelte');
  const inbox=read('routes/admin/academy-office/+page.svelte');
  for(const [filename,source] of [['menu.svelte',menu],['inbox.svelte',inbox]]) {
    assert.ok(compile(source,{filename,generate:'client'}).js.code.length>0);
  }
  assert.match(menu,/aria-expanded=\{expanded\}/);
  assert.match(menu,/link\.id===active/);
  const tile=read('lib/admin/AdminStatTile.svelte');
  assert.match(inbox,/<AdminStatTile\s+icon=\{queue\.icon\}[\s\S]*?pressed=\{applicationFilter===queue\.filter\}/);
  assert.match(inbox,/onclick=\{\(\)=>applicationFilter=queue\.filter\}/);
  assert.match(tile,/<button\b[^>]*aria-pressed=\{pressed\}/);
  assert.match(inbox,/bind:value=\{applicationFilter\}/);
  assert.match(inbox,/option value="linked"/);
  assert.match(inbox,/aria-busy=\{loading\}/);
});
