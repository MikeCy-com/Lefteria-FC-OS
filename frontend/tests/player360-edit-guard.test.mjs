import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {profileEditState,mayLeaveProfile,profileRequestCurrent,confirmedProfileWrite} from '../src/lib/admin/player360-edit-guard.ts';
test('dirty edits need explicit discard, pending writes cannot leave, revocation wins',()=>{
 assert.equal(profileEditState(true,false,false),'clean');
 assert.equal(profileEditState(true,true,false),'dirty');
 assert.equal(profileEditState(true,true,true),'saving');
 assert.equal(profileEditState(false,true,true),'clean');
 let prompts=0;const confirm=()=>{prompts++;return false;};
 assert.equal(mayLeaveProfile('clean',confirm),true);
 assert.equal(mayLeaveProfile('saving',confirm),false);
 assert.equal(prompts,0);
 assert.equal(mayLeaveProfile('dirty',confirm),false);
 assert.equal(prompts,1);
 assert.equal(mayLeaveProfile('dirty',()=>true),true);
});
test('private profile and parent navigation use the guard without intercepting permission revocation',()=>{
 const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
 const profile=read('AdminPlayerPrivateProfilePanel.svelte'),roster=read('AdminRosterPlayersPanel.svelte');
 for(const [name,source] of [['profile',profile],['roster',roster]])assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
 assert.ok(profile.includes('editingName||editingContact||editingOfficialSporting||selectedFile!==null'));
 assert.ok(profile.includes('saving||uploading||savingName||savingContact||savingOfficialSporting'));
 assert.ok(profile.includes('beforeNavigate(navigation=>'));
 assert.ok(profile.includes("navigation.to?.url.pathname==='/admin/login'"));
 assert.ok(profile.includes('onbeforeunload={handleUnload}'));
 assert.ok(roster.includes('if(tab===player360Tab||!mayCloseProfile())return;'));
 assert.ok(roster.includes("pendingProfileEdits='clean';player360Tab=tab"));
 assert.ok(roster.includes('page=null;loading=false;failed=false;editing=null;closePlayer360();'));
 assert.ok(roster.includes("if(selectedPlayer360===player.id)pendingProfileEdits=state;"));
});

test('late private responses cannot act on a different profile, actor, section or destroyed workspace',()=>{
 const scope={player:'p1',actor:'a1',section:'profile'};
 assert.equal(profileRequestCurrent(scope,{...scope},false),true);
 for(const changed of [{player:'p2'},{actor:'a2'},{section:'guardians'}])
   assert.equal(profileRequestCurrent(scope,{...scope,...changed},false),false);
 assert.equal(profileRequestCurrent(scope,scope,true),false);
 assert.equal(profileRequestCurrent(scope,scope,false,true),false);
 const panel=readFileSync(new URL('../src/lib/admin/AdminPlayerPrivateProfilePanel.svelte',import.meta.url),'utf8');
 assert.ok(panel.indexOf('if(!current(expected,options?.signal))')<panel.indexOf('if(response.status===401)'));
 assert.match(panel,/onDestroy\(\(\)=>\{disposed=true;/);
 assert.match(panel,/confirmedProfileWrite\(json,expectedScope.player,expectedRevision\)/);
});
test('private profile update must confirm exact owner, player, next revision and successful update',()=>{
 const saved={organization_id:'lefteria_fc_academy',player_id:'p1',revision:4,updated:true};
 assert.equal(confirmedProfileWrite(saved,'p1',3),true);
 for(const changed of [{organization_id:'lefteria_fc'},{player_id:'p2'},{revision:3},{revision:5},{updated:false}])
  assert.equal(confirmedProfileWrite({...saved,...changed},'p1',3),false);
});
