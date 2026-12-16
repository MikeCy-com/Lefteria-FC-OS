import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {
  readPlayerTeams,readPlayerTeamDetail,playerTeamHref,playerTeamCommunicationHref,
  playerTeamActivityHref,playerActivityReturnHref
} from '../src/lib/mobile/player-team.ts';

const actor='11111111-1111-4111-8111-111111111111';
const owner='lefteria_fc_academy',player='player-a',today='2026-12-16';
const team={id:'group-a',kind:'academy_group',name:'Ακαδημία Κ16',banner_url:null};
const directory={identity_id:actor,player_id:player,organization_id:owner,teams:[team]};
const training={id:'training-a',kind:'training',title:'Προπόνηση ομάδας',date:today,
  end_date:today,start_time:'17:00:00',location:'Γήπεδο Λευτερίας',is_cancelled:false};
const detail={identity_id:actor,player_id:player,organization_id:owner,team,today,
  training_schedule:'Δευτέρα · Τετάρτη · Παρασκευή, 17:00',roster:[
    {id:player,name:'Alex',number:8,position:'Midfielder'},
    {id:'player-b',name:'Nikos',number:11,position:'Forward'}
  ],staff:[{name:'Coach Andreas',role:'Head Coach'}],activities:[training]};
const parse=(patch={})=>readPlayerTeamDetail({...detail,...patch},directory,team.kind,team.id,today);

test('player team directory binds the current identity and only its canonical owner and memberships',()=>{
  assert.deepEqual(readPlayerTeams(directory,actor),directory);
  assert.deepEqual(readPlayerTeams({...directory,teams:[]},actor),{...directory,teams:[]});
  for (const patch of [
    {identity_id:'another-identity'},{player_id:''},{organization_id:'another-club'},
    {teams:[team,team]},{teams:[{...team,kind:'team'}]},
    {teams:[{...team,parents:[]}]},{phone:'+35799000000'},{today_rsvps:[]}
  ]) assert.equal(readPlayerTeams({...directory,...patch},actor),null,JSON.stringify(patch));
  const firstTeam={...team,id:'first-team',kind:'team'};
  assert.deepEqual(readPlayerTeams({...directory,organization_id:'lefteria_fc',teams:[firstTeam]},actor)?.teams,[firstTeam]);
  assert.equal(readPlayerTeams(directory,'other'),null);
  assert.equal(readPlayerTeams({...directory,teams:[{...team,banner_url:'javascript:alert(1)'}]},actor)?.teams[0].banner_url,null);
});

test('player team detail rejects another identity, team, club, date and all extra private fields',()=>{
  assert.deepEqual(parse(),detail);
  for (const patch of [
    {identity_id:'another-identity'},{player_id:'another-player'},{organization_id:'lefteria_fc'},
    {team:{...team,id:'group-b'}},{team:{...team,kind:'team'}},{today:'2026-12-15'},
    {roster:[detail.roster[1]]},{roster:[...detail.roster,detail.roster[0]]},
    {roster:[{...detail.roster[0],phone:'+35799000000'}]},
    {roster:[{...detail.roster[0],birth_date:'2010-01-01'}]},
    {staff:[{...detail.staff[0],email:'private@example.invalid'}]},
    {activities:[training,training]},{activities:[{...training,end_date:'2026-12-01'}]},
    {activities:[{...training,kind:'private'}]},{activities:[{...training,attendance:[]}]},
    {today_rsvps:[]},{parents:[]},{guardian_contacts:[]}
  ]) assert.equal(parse(patch),null,JSON.stringify(patch));
  assert.equal(readPlayerTeamDetail(detail,{...directory,teams:[]},team.kind,team.id,today),null);
  assert.equal(readPlayerTeamDetail(detail,directory,team.kind,team.id,'2026-02-31'),null);
  assert.equal(parse({team:{...team,banner_url:'//untrusted.example.invalid/banner'}})?.team.banner_url,null);
});

test('Team communication actions carry exact current group and players channel, without exposing a recipient picker',()=>{
  const group=new URL(playerTeamCommunicationHref('group',directory,team),'https://club.example');
  assert.deepEqual(Object.fromEntries(group.searchParams),{
    tab:'chat',organization_id:owner,group:team.id,chat_mode:'groups',channel:'players'
  });
  const announcements=new URL(playerTeamCommunicationHref('announcements',directory,team),'https://club.example');
  assert.deepEqual(Object.fromEntries(announcements.searchParams),{
    tab:'announcements',organization_id:owner,group:team.id
  });
  assert.equal(playerTeamCommunicationHref('private',directory,team),'/app?tab=chat&chat_mode=private');
  for (const destination of ['group','announcements','private'])
    assert.equal(playerTeamCommunicationHref(destination,directory,{...team,id:'unlisted'}),null);
  const encoded={...team,id:'a&tab=shop'};
  const url=new URL(playerTeamCommunicationHref('group',{...directory,teams:[encoded]},encoded),'https://club.example');
  assert.equal(url.searchParams.get('tab'),'chat');
  assert.equal(url.searchParams.get('group'),encoded.id);
  assert.equal(url.searchParams.get('channel'),'players');
});

test('player activity links preserve the exact event and private Team return without a guardian child selector',()=>{
  for (const kind of ['training','match']) {
    const url=new URL(playerTeamActivityHref(team,{...training,kind}),'https://club.example');
    assert.equal(url.pathname,'/app/'+kind+'/'+training.id);
    assert.equal(url.searchParams.get('date'),today);
    assert.equal(url.searchParams.has('player_id'),false);
    assert.equal(playerActivityReturnHref(url.searchParams),playerTeamHref(team.kind,team.id));
  }
  const query=new URLSearchParams({team_kind:team.kind,team_id:team.id});
  for (const key of ['team_kind','team_id']) {
    const repeated=new URLSearchParams(query);repeated.append(key,'other');
    assert.equal(playerActivityReturnHref(repeated),null);
  }
  const parent=new URLSearchParams(query);parent.set('player_id',player);
  assert.equal(playerActivityReturnHref(parent),null);
  assert.equal(playerActivityReturnHref(new URLSearchParams({return_to:'https://elsewhere.invalid'})),null);
  assert.equal(playerTeamActivityHref(team,{...training,id:'../other'}),null);
  assert.equal(playerTeamActivityHref(team,{...training,date:'2026-02-31'}),null);
});

test('private Team component compiles and exposes explicit states without public roster or parent-contact components',()=>{
  const filename=new URL('../src/lib/mobile/components/MobilePlayerTeam.svelte',import.meta.url);
  const source=readFileSync(filename,'utf8');
  const result=compile(source,{filename:filename.pathname,generate:'client'});
  assert.deepEqual(result.warnings,[]);
  for (const state of ['loading','empty','denied','error']) assert.ok(source.includes('player-team-'+state));
  assert.ok(source.includes('directory.teams.length>1'));
  assert.doesNotMatch(source,/MobileParentTeam|readGuardianOptions|today_rsvps|member_id|PublicTeam/);
});
