import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';

const page=readFileSync(new URL('../src/routes/trials/+page.svelte',import.meta.url),'utf8');
const css=readFileSync(new URL('../src/lib/public/public.css',import.meta.url),'utf8');
const loader=readFileSync(new URL('../src/routes/trials/+page.server.ts',import.meta.url),'utf8');

test('first-team trials retain original Lefteria branding and closed state',()=>{
  for(const id of ['trials-page','trials-back-link','trials-headline','trials-closed'])
    assert.ok(page.includes('data-testid="'+id+'"'),id);
  assert.ok(page.includes('PublicShell'));
  assert.ok(page.includes('navigationGroups={data.navigationGroups}'));
  assert.ok(page.includes('organization="lefteria_fc"'));
  assert.doesNotMatch(page,/<main\b/);
  assert.match(page,/<p class="team-badge">Πρώτη ομάδα<\/p>/);
  assert.match(page,/data\.trialSettings\.subtitle \|\| "Επίσημες πληροφορίες για τα δοκιμαστικά της πρώτης ομάδας\."/);
  assert.ok(page.includes('Οι εγγραφές για δοκιμαστικά είναι προσωρινά κλειστές. Παρακαλούμε δοκιμάστε ξανά σύντομα.'));
  assert.match(page,/id="trials-closed-heading">ΟΙ ΑΙΤΗΣΕΙΣ ΔΕΝ ΕΙΝΑΙ ΑΚΟΜΗ ΑΝΟΙΧΤΕΣ/);
  assert.ok(css.includes('#f6bb38'));
  assert.ok(css.includes("'Fira Sans'"));
  assert.ok(page.includes('href="/team"'));
  assert.ok(page.includes('href="/contact"'));
});

test('first-team trial page never suggests unverified live enrollment or collects athletes data',()=>{
  assert.match(page,/aria-labelledby="trials-closed-heading"/);
  assert.doesNotMatch(page,/<form\b|<input\b|<textarea\b|axios|fetch\(|on:submit|onsubmit|data-testid="trials-success"/i);
  assert.doesNotMatch(loader,/POST|insert|write|twilio|grant/i);
  assert.ok(loader.includes('loadPublicSite'));
});
