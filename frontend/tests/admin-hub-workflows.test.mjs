import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {newQuizQuestion,validAdminQuizDraft,validAdminQuizQuestion} from '../src/lib/admin/player-quiz-editorial.ts';
import {validFanHubOverview} from '../src/lib/admin/hub-fan-overview.ts';

const page=name=>readFileSync(new URL('../src/routes/admin/hub/'+name+'/+page.svelte',import.meta.url),'utf8');
const quizzes=page('player-quizzes');
const subscriptions=page('subscriptions');

test('quiz discovery keeps the scoped index separate from reviewer answers and verified player records',()=>{
  assert.deepEqual(compile(quizzes,{generate:'client'}).warnings,[]);
  assert.match(quizzes,/view=\$state<[^>]+>\('list'\)/);
  assert.match(quizzes,/results=\$derived\(items\.filter/);
  assert.match(quizzes,/results\.length\} από \{items\.length\}/);
  assert.match(quizzes,/if manager\}\s*<button id=\{'quiz-'/);
  assert.match(quizzes,/!permitted\.includes\(owner\)\|\|!manager\|\|busy/);
  assert.match(quizzes,/current===activeDetailRequest&&organization===owner/);
  assert.match(quizzes,/getElementById\('quiz-'\+id\)\?\.focus\(\)/);
  assert.match(quizzes,/role==='super_admin' && organization && positionsOpened/);
  assert.doesNotMatch(quizzes,/localStorage|sessionStorage|@html/);
});

test('question progress and submission share the editor validation and protect unsaved changes',()=>{
  const ready={...newQuizQuestion(),prompt:'Ποια είναι η σωστή απάντηση;',choices:['Α','Β','Γ','Δ']};
  const draft={title:'Εβδομαδιαίο κουίζ',week_number:520,position:'all',topic:'general',
    questions:[ready,ready,newQuizQuestion()]};
  assert.deepEqual(draft.questions.map(validAdminQuizQuestion),[true,true,false]);
  assert.equal(validAdminQuizDraft(draft),false);
  draft.questions[2]=ready;
  assert.equal(validAdminQuizDraft(draft),true);
  assert.equal(validAdminQuizDraft({...draft,questions:Array(21).fill(ready)}),false);
  assert.match(quizzes,/questions\.map\(validAdminQuizQuestion\)/);
  assert.match(quizzes,/beforeNavigate\(navigation=>/);
  assert.match(quizzes,/questions\.some\(started\)&&!confirm/);
  assert.match(quizzes,/fieldset hidden=\{index!==currentQuestion\} disabled=\{busy\}/);
  assert.match(quizzes,/disabled=\{busy\|\|!draftValid\}/);
});

test('subscription view retains a granted selection, validates its aggregate and exposes no payment action',()=>{
  assert.deepEqual(compile(subscriptions,{generate:'client'}).warnings,[]);
  assert.match(subscriptions,/owner=\$derived\(hubRouteOrganization\(page\.url\.searchParams,permitted\)\)/);
  assert.match(subscriptions,/destination\.searchParams\.set\('organization_id',next\)/);
  assert.match(subscriptions,/if\(!browser\|\|!selected\|\|!permitted\.includes\(selected\)\)return/);
  assert.match(subscriptions,/\{#if permitted\.length&&!owner\}/);
  assert.match(subscriptions,/hubReturnHref\(\$auth\.session\?\.user\?\?null,owner,'hub-fans'\)/);
  assert.match(subscriptions,/overview&&overview\.organization_id===owner/);
  assert.match(subscriptions,/recorded_active-overview\.counts\.verified_active/);
  assert.doesNotMatch(subscriptions,/method:|\/checkout|localStorage|sessionStorage|@html/);
  const data={organization_id:'lefteria_fc',as_of:'2026-12-10T12:00:00Z',plans:[],
    counts:{total_records:50,pending:8,recorded_active:32,verified_active:29,past_due:2,cancelled:5,expired:3}};
  assert.equal(validFanHubOverview(data,'lefteria_fc'),true);
  assert.equal(validFanHubOverview(data,'lefteria_fc_academy'),false);
  data.counts.verified_active=33;
  assert.equal(validFanHubOverview(data,'lefteria_fc'),false);
});
