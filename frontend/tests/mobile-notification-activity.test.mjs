import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {stripTypeScriptTypes} from 'node:module';
import {validActivityPage,activityDestination} from '../src/lib/mobile/notification-activity.ts';
const root=new URL('../../',import.meta.url);
const read=path=>readFileSync(new URL(path,root),'utf8');
const sql=read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261125073000_MobileNotificationActivityFeed.cs');
const route=read('frontend/src/routes/app/[...path]/+page.svelte');
const panel=read('frontend/src/lib/mobile/components/MobileNotificationActivity.svelte');
const group=read('frontend/src/lib/mobile/components/MobileGroupChat.svelte');
const privateChat=read('frontend/src/lib/mobile/components/MobilePrivateChat.svelte');
const contract=JSON.parse(read('contracts/openapi.json'));
const notice={kind:'announcement',entity_id:'ann_'+'a'.repeat(32),organization_id:'lefteria_fc_academy',
  group_id:'academy-15',conversation_id:null,occurred_at:'2026-11-25T08:00:00Z',title:'Training',group_name:'U15',channel:null};
const message={...notice,kind:'group_message',entity_id:'b8e46f68-5b63-4b93-99d1-926c216c33fe',title:null,
  occurred_at:'2026-11-25T07:00:00Z',channel:'shared'};
const peer={...message,kind:'private_message',conversation_id:'4cb93bfb-4108-4ac9-a67b-c35346f7bc1d',
  group_name:null,occurred_at:'2026-11-25T06:00:00Z',channel:null};
const page=(items,next_offset=null)=>({items,next_offset});

