import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {managementOwner} from '../src/lib/mobile/management-scope.ts';
import {mobileSectionGroups} from '../src/lib/mobile/section-directory.ts';
import {validCoachText,rosterFeedbackHref} from '../src/lib/mobile/coach-feedback-composer.ts';

const view=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');

test('role-specific controls compile without accessibility or stale binding warnings',()=>{
  for(const name of ['ManagementTeams','CoachFeedbackTargets','CoachFeedbackComposer','PlayerCoachFeedback','Family']){
    const {warnings}=compile(view(name),{filename:'Mobile'+name+'.svelte',generate:'client'});
    assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')||w.code==='non_reactive_update'),[],name);
  }
});

test('management discovery keeps assigned rooms grouped by their verified organization',()=>{
  const teams=view('ManagementTeams');
  const context={scope_mode:'super_admin',organization_id:'lefteria_fc',requires_organization_selection:false,
    available_organizations:[{id:'lefteria_fc'},{id:'lefteria_fc_academy'}]};
  assert.equal(managementOwner(context,'lefteria_fc_academy'),false);
  assert.equal(managementOwner({...context,organization_id:null},'lefteria_fc_academy'),true);
  assert.match(teams,/items\.some\(item=>!managementOwner\(scope,item\.organization_id\)\)/);
  assert.match(teams,/room=>room\.organization_id===owner\.id/);
  assert.match(teams,/tab:'chat',organization_id:owner\.id,group:room\.group_id/);
  assert.doesNotMatch(teams,/localStorage|sessionStorage|fetch\(/);
});

test('coach directory returns to search and the guidance matches manual draft validation',()=>{
  const targets=view('CoachFeedbackTargets'),composer=view('CoachFeedbackComposer');
  assert.match(targets,/selectOrganization\('all'\);\s+searchField\?\.focus\(\)/);
  const selected={id:'player-1',organization_id:'lefteria_fc_academy'};
  assert.equal(new URL(rosterFeedbackHref(selected),'https://club.invalid').searchParams.get('recipient'),'lefteria_fc_academy:player-1');
  assert.equal(validCoachText('λόγος ',5,500),false);
  assert.equal(validCoachText('λόγος',5,500),true);
  assert.equal(validCoachText('λέξη\nλέξη',5,500),false);
  assert.match(composer,/!validCoachText\(text,min,max\)/);
  assert.match(composer,/!acknowledgeApproval\|\|!validCoachText\(finalText,30,1600\)/);
  assert.match(composer,/busy\|\|!acknowledgeDelivery/);
});

test('player search is confined to the loaded inbox and fan actions retain dedicated destinations',()=>{
  const player=view('PlayerCoachFeedback');
  assert.match(player,/items\.filter\(item=>normalize\(item\.coach_name\+' '\+item\.message\)/);
  assert.match(player,/items=\[\];nextOffset=null;query=''/);
  assert.doesNotMatch(player,/localStorage|sessionStorage|fetch\(|controller\.[^\n]*query/);
  const route=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
  const games=route.split('data-testid="mobile-gamehub"')[1].split('</section>')[0];
  for(const tab of ['predict','matches','potm'])assert.ok(games.includes("openTab('"+tab+"')"));
  for(const surface of ['directory','desktop']){
    const groups=mobileSectionGroups('fan',surface);
    for(const tab of ['traininghub','hub']){
      assert.deepEqual(groups.filter(group=>group.tabs.includes(tab)).map(group=>group.id),tab==='traininghub'?['learning']:[]);
      assert.equal(games.includes("openTab('"+tab+"')"),false);
    }
  }
  assert.match(route,/\{#each filteredDirectory as group[\s\S]*?\{#each group\.tabs as tab[\s\S]*?openTab\(tab\)/);
  assert.match(games,/href="\/app\?tab=more#fan-club-polls"/);
});
