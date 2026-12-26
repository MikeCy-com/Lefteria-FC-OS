import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';

const read = name => readFileSync(new URL('../src/lib/mobile/components/Mobile' + name + '.svelte', import.meta.url), 'utf8');
const prep = read('MatchPreparation');
const panel = read('Matchday');

test('match panels compile without warnings and do not persist data or bypass the mobile controller', () => {
  for (const source of [prep, panel]) {
    assert.deepEqual(compile(source, { generate: 'client' }).warnings, []);
    assert.doesNotMatch(source, /localStorage|sessionStorage|fetch\(|navigator\.share/);
  }
});

test('roster coverage and filtered results describe loaded players only, with keyboard focus on reset', () => {
  assert.match(prep, /summary\.total-summary\.counts\.unanswered/);
  assert.match(prep, /value=\{answered\} max=\{summary\.total\}/);
  assert.match(prep, /αφορούν μόνο τους φορτωμένους παίκτες/);
  assert.match(prep, /search='';filter='all';searchBox\.focus\(\)/);
  assert.match(prep, /visible\.length\} \/ \{summary\.total/);
  assert.doesNotMatch(prep, /onRespond|onSubmit/);
});

test('pending reports and retries cannot be resubmitted for a different child', () => {
  assert.match(panel, /dirty&&!confirm\([\s\S]*?select\.value=player;[\s\S]*?resetDraft\(\);player=next/);
  assert.match(panel, /!value\.own_player_ids\.includes\(player\)\)\{resetDraft\(\)/);
  assert.match(panel, /function resetDraft\(\)\{[\s\S]*?homeScore=undefined;awayScore=undefined;resetRequest\(\)/);
  assert.match(panel, /if\(busy\|\|submitted\|\|expired\|\|!data\?\.open/);
  assert.match(panel, /requestId\?\?=crypto\.randomUUID\(\)/);
  assert.match(panel, /if\(command\.action==='submit'\)resetDraft\(\)/);
  assert.doesNotMatch(panel, /bind:value=\{player\}/);
});

test('expiry hides voting and submission without inventing closed results', () => {
  assert.match(panel, /return \(\)=>clearTimeout\(timer\)/);
  assert.match(panel, /Date\.now\(\)>=Date\.parse\(data\.closes_at\)/);
  assert.match(panel, /data\.open&&!expired[\s\S]*?:else if data\.open\}[\s\S]*?Ανανέωση[\s\S]*?:else\}[\s\S]*?data\.winners/);
  assert.match(panel, /data\.my_vote_player_id===p\.id/);
});

test('staff review keeps reasons keyed to pending reports and activation requires verified data', () => {
  assert.match(panel, /pendingOnly\?pending:staffData\.reports as report \(report\.id\)/);
  assert.match(panel, /reasons\[report\.id\]/);
  assert.match(panel, /action==='reject'&&!reason/);
  assert.match(panel, /!staff\|\|!staffData\|\|window\|\|busy\|\|!confirmed\|\|!finished/);
  assert.match(panel, /staffData=null;window=null;confirmed=false/);
  assert.match(panel, /controller\.openMatchday[\s\S]*?if\(marker===generation\)/);
});
