import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {createNotificationBadgeRefresher} from '../src/lib/mobile/notification-badge.ts';
import {stripTypeScriptTypes} from 'node:module';

const inbox=readFileSync(new URL('../src/lib/mobile/components/MobileAppNotificationInbox.svelte',import.meta.url),'utf8');

test('private inbox compiles and fetches fresh pages rather than retaining earlier private rows',()=>{
  compile(inbox,{filename:'MobileAppNotificationInbox.svelte',generate:'server'});
  compile(inbox,{filename:'MobileAppNotificationInbox.svelte',generate:'client'});
  assert.match(inbox,/busy=true;error=null;items=\[\];nextOffset=null;enabled=true;[\s\S]*?await controller\.getAppNotificationInbox\(offset\)/);
  assert.match(inbox,/return pageAvailable\(\)&&!suspended&&marker===request&&scope===scopeKey/);
  assert.match(inbox,/if\(!current\(marker,scope\)\)return/);
  assert.match(inbox,/finally\{if\(current\(marker,scope\)\)busy=false;\}/);
  assert.match(inbox,/flushSync\(clearPrivatePage\)/);
  assert.match(inbox,/items=page\.enabled\?page\.notifications:\[\]/);
  assert.match(inbox,/nextOffset=page\.enabled&&page\.next_offset!==null&&page\.next_offset<=100000/);
  assert.doesNotMatch(inbox,/items=\[\.\.\.items|localStorage|sessionStorage|@html/);
});

test('invalid cursor, disabled preferences and failed pages cannot retain old inbox history',()=>{
  assert.match(inbox,/page\.next_offset!==null&&page\.next_offset<=offset/);
  assert.match(inbox,/previousOffsets=page\.enabled\?history:\[\]/);
  assert.match(inbox,/currentOffset=page\.enabled\?offset:0/);
  assert.match(inbox,/catch\{[\s\S]*?items=\[\];nextOffset=null;previousOffsets=\[\];currentOffset=0;[\s\S]*?onUnreadChange\?\.\(scope,0\)/);
});

test('page controls fetch previous or next offset and retry starts a fresh inbox',()=>{
  assert.match(inbox,/function refresh\(\)\{return loadPage\(0,\[\]\);\}/);
  assert.match(inbox,/return loadPage\(nextOffset,\[\.\.\.previousOffsets,currentOffset\]\)/);
  assert.match(inbox,/return loadPage\(previousOffsets\[previousOffsets\.length-1\]!,previousOffsets\.slice\(0,-1\)\)/);
  assert.match(inbox,/aria-label="Σελίδες ειδοποιήσεων"/);
  assert.match(inbox,/disabled=\{!previousOffsets\.length\}/);
  assert.match(inbox,/disabled=\{nextOffset===null\}/);
  assert.match(inbox,/class="outline retry" onclick=\{\(\)=>void refresh\(\)\}/);
});

const feed=readFileSync(new URL('../src/lib/mobile/components/MobileAppAnnouncements.svelte',import.meta.url),'utf8');
const route=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');

test('notification shell and inbox have one count owner and scope-bound responses',()=>{
  compile(feed,{filename:'MobileAppAnnouncements.svelte',generate:'client'});
  compile(route,{filename:'+page.svelte',generate:'client'});
  assert.match(route,/if\(!browser\|\|!scope\)return/);
  assert.match(route,/notificationScope===scope&&document.visibilityState==='visible'/);
  assert.match(route,/if\(scope&&scope===notificationScope\)refreshNotificationBadge\(\)/);
  assert.match(route,/onReadConfirmed=\{\(\)=>refreshNotificationBadge\(\)\}/);
  assert.match(route,/window\.clearInterval\(timer\)/);
  assert.match(inbox,/const marker=\+\+request,scope=scopeKey/);
  assert.match(inbox,/onUnreadChange\?\.\(scope,page\.unread_count\)/);
});
function deferred(){
  let resolve,reject;
  const promise=new Promise((yes,no)=>{resolve=yes;reject=no;});
  return {promise,resolve,reject};
}
test('badge skips superseded responses and coalesces concurrent refreshes',async()=>{
  const first=deferred(),second=deferred(),counts=[];
  let calls=0;
  const badge=createNotificationBadgeRefresher(()=>++calls===1?first.promise:second.promise,n=>counts.push(n));
  const pending=badge.refresh();
  await badge.refresh();await badge.refresh();
  first.resolve(12);
  await Promise.resolve();
  assert.equal(calls,2);
  assert.deepEqual(counts,[]);
  second.resolve(9);
  await pending;
  assert.deepEqual(counts,[9]);
  assert.equal(calls,2);
});
test('disposed badge cannot publish a delayed private count or queued request',async()=>{
  const response=deferred(),counts=[];let calls=0;
  const badge=createNotificationBadgeRefresher(()=>{calls++;return response.promise;},n=>counts.push(n));
  const pending=badge.refresh();await badge.refresh();
  badge.dispose();response.resolve(12);await pending;await badge.refresh();
  assert.deepEqual(counts,[]);assert.equal(calls,1);
});
test('badge fails closed for rejected, malformed and opted-out counts',async()=>{
  const counts=[];
  const badge=createNotificationBadgeRefresher(async()=>{throw new Error('Denied');},n=>counts.push(n));
  await badge.refresh();
  for(const invalid of [-1,1000,2.2,NaN,undefined,0]){
    await createNotificationBadgeRefresher(async()=>invalid,n=>counts.push(n)).refresh();
  }
  assert.deepEqual(counts,[0,0,0,0,0,0,0]);
});
function readHarness(controller,confirmed){
  const start=feed.indexOf('  function readKey(');
  const end=feed.indexOf('  function seenOnScreen(',start);
  assert.ok(start>=0&&end>start);
  const handlers=stripTypeScriptTypes(feed.slice(start,end));
  return new Function('controller','onReadConfirmed',`
    const room={organization_id:'lefteria_fc_academy',group_id:'g1'};
    const id='ann_'+ 'a'.repeat(32);
    let selected=room,announcements=[{id}],alive=true,requestNumber=1,readError=null;
    const acknowledged=new Set(),acknowledgmentsInFlight=new Set();
    const document={visibilityState:'visible',hasFocus:()=>true};
    ${handlers}
    return {read:()=>acknowledgeRead(room,id,true),
      snapshot:()=>({readError,acknowledged:acknowledged.size,pending:acknowledgmentsInFlight.size}),
      dispose:()=>{alive=false;requestNumber++;},hide:()=>{document.visibilityState='hidden';},
      revoke:()=>{selected=null;announcements=[];}};
  `)(controller,confirmed);
}
test('explicit read is deduplicated and only confirmed server receipt refreshes badge',async()=>{
  const response=deferred();let reads=0,refreshes=0;
  const h=readHarness({acknowledgeAppAnnouncementRead:()=>{reads++;return response.promise;}},()=>refreshes++);
  const pending=h.read();await h.read();
  assert.equal(reads,1);assert.equal(refreshes,0);
  assert.equal(h.snapshot().pending,1);
  response.resolve(true);await pending;await h.read();
  assert.deepEqual(h.snapshot(),{readError:null,acknowledged:1,pending:0});
  assert.equal(refreshes,1);assert.equal(reads,1);
});
test('failed, hidden, revoked and disposed read actions never report a confirmed receipt',async()=>{
  let reads=0,refreshes=0;
  const failed=readHarness({acknowledgeAppAnnouncementRead:async()=>{reads++;return false;}},()=>refreshes++);
  await failed.read();
  assert.ok(failed.snapshot().readError);assert.equal(failed.snapshot().acknowledged,0);
  assert.equal(failed.snapshot().pending,0);
  failed.hide();await failed.read();
  const revoked=readHarness({acknowledgeAppAnnouncementRead:async()=>{reads++;return true;}},()=>refreshes++);
  revoked.revoke();await revoked.read();
  const response=deferred();
  const disposed=readHarness({acknowledgeAppAnnouncementRead:()=>response.promise},()=>refreshes++);
  const pending=disposed.read();disposed.dispose();response.resolve(true);await pending;
  assert.equal(disposed.snapshot().acknowledged,0);assert.equal(refreshes,0);assert.equal(reads,1);
});

function inboxHarness({visible=true,online=true,scope='synthetic-parent',previous}={}){
  const start=inbox.indexOf('  let request=0,alive=false;');
  const end=inbox.indexOf('</script>',start);
  assert.ok(start>=0&&end>start);
  const handlers=stripTypeScriptTypes(inbox.slice(start,end));
  const reads=[],counts=[],state={flushes:0},listeners=new Map();
  function add(target,name,fn){const key=target+':'+name;if(!listeners.has(key))listeners.set(key,new Set());listeners.get(key).add(fn);}
  function remove(target,name,fn){listeners.get(target+':'+name)?.delete(fn);}
  function emit(target,name){for(const fn of listeners.get(target+':'+name)??[])fn({persisted:true});}
  const document={visibilityState:visible?'visible':'hidden',addEventListener:(name,fn)=>add('document',name,fn),removeEventListener:(name,fn)=>remove('document',name,fn)};
  const window={addEventListener:(name,fn)=>add('window',name,fn),removeEventListener:(name,fn)=>remove('window',name,fn)};
  const navigator={onLine:online};
  let cleanup;
  const controller={getAppNotificationInbox(offset){const pending=deferred();reads.push({offset,...pending});return pending.promise;}};
  const api=new Function('document','window','navigator','controller','onMount','flushSync','onUnreadChange','initialScope','previous',
    'let unreadOnly=false,items=[],nextOffset=null,previousOffsets=[],currentOffset=0,enabled=true,busy=true,error=null,scopeKey=initialScope;\n'+handlers+
    '\nreturn {refresh,loadMore,loadPrevious,setScope:scope=>{scopeKey=scope;},snapshot:()=>({titles:items.map(x=>x.title),unreadOnly,nextOffset,previousOffsets:[...previousOffsets],currentOffset,enabled,busy,error})};')
    (document,window,navigator,controller,fn=>{cleanup=fn();},fn=>{state.flushes++;fn();},(scope,count)=>counts.push({scope,count}),scope,previous);
  const settle=async()=>{for(let i=0;i<5;i++)await Promise.resolve();};
  return {...api,reads,counts,state,listeners,settle,
    hide(){document.visibilityState='hidden';emit('document','visibilitychange');},
    show(){document.visibilityState='visible';emit('document','visibilitychange');},
    focus(){emit('window','focus');},
    pagehide(){emit('window','pagehide');},pageshow(){emit('window','pageshow');},
    offline(){navigator.onLine=false;emit('window','offline');},
    online(){navigator.onLine=true;emit('window','online');},
    dispose(){cleanup();},
    async reply(index,title,extra={}){assert.ok(reads[index],'Expected request '+index);
      reads[index].resolve({notifications:[{title}],enabled:true,unread_count:3,next_offset:null,...extra});await settle();},
    async deny(index){assert.ok(reads[index]);reads[index].reject(new Error('Synthetic denial'));await settle();}
  };
}

const inboxLifecycleCases=[
  ['return to a saved unread page rebuilds only the offset history after a fresh read',async h=>{
    assert.equal(h.reads[0].offset,60);
    assert.deepEqual(h.snapshot().titles,[]);
    await h.reply(0,'Current');
    assert.equal(h.snapshot().unreadOnly,true);
    assert.deepEqual(h.snapshot().previousOffsets,[0,30]);
    void h.loadPrevious();
    assert.equal(h.reads[1].offset,30);
    assert.deepEqual(h.snapshot().titles,[]);
  },{previous:()=>({unreadOnly:true,offset:60})}],
  ['empty saved page returns to page zero without publishing a stale unread count',async h=>{
    assert.equal(h.reads[0].offset,30);
    await h.reply(0,'Missing',{notifications:[]});
    assert.equal(h.reads[1].offset,0);
    assert.deepEqual(h.counts,[]);
    await h.reply(1,'Current');
    assert.deepEqual(h.snapshot().titles,['Current']);
    assert.deepEqual(h.snapshot().previousOffsets,[]);
    assert.equal(h.counts.length,1);
  },{previous:()=>({unreadOnly:false,offset:30})}],
  ['clears loaded private rows and pagination synchronously on hide',async h=>{
    await h.reply(0,'Initial',{next_offset:30});h.hide();
    assert.deepEqual(h.snapshot().titles,[]);assert.equal(h.snapshot().nextOffset,null);assert.deepEqual(h.snapshot().previousOffsets,[]);
    assert.equal(h.snapshot().busy,true);assert.ok(h.state.flushes>0);
  }],
  ['hidden pending response cannot publish rows or count',async h=>{
    h.hide();await h.reply(0,'Old');assert.deepEqual(h.snapshot().titles,[]);assert.deepEqual(h.counts,[]);
  }],
  ['show while old request is busy starts one fresh read',async h=>{
    h.hide();h.show();h.focus();assert.equal(h.reads.length,2);
    await h.reply(0,'Old');assert.deepEqual(h.snapshot().titles,[]);assert.equal(h.snapshot().busy,true);
    await h.reply(1,'Fresh');assert.deepEqual(h.snapshot().titles,['Fresh']);assert.equal(h.snapshot().busy,false);assert.equal(h.counts.length,1);
  }],
  ['late rejection cannot clear restored rows',async h=>{
    h.hide();h.show();await h.reply(1,'Fresh');await h.deny(0);
    assert.deepEqual(h.snapshot().titles,['Fresh']);assert.equal(h.snapshot().error,null);assert.equal(h.counts.length,1);
  }],
  ['pagehide clears even with visible document and blocks focus',async h=>{
    await h.reply(0,'Initial');h.pagehide();h.focus();assert.deepEqual(h.snapshot().titles,[]);assert.equal(h.reads.length,1);
  }],
  ['visibility before pageshow cannot start a premature read',async h=>{
    await h.reply(0,'Initial');h.hide();h.pagehide();h.show();h.focus();assert.equal(h.reads.length,1);
    h.pageshow();h.focus();assert.equal(h.reads.length,2);await h.reply(1,'Restored');assert.deepEqual(h.snapshot().titles,['Restored']);
  }],
  ['second page restoration invalidates first restoration',async h=>{
    h.pagehide();h.pageshow();h.pagehide();h.pageshow();assert.equal(h.reads.length,3);
    await h.reply(0,'Initial');await h.reply(1,'Old restore');assert.deepEqual(h.snapshot().titles,[]);
    await h.reply(2,'New restore');assert.deepEqual(h.snapshot().titles,['New restore']);assert.equal(h.counts.length,1);
  }],
  ['revoked access on return is an explicit empty error',async h=>{
    await h.reply(0,'Initial');h.hide();h.show();await h.deny(1);assert.deepEqual(h.snapshot().titles,[]);assert.ok(h.snapshot().error);assert.equal(h.snapshot().busy,false);assert.equal(h.counts.at(-1).count,0);
  }],
  ['explicit retry reauthorizes after failed return',async h=>{
    h.hide();h.show();await h.deny(1);void h.refresh();await h.reply(2,'Fresh');
    assert.deepEqual(h.snapshot().titles,['Fresh']);assert.equal(h.snapshot().error,null);
  }],
  ['pagination and previous page work but resume starts at zero',async h=>{
    await h.reply(0,'Page one',{next_offset:30});void h.loadMore();assert.equal(h.reads[1].offset,30);
    await h.reply(1,'Page two');void h.loadPrevious();assert.equal(h.reads[2].offset,0);
    await h.reply(2,'Page one',{next_offset:30});void h.loadMore();await h.reply(3,'Page two');
    h.hide();h.show();assert.equal(h.reads[4].offset,0);await h.reply(4,'Fresh');assert.deepEqual(h.snapshot().previousOffsets,[]);assert.equal(h.snapshot().currentOffset,0);
  }],
  ['foreground focus refreshes the current offset',async h=>{
    await h.reply(0,'Page one',{next_offset:30});void h.loadMore();await h.reply(1,'Page two');h.focus();
    assert.equal(h.reads[2].offset,30);await h.reply(2,'Page two updated');assert.deepEqual(h.snapshot().previousOffsets,[0]);assert.deepEqual(h.snapshot().titles,['Page two updated']);
  }],
  ['different scope rejects a late response',async h=>{
    h.setScope('different-parent');await h.reply(0,'Old');assert.deepEqual(h.snapshot().titles,[]);assert.deepEqual(h.counts,[]);
  }],
  ['unmount removes all lifecycle listeners',async h=>{
    h.dispose();h.hide();h.show();h.pagehide();h.pageshow();h.focus();h.offline();h.online();
    await h.reply(0,'Disposed');assert.equal(h.reads.length,1);assert.deepEqual(h.counts,[]);assert.ok([...h.listeners.values()].every(s=>s.size===0));
  }],
  ['invalid cursor fails closed',async h=>{
    await h.reply(0,'Invalid',{next_offset:0});assert.deepEqual(h.snapshot().titles,[]);assert.ok(h.snapshot().error);assert.equal(h.snapshot().busy,false);
  }],
  ['disabled preference clears rows and history',async h=>{
    await h.reply(0,'Disabled',{enabled:false,unread_count:0});assert.deepEqual(h.snapshot().titles,[]);assert.equal(h.snapshot().enabled,false);assert.equal(h.snapshot().busy,false);
  }],
  ['initially hidden mount waits for visibility',async h=>{
    assert.equal(h.reads.length,0);h.show();assert.equal(h.reads.length,1);await h.reply(0,'Fresh');assert.deepEqual(h.snapshot().titles,['Fresh']);
  },{visible:false}],
  ['null scope performs no private read',async h=>{
    await h.settle();assert.equal(h.reads.length,0);assert.deepEqual(h.snapshot().titles,[]);assert.ok(h.snapshot().error);assert.equal(h.snapshot().busy,false);
  },{scope:null}],
  ['offline clears loaded rows and explicit reconnect reauthorizes',async h=>{
    await h.reply(0,'Initial');h.offline();assert.deepEqual(h.snapshot().titles,[]);assert.match(h.snapshot().error,/εκτός σύνδεσης/);
    assert.equal(h.snapshot().busy,false);void h.refresh();assert.equal(h.reads.length,1);h.online();h.focus();assert.equal(h.reads.length,2);
    await h.reply(1,'Online');assert.deepEqual(h.snapshot().titles,['Online']);assert.equal(h.snapshot().error,null);
  }],
  ['offline pending response and hidden reconnect cannot publish or read early',async h=>{
    h.offline();await h.reply(0,'Old');assert.deepEqual(h.snapshot().titles,[]);assert.deepEqual(h.counts,[]);
    h.hide();h.online();assert.equal(h.reads.length,1);h.show();assert.equal(h.reads.length,2);
    await h.reply(1,'Fresh');assert.deepEqual(h.snapshot().titles,['Fresh']);
  }],
  ['initially offline mount does not read until reconnection',async h=>{
    assert.equal(h.reads.length,0);assert.match(h.snapshot().error,/εκτός σύνδεσης/);h.online();assert.equal(h.reads.length,1);
    await h.reply(0,'Fresh');assert.deepEqual(h.snapshot().titles,['Fresh']);
  },{online:false}]
];
for(const [name,verify,options] of inboxLifecycleCases)test('inbox lifecycle: '+name,async()=>{
  const h=inboxHarness(options);await verify(h);
});
