import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const source=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
const route=name=>source('routes/admin/'+name+'/+page.svelte');

test('new workspace controls compile for browser and server',()=>{
  for(const name of ['users','staff','communications','finance','documents']){
    for(const generate of ['client','server']){
      const {warnings}=compile(route(name),{generate,filename:name+'.svelte'});
      assert.deepEqual(warnings.map(w=>w.code),[],name);
    }
  }
});

test('secondary forms are native disclosures with separate directory controls',()=>{
  const staff=route('staff'),users=route('users');
  assert.match(staff,/role==='super_admin'\}[\s\S]*?<details[^>]+staff-create-disclosure[\s\S]*?<summary>[\s\S]*?<AdminNativeCoachForm[\s\S]*?<\/details>\s*\{\/if\}\s*<AdminCoachDirectoryPanel/);
  assert.match(users,/filtersChanged=\$derived\(searchDraft\.trim\(\)!==appliedSearch\|\|roleDraft!==appliedRole\|\|stateDraft!==appliedState/);
  assert.match(users,/class="access-filter-state" role="status"/);
  const communications=route('communications');
  assert.ok(communications.indexOf('id="comms-attachments"')<communications.indexOf('id="comms-messages"'));
  assert.match(communications,/data-testid="communications-refresh" onclick=\{\(\)=>reload\+\+\}/);
  assert.equal(communications.match(/href="\/admin\/announcements"/g)?.length,1);
  assert.match(communications,/<details class="admin-task-disclosure">[\s\S]*?id="comms-attachments"[\s\S]*?id="comms-messages"[\s\S]*?id="comms-notifications"[\s\S]*?<\/details>/);
  assert.deepEqual(communications.match(/href="\/admin\/marketing\/contact-inbox[^"]*"/g),['href="/admin/marketing/contact-inbox"']);
  assert.doesNotMatch(communications,/WebsiteContactInbox/);
});

test('document expiry filters use the scoped listing, hiding stale records and rejecting a mismatched upload',()=>{
  const docs=route('documents');
  assert.match(docs,/if\(uploadBusy\|\|!canUpload\|\|!validId\(selected\)\|\|selected!==playerId/);
  assert.match(docs,/if\(selected!==playerId\)clearUploadDraft\(\)/);
  assert.match(docs,/if listing&&selected===playerId/);
  assert.match(docs,/\['critical','warning','notice','watch'\]\.includes\(doc.status\)/);
  assert.match(docs,/each visibleDocuments as document \(document.id\)/);
  assert.equal(docs.match(/aria-pressed=\{expiryFilter/g)?.length,3);
});

test('finance keeps one VAT link and adjacent months inside supported reporting dates',()=>{
  assert.equal(route('finance').match(/href="\/admin\/settings\/pos-vat"/g)?.length,1);
  const overview=source('lib/admin/AdminFinanceOverview.svelte');
  assert.match(overview,/min="2020-01" max="2100-12"/);
  assert.match(overview,/return validMonth\(next\)\?next:''/);
  assert.match(overview,/disabled=\{!previousMonth\}/);
  assert.match(overview,/disabled=\{!nextMonth\}/);
});
