import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {compile} from 'svelte/compiler';

const filename = 'src/routes/academy/registration/+page.svelte';
const page = readFileSync(new URL('../'+filename, import.meta.url), 'utf8');

test('all five step headings describe progress and only completed steps allow returning', () => {
  const {warnings} = compile(page, {filename, generate:'client'});
  assert.deepEqual(warnings.filter(w => w.code.startsWith('a11y_') || w.code==='non_reactive_update'), []);
  assert.match(page, /id="registration-progress"[^>]*>\s*Βήμα \{currentStep\} από \{steps\.length\}/);
  assert.equal(page.match(/<h2 [^>]*tabindex="-1" aria-describedby="registration-progress"/g)?.length, 5);
  assert.match(page, /aria-current=\{currentStep===index\+1\?'step':undefined\}/);
  assert.match(page, /<button type="button" class="registration-step" disabled=\{pending\|\|index\+1>=currentStep\}\s+onclick=\{\(\)=>void goToStep\(index\+1\)\}/);
  assert.match(page, /if\(validate\(currentStep\)\)void goToStep/);
  assert.match(page, /focusSection\(stepHeading\)/);
});

test('identity requirements precede personal data and navigation keeps files in memory only', () => {
  const preparation = page.indexOf('data-testid="registration-preparation"');
  const firstInput = page.indexOf('data-testid="player-first-name"');
  assert.ok(preparation > 0 && preparation < firstInput);
  const guidance = page.slice(preparation, firstInput);
  for (const text of ['πιστοποιητικό γέννησης','δύο όψεις της ταυτότητας','ημερομηνία λήξης','10 MB ανά αρχείο']) {
    assert.ok(guidance.includes(text), text);
  }
  assert.doesNotMatch(page, /localStorage|sessionStorage|indexedDB/);
  assert.doesNotMatch(page.slice(page.indexOf('async function goToStep'), page.indexOf('async function submit')), /fetch\(|uploadDocuments\(/);
});

test('receipt and rejection receive focus, while failed document uploads retry separately', () => {
  assert.match(page, /<h1 use:focusSection tabindex="-1">Η Αίτηση Υποβλήθηκε/);
  assert.match(page, /role="alert" use:focusSection tabindex="-1" data-testid="registration-submit-error"/);
  const outcome = page.slice(page.indexOf('data-testid="registration-success"'), page.indexOf('<header class="registration-heading"'));
  assert.match(outcome, /documentUploadStatus==='incomplete'[\s\S]*onclick=\{\(\)=>void uploadDocuments\(\)\}[\s\S]*data-testid="retry-child-uploads"/);
  assert.doesNotMatch(outcome, /type="submit"|<form|uploadTokens\[/);
});
