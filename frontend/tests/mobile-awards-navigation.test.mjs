import test from 'node:test';
import assert from 'node:assert/strict';
import {stripTypeScriptTypes} from 'node:module';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');
const sport=read('AchievementCelebration'),education=read('TrainingAchievements');

test('sporting and educational awards keep separate controls and ephemeral role gates',()=>{
  for(const [name,text] of [['AchievementCelebration',sport],['TrainingAchievements',education]]){
    assert.deepEqual(compile(text,{filename:name+'.svelte',generate:'client'}).warnings.map(w=>w.code),[]);
    assert.match(text,/:focus-visible/);
    assert.doesNotMatch(text,/localStorage|sessionStorage|fetch\(|\{@html/);
  }
  assert.doesNotMatch(sport,/educationalShareSession/);
  assert.match(sport,/state\.user\?\.role==='player'/);
  assert.match(sport,/item\.player_id===current\?\.player_id/);
  assert.match(sport,/disabled=\{busy\} aria-label=\{achievementDefinitions\[event.code\]/);
  assert.match(education,/selectedBadge\.earned&&controller\.educationalShareSession\(\)/);
  assert.match(education,/nextEducationalGoal\(collection\)/);
  assert.match(education,/\{#key shareCode\}/);
});

function awardsHarness(ack){
  const functions=stripTypeScriptTypes(sport.slice(sport.indexOf('  function active'),sport.indexOf('  onMount(')));
  return new Function('ack',`
    let busy=false,alive=true,loading=false,generation=0,index=0,error='',scope=true;
    const keys=['a'.repeat(64),'b'.repeat(64)],opened=[],document={visibilityState:'visible'};
    let events=keys.map(key=>({key})),collection=[],next={code:'training_week'};
    const statistics=[],onStatistics=value=>statistics.push(value);
    const tick=async()=>{},samePlayer=()=>scope,onOpen=code=>opened.push(code);
    const dialog={close(){},querySelector(){return null;}};
    const controller={getState:()=>({busy:false}),acknowledgeAchievementCelebrations:ack};
    ${functions}
    return {select,finish,closeForNow,
      revoke:()=>{scope=false;},hide:()=>{document.visibilityState='hidden';resume();},
      state:()=>({busy,index,count:events.length,error,opened,statistics})};
  `)(ack);
}

test('hiding clears home statistics immediately while an ordinary dismissal leaves the projection intact',()=>{
  const modal=awardsHarness(async()=>{});
  modal.closeForNow();
  assert.deepEqual(modal.state().statistics,[]);
  modal.hide();
  assert.deepEqual(modal.state().statistics,[null]);
});

test('carousel selection never acknowledges and cannot change while the one confirmed batch is pending',async()=>{
  const pending=Promise.withResolvers(),calls=[];
  const dialog=awardsHarness(async keys=>{calls.push(keys);return pending.promise;});
  await dialog.select(1);await dialog.select(2);
  assert.equal(dialog.state().index,1);
  assert.deepEqual(calls,[]);
  const request=dialog.finish('next');
  await dialog.select(0);dialog.closeForNow();await dialog.finish('close');
  assert.equal(dialog.state().index,1);
  assert.equal(dialog.state().count,2);
  assert.deepEqual(calls,[['a'.repeat(64),'b'.repeat(64)]]);
  pending.resolve();await request;
  assert.deepEqual(dialog.state().opened,['training_week']);
  assert.equal(dialog.state().count,0);
});

test('failed receipts preserve the available awards and stale receipts cannot navigate',async()=>{
  const failed=awardsHarness(async()=>{throw new Error('Rejected');});
  await failed.finish('collection');
  assert.ok(failed.state().error);
  assert.equal(failed.state().count,2);
  failed.closeForNow();
  assert.equal(failed.state().count,0);
  for(const transition of ['hide','revoke']){
    const late=Promise.withResolvers();
    const modal=awardsHarness(()=>late.promise);
    const pending=modal.finish('next');
    modal[transition]();late.resolve();await pending;
    assert.deepEqual(modal.state().opened,[]);
  }
});

test('detail return only targets the selected connected badge while its original session is active',async()=>{
  const functions=stripTypeScriptTypes(education.slice(education.indexOf('  async function returnToCollection'),education.indexOf('  function hidden')));
  const start=new Function('tick',`
    let epoch=2,alive=true,selected='first_lesson',focused=0,current=true;
    const grid={querySelector:s=>({isConnected:true,focus(){focused++;}})};
    const session={isCurrent:()=>current},hidden=()=>false,closeShare=()=>{};
    ${functions}
    return {returnToCollection,getCount:()=>focused,revoke:()=>{current=false;},refresh:()=>epoch++};
  `);
  for(const step of ['revoke','refresh','current']){
    const gate=Promise.withResolvers(),badges=start(()=>gate.promise);
    const returned=badges.returnToCollection();
    if(step!=='current')badges[step]();
    gate.resolve();await returned;
    assert.equal(badges.getCount(),step==='current'?1:0);
  }
});