test('chronological feed accepts scoped distinct rows and rejects leaked data or malformed pages',()=>{
  assert.equal(validActivityPage(page([notice,message,peer]),'all',0,true),true);
  assert.equal(validActivityPage(page([notice,message]),'all',0,false),true);
  for(const value of [page([peer,message]),page([notice,notice]),page([{...peer,content:'secret'}]),
    page([{...peer,title:'secret'}]),page([{...peer,conversation_id:null}]),
    page([{...message,group_id:'../admin'}]),page([notice],30)])
    assert.equal(validActivityPage(value,'all',0,true),false);
  assert.equal(validActivityPage(page([peer]),'all',0,false),false);
  assert.equal(validActivityPage(page([notice]),'group_message',0,true),false);
  assert.equal(validActivityPage(page([notice]),'all',0,true,'lefteria_fc'),false);
});
test('destinations use exact room or conversation IDs without sending message content',()=>{
  const a=new URL(activityDestination(notice),'https://example.test');
  const g=new URL(activityDestination(message),'https://example.test');
  const p=new URL(activityDestination(peer),'https://example.test');
  assert.equal(a.searchParams.get('notice'),notice.entity_id);
  assert.equal(g.searchParams.get('group'),message.group_id);
  assert.equal(g.searchParams.get('organization_id'),message.organization_id);
  assert.equal(g.searchParams.get('channel'),'shared');
  const players=new URL(activityDestination({...message,channel:'players'}),'https://example.test');
  assert.equal(players.searchParams.get('channel'),'players');
  assert.equal(p.searchParams.get('conversation'),peer.conversation_id);
  assert.equal(p.searchParams.get('chat_mode'),'private');
  assert.equal(p.searchParams.has('title'),false);
});
test('activity requires explicit channel identity and rejects channels on other notification types',()=>{
  assert.equal(validActivityPage(page([{...message,channel:'players'}]),'all',0,true),true);
  for(const row of [{...message,channel:null},{...message,channel:undefined},{...message,channel:'parents'},
    {...notice,channel:'players'},{...peer,channel:'shared'}])assert.equal(validActivityPage(page([row]),'all',0,true),false);
});
test('activity projection is read-only, preference scoped and excludes read or hidden versions',()=>{
  assert.match(sql,/club\.read_mobile_chat_groups\(_actor,_phone,_role,_expires\)/);
  assert.match(sql,/club\.mobile_private_pair_allowed\(_actor,_phone,_role,_expires/);
  assert.match(sql,/c\.status='accepted'/);
  assert.match(sql,/m\.created_at>c\.hidden_before/);
  assert.match(sql,/receipt\.message_version=m\.version/);
  assert.match(sql,/v_admin_enabled AND _kind IN/);
  assert.match(sql,/v_messages_enabled AND _kind IN/);
  assert.match(sql,/LIMIT 31 OFFSET _offset/);
  assert.doesNotMatch(sql,/INSERT INTO|UPDATE club|DELETE FROM|m\.content/);
  assert.deepEqual(contract.paths['/api/mobile/app/notifications/activity'].get.security,[{Mobile:[]}]);
});
test('UI navigation checks current directory and does not acknowledge merely opening feed',()=>{
  compile(panel,{filename:'MobileNotificationActivity.svelte',generate:'client'});
  compile(route,{filename:'+page.svelte',generate:'client'});
  assert.match(route,/await navigateFromApp\(activityDestination\(item\)\)/);
  assert.match(route,/await goto\(href,\s*\{\s*reset:\s*true,\s*state,\s*persistState:\s*!!backScope\s*\}\)/);
  assert.match(group,/result\.find\(room=>room\.organization_id===initialOrganization&&room\.group_id===initialGroup\)/);
  assert.match(privateChat,/inbox\.find\(item=>item\.id===initialConversation&&item\.status==='accepted'\)/);
  assert.ok(panel.includes("if(!current(marker,scope,allowed))return"));
  assert.ok(panel.includes("flushSync(clearPrivatePage)"));
  assert.ok(route.includes("scopeKey={notificationScope} onOpen={openActivity}"));
  assert.doesNotMatch(panel,/acknowledge|localStorage|sessionStorage/);
});

function activityHarness(source,strip,options={}){
  const start=source.indexOf('  let alive=false,request=0;'),end=source.indexOf('  function label(',start);
  if(start<0||end<0)throw Error('Missing activity handlers');
  const handlers=strip(source.slice(start,end));
  const reads=[],refreshes=[],opened=[],listeners=new Map();let flushes=0,cleanup;
  const add=(target,name,fn)=>{const key=target+':'+name;if(!listeners.has(key))listeners.set(key,new Set());listeners.get(key).add(fn)};
  const remove=(target,name,fn)=>listeners.get(target+':'+name)?.delete(fn);
  const emit=(target,name)=>{for(const fn of listeners.get(target+':'+name)??[])fn({persisted:true})};
  const document={visibilityState:'visible',addEventListener:(n,f)=>add('document',n,f),removeEventListener:(n,f)=>remove('document',n,f)};
  const window={addEventListener:(n,f)=>add('window',n,f),removeEventListener:(n,f)=>remove('window',n,f)};
  const navigator={onLine:options.online??true};
  const controller={getNotificationActivity(kind,offset){let resolve,reject;const promise=new Promise((yes,no)=>{resolve=yes;reject=no});reads.push({kind,offset,resolve,reject});return promise}};
  const api=new Function('document','window','navigator','controller','onMount','flushSync','onRefresh','onOpen','initialScope','initialAllowed','previous',`
    let returnedToFirst=false,filter='all',items=[],offset=0,next=null,busy=true,available=false,error=null,scopeKey=initialScope,privateAllowed=initialAllowed;
    ${handlers}
    return {load,openItem:()=>{if(items.length)open(items[0]);},
      setScope:value=>{scopeKey=value;},setAllowed:value=>{privateAllowed=value;},
      snapshot:()=>({titles:items.map(x=>x.title),next,offset,busy,error,filter,available,returnedToFirst})};
  `)(document,window,navigator,controller,fn=>{cleanup=fn()},fn=>{flushes++;fn()},()=>refreshes.push(1),item=>opened.push(item),options.scope===undefined?'coach-scope':options.scope,options.allowed??true,options.previous);
  const settle=async()=>{for(let i=0;i<8;i++)await Promise.resolve()};
  return {...api,reads,refreshes,opened,listeners,flushes:()=>flushes,
    hide(){document.visibilityState='hidden';emit('document','visibilitychange')},show(){document.visibilityState='visible';emit('document','visibilitychange')},
    focus(){emit('window','focus')},pagehide(){emit('window','pagehide')},pageshow(){emit('window','pageshow')},
    offline(){navigator.onLine=false;emit('window','offline')},online(){navigator.onLine=true;emit('window','online')},
    dispose(){cleanup()},async reply(i,title,next_offset=null){if(!reads[i])throw Error('Missing read '+i);reads[i].resolve({items:[{kind:'announcement',entity_id:'id-'+i,title}],next_offset});await settle()},
    async deny(i){if(!reads[i])throw Error('Missing read '+i);reads[i].reject(Error('Synthetic denial'));await settle()}};
}
test('activity return restores the authorized filter and offset, then falls back once if that page emptied',async()=>{
  const h=activityHarness(panel,stripTypeScriptTypes,{previous:()=>({filter:'announcement',offset:30})});
  assert.equal(h.reads[0].kind,'announcement');
  assert.equal(h.reads[0].offset,30);
  h.reads[0].resolve({items:[],next_offset:null});
  await Promise.resolve();
  assert.equal(h.reads[1].offset,0);
  assert.equal(h.reads[1].kind,'announcement');
  await h.reply(1,'Current');
  assert.deepEqual(h.snapshot().titles,['Current']);
  assert.equal(h.snapshot().returnedToFirst,true);
  assert.equal(h.refreshes.length,1);
  h.dispose();
});
test('activity return rechecks private access before restoring a saved filter',()=>{
  const h=activityHarness(panel,stripTypeScriptTypes,{allowed:false,previous:()=>({filter:'private_message',offset:30})});
  assert.equal(h.reads[0].kind,'all');
  assert.equal(h.reads[0].offset,0);
  h.dispose();
});
const lifecycleCases=[
  ["loaded activity is synchronously cleared at pagehide",async(h,check)=>{await h.reply(0,'Loaded',30);h.pagehide();check(h.snapshot().titles.length===0&&h.snapshot().next===null&&h.flushes()>0)}],
  ["late success after pagehide cannot publish or refresh the badge",async(h,check)=>{h.pagehide();await h.reply(0,'Old');check(!h.snapshot().titles.length&&!h.refreshes.length)}],
  ["offline clears loaded activity",async(h,check)=>{await h.reply(0,'Loaded',30);h.offline();check(!h.snapshot().titles.length&&h.snapshot().next===null&&typeof h.snapshot().error==='string')}],
  ["offline discards pending response",async(h,check)=>{h.offline();await h.reply(0,'Old');check(!h.snapshot().titles.length&&!h.refreshes.length)}],
  ["online restores page zero and coalesces focus",async(h,check)=>{h.offline();h.online();h.focus();check(h.reads.length===2&&h.reads[1].offset===0);await h.reply(0,'Old');await h.reply(1,'Fresh');check(h.snapshot().titles.join()==='Fresh'&&h.refreshes.length===1)}],
  ["pageshow restores even without visibility change",async(h,check)=>{h.pagehide();h.pageshow();h.focus();check(h.reads.length===2);await h.reply(1,'Restored');check(h.snapshot().titles.join()==='Restored')}],
  ["hidden response is ignored",async(h,check)=>{h.hide();await h.reply(0,'Hidden');check(!h.snapshot().titles.length&&!h.refreshes.length)}],
  ["disposed response is ignored",async(h,check)=>{h.dispose();await h.reply(0,'Disposed');check(!h.snapshot().titles.length&&!h.refreshes.length)}],
  ["focus before pageshow cannot start private read",async(h,check)=>{h.hide();h.pagehide();h.show();h.focus();check(h.reads.length===1);h.pageshow();check(h.reads.length===2)}],
  ["current denial is explicit and retry succeeds",async(h,check)=>{h.pagehide();h.pageshow();await h.deny(1);check(!h.snapshot().busy&&typeof h.snapshot().error==='string'&&!h.snapshot().titles.length);void h.load('all',0);await h.reply(2,'Retry');check(h.snapshot().titles.join()==='Retry'&&!h.snapshot().error)}],
  ["old rejection cannot erase new response",async(h,check)=>{h.offline();h.online();await h.reply(1,'New');await h.deny(0);check(h.snapshot().titles.join()==='New'&&!h.snapshot().error&&h.refreshes.length===1)}],
  ["scope changed during read rejects response",async(h,check)=>{h.setScope('other');await h.reply(0,'Old');check(!h.snapshot().titles.length&&!h.refreshes.length)}],
  ["private permission change invalidates pending response",async(h,check)=>{h.setAllowed(false);await h.reply(0,'Old');check(!h.snapshot().titles.length&&!h.refreshes.length)}],
  ["normal filter and page load replace data, not append",async(h,check)=>{await h.reply(0,'First',30);void h.load('announcement',0);await h.reply(1,'Filtered',30);void h.load('announcement',30);await h.reply(2,'Next');check(h.snapshot().titles.join()==='Next'&&h.snapshot().offset===30&&h.reads[2].kind==='announcement');h.openItem();check(h.opened.length===1)}],
  ["offline prevents opening previous activity",async(h,check)=>{await h.reply(0,'First');h.offline();h.openItem();check(h.opened.length===0)}]
];
for(const [name,run] of lifecycleCases)test('activity: '+name,async()=>run(activityHarness(panel,stripTypeScriptTypes),value=>assert.ok(value)));
test('activity: unavailable scope or initial offline cannot read',()=>{
  for(const options of [{scope:null},{online:false}]){
    const h=activityHarness(panel,stripTypeScriptTypes,options);assert.equal(h.reads.length,0);assert.equal(h.snapshot().busy,false);assert.ok(h.snapshot().error);h.dispose();
  }
});
