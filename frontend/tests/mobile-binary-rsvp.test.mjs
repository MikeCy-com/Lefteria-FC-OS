import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const component = name => readFileSync(new URL('../src/lib/mobile/components/'+name+'.svelte',import.meta.url),'utf8');

test('parent and player RSVP controls offer only going and not going with accessible icons',()=>{
  const parent=component('MobileParentHome');
  const player=component('MobileRoleHome');
  assert.match(parent,/\[\['going','Θα έρθει'\],\['not_going','Δεν θα έρθει'\]\]/);
  assert.match(player,/\[\['going','Θα έρθω'\],\['not_going','Δεν θα έρθω'\]\]/);
  for(const source of [parent,player]){
    assert.doesNotMatch(source,/\['maybe','Ίσως'\]/);
    assert.match(source,/aria-label=\{choice\[1\]\}/);
    assert.match(source,/name=\{choice\[0\]==='going'\?'check':'close'\}/);
  }
  assert.doesNotMatch(parent,/answerPending\(event,'maybe'\)/);
  assert.match(parent,/answerPending\(event,'going'\)/);
  assert.match(parent,/answerPending\(event,'not_going'\)/);
});

test('calendar uses two choices without changing legacy response decoding',()=>{
  const calendar=component('MobileCalendar');
  assert.match(calendar,/const responseChoices = \['going','not_going'\] as const/);
  assert.doesNotMatch(calendar,/responseButton\(item, 'maybe'/);
  assert.match(calendar,/aria-label=\{AVAILABILITY_LABELS\[value\]\}/);
  assert.match(calendar,/value === 'maybe'/);
});

test('team replies distinguish saved decisions from legacy and missing responses',()=>{
  const team=component('MobileParentTeam');
  assert.match(team,/r.status==='going' \|\| r.status==='not_going'/);
  assert.match(team,/r.status==='going'\?'check':'close'/);
  assert.match(team,/class="rsvp-sr-only"\>\{teamRsvpLabels\[r.status\]\}/);
  assert.match(team,/aria-hidden="true">—/);
});

test('calendar binary icon wrappers are visible outside the mobile-only media query',()=>{
  const calendar=component('MobileCalendar');
  assert.match(calendar,/\.choice-icon\s*\{\s*display:inline-flex/);
  const css=calendar.slice(calendar.indexOf('<style>'));
  const rules=[...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)];
  for(const [,selector,body] of rules){
    if(selector.includes('.choice-icon')) assert.doesNotMatch(body,/display:\s*none/);
  }
  assert.doesNotMatch(calendar,/data-choice="maybe"/);
});

test('staff response lists display check and cross while retaining legacy and unanswered labels',()=>{
  for(const name of ['MobileCalendar','MobileMatchPreparation']){
    const source=component(name);
    assert.match(source,/player.status==='going' \|\| player.status==='not_going'/);
    assert.match(source,/name=\{player.status==='going'\?'check':'close'\}/);
    assert.match(source,/class="rsvp-sr-only"/);
    assert.match(source,/:else\}\{(?:responseLabel\(player.status\)|label\(matchAvailability\(player.status\)\))\}/);
  }
});
