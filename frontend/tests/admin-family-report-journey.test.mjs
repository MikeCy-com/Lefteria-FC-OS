import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const source = path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
const composer=source('lib/admin/CoachFamilyReports.svelte');
const page=source('routes/admin/family-reports/+page.svelte');

test('both coach entry points gate the same report composer by identity and assigned messaging rights',()=>{
  for(const entry of [page,source('routes/admin/evaluations/+page.svelte')]){
    assert.match(entry,/role==='coach' && hasAdminPermission\(\$auth\.session\.user\.permissions,'messages:write_assigned'\)/);
    assert.match(entry,/\{#key \$auth\.session\.user\.id\}<CoachFamilyReports user=\{\$auth\.session\.user\}/);
  }
  assert.match(page,/status==='anonymous'\)void goto\('\/admin\/login'/);
  assert.match(page,/role="alert"/);
  for(const file of [page,composer])assert.deepEqual(compile(file,{generate:'client'}).warnings,[]);
});

test('local search leaves the selected audience intact and switching can keep the unsent draft',()=>{
  assert.match(composer,/matches=\$derived\(players\.filter/);
  assert.match(composer,/selected&&outsideSearch/);
  for(const target of ['owner','playerId']){
    assert.ok(composer.includes('if(!mayLeave()){select.value='+target+';return;}'));
  }
  assert.match(composer,/navigation\.willUnload\|\|!mayLeave\(\)/);
  assert.match(composer,/clearDraft\(\);\s*playerId=select\.value/);
  assert.match(composer,/result\.organization_id!==targetOwner/);
  assert.match(composer,/return \(\)=>abort\.abort\(\)/);
  assert.doesNotMatch(composer,/localStorage|sessionStorage|@html|innerHTML/);
});

test('the preview is private, preserves the 1600 character limit and shares the same guarded submission',()=>{
  assert.match(composer,/data-testid="admin-report-preview">\{report\.trim\(\)\}/);
  assert.match(composer,/textarea [^>]+disabled=\{publishing\} required maxlength="1600"/);
  assert.equal(composer.match(/method:'POST'/g)?.length,1);
  assert.match(composer,/previousText!==text\)\{previousText=text;requestId=crypto\.randomUUID\(\)/);
  assert.match(composer,/body:JSON\.stringify\(\{request_id:requestId,text\}\)/);
  assert.match(composer,/receipt\.organization_id!==targetOwner\|\|receipt\.player_id!==target\.id/);
  assert.match(composer,/active===revision&&owner===targetOwner&&playerId===target\.id/);
  assert.match(composer,/if\(active===revision\)publishing=false/);
});
