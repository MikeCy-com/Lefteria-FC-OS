import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {stripTypeScriptTypes} from 'node:module';
import {compile} from 'svelte/compiler';

const read=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');
const menu=read('MessageActionMenu'),guardian=read('ParentTeamMessage');

test('both message paths compile with accessible focus and no new private persistence',()=>{
  for(const [name,text] of [['MessageActionMenu',menu],['ParentTeamMessage',guardian]]){
    assert.deepEqual(compile(text,{filename:name+'.svelte',generate:'client'}).warnings.map(w=>w.code),[]);
    assert.doesNotMatch(text,/localStorage|sessionStorage|fetch\(|\{@html/);
    assert.match(text,/:focus-visible/);
  }
  assert.match(menu,/modal\?\.showModal\(\)/);
  assert.match(menu,/focusControl\('\.close'\)/);
  assert.match(menu,/if\(previous\?\.isConnected\)previous\.focus\(\)/);
  assert.match(menu,/row\.isConnected&&document\.activeElement===document\.body/);
  assert.match(menu,/validTextMessage\(editText\.trim\(\)\)/);
  assert.match(menu,/if\(!focusable\.length\)\{event\.preventDefault\(\);return;/);
});

function guardHarness(session,onNavigate=()=>{}){
  const handlers=stripTypeScriptTypes(guardian.slice(guardian.indexOf('async function cancel'),guardian.indexOf('</script>')));
  return new Function('session','onNavigate',`
    const teamId='sample',memberId='other',document={activeElement:null,body:{}},tick=async()=>{};
    let operation,step='closed',options=[],start,heading;
    ${handlers}
    return {choose,cancel,openConversation,state:()=>({step,options})};
  `)(session,onNavigate);
}

test('guardian cancellation aborts the pending lookup and late names cannot replace a new choice',async()=>{
  const delayed=Promise.withResolvers(),fresh=[{name:'Sample',key:'a'.repeat(64)}];
  let pending;
  const panel=guardHarness({isCurrent:()=>true,parents:(_,__,signal)=>{
    if(pending)return fresh;
    pending=signal;return delayed.promise;
  }});
  const first=panel.choose();
  await panel.cancel();
  assert.ok(pending.aborted);
  await panel.choose();
  delayed.resolve([{name:'Expired',key:'b'.repeat(64)}]);
  await first;
  assert.deepEqual(panel.state(),{step:'choose',options:fresh});
  await panel.cancel();
  assert.deepEqual(panel.state(),{step:'closed',options:[]});
});

test('one opaque guardian choice locks duplicate invitations and suppresses navigation after revocation',async()=>{
  const delayed=Promise.withResolvers(),key='a'.repeat(64),writes=[],visits=[];
  let current=true;
  const panel=guardHarness({
    isCurrent:()=>current,parents:async()=>[{key,name:'Sample'}],
    invite:(team,member,value)=>{writes.push([team,member,value]);return delayed.promise;}
  },url=>visits.push(url));
  await panel.choose();
  await panel.openConversation('b'.repeat(64));
  assert.deepEqual(writes,[]);
  const pending=panel.openConversation(key);
  await panel.cancel();await panel.openConversation(key);
  assert.equal(panel.state().step,'sending');
  current=false;delayed.resolve('expired');
  await pending;
  assert.deepEqual(writes,[['sample','other',key]]);
  assert.deepEqual(visits,[]);
});

test('dirty edit needs explicit discard, pending actions lock, failed edits remain and disposed receipts cannot close another dialog',async()=>{
  const handlers=stripTypeScriptTypes(menu.slice(menu.indexOf('function show('),menu.indexOf('async function loadReaders')));
  const start=new Function('onEdit',`
    let busy=false,mode='edit',editText='changed',content='initial',previousMode='edit',alive=true;
    let leaveDialog=false,readers=null,error=null,closed=0;
    const validEdit=true,available=['edit'],onClose=()=>closed++,focusControl=()=>{};
    ${handlers}
    return {leave,execute,dispose:()=>{alive=false;},state:()=>({mode,editText,closed})};
  `);
  for(const disposed of [true,false]){
    let writes=0;
    const delayed=Promise.withResolvers(),panel=start(text=>{writes++;assert.equal(text,'changed');return delayed.promise;});
    panel.leave();
    assert.equal(panel.state().mode,'discard');
    panel.leave();
    const sending=panel.execute('edit');
    await panel.execute('edit');panel.leave();
    assert.deepEqual(panel.state(),{mode:'edit',editText:'changed',closed:0});
    if(disposed)panel.dispose();
    delayed.resolve(disposed);await sending;
    assert.equal(writes,1);
    assert.deepEqual(panel.state(),{mode:'edit',editText:'changed',closed:0});
  }
});
