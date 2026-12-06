import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createContext,Script} from 'node:vm';

const staticRoot=new URL('../static/',import.meta.url);
const fixtureOrigin='https://worker-fixture.invalid';
const genericAssets={icon:'/mobile/club-logo.png',badge:'/mobile/club-logo.png',renotify:false};

function fixture(scriptPath){
  const events=new Map(),observed=[],sensitive=[];
  let expectedWork;
  const blocked=(target,key,label)=>Object.defineProperty(target,key,{get(){
    sensitive.push(label);
    throw new Error('Forbidden worker API: '+label);
  }});
  function notification(title,options){
    observed.push(['notification',title,Object.getOwnPropertyNames(options).sort(),structuredClone(options)]);
    return expectedWork;
  }
  function window(url){
    observed.push(['open',url]);
    return expectedWork;
  }
  const self={
    addEventListener(type,handler){
      assert.ok(!events.has(type),'Duplicate worker event: '+type);
      events.set(type,handler);
    },
    registration:{showNotification:notification},
    clients:{openWindow:window}
  };
  const globals={self};
  for(const name of ['fetch','XMLHttpRequest','WebSocket','caches','indexedDB','localStorage','sessionStorage','importScripts']){
    blocked(globals,name,name);
    blocked(self,name,'self.'+name);
  }
  blocked(self.clients,'matchAll','clients.matchAll');
  blocked(self.registration,'pushManager','registration.pushManager');
  const source=readFileSync(new URL(scriptPath,staticRoot),'utf8');
  new Script(source,{filename:scriptPath}).runInContext(createContext(globals),{timeout:1000});
  assert.deepEqual([...events.keys()].sort(),['notificationclick','push']);
  async function dispatch(type,withPoison=false){
    observed.length=0;
    let settle;
    expectedWork=new Promise(resolve=>{settle=resolve;});
    const waits=[];
    const event={waitUntil(promise){observed.push(['wait']);waits.push(promise);}};
    if(type==='push'&&withPoison)blocked(event,'data','PushEvent.data');
    if(type==='notificationclick'){
      event.notification={close(){observed.push(['close']);}};
      blocked(event.notification,'data','Notification.data');
    }
    events.get(type)(event);
    assert.deepEqual(waits,[expectedWork],type+' must extend its lifetime through the native operation');
    settle();
    await Promise.all(waits);
    // Recording before throwing ensures a swallowed forbidden-use error
    // cannot make the observed behavior appear safe.
    assert.deepEqual(sensitive,[],type+' accessed payload or a private browser API');
    return observed.slice();
  }
  return dispatch;
}

function expectedNotification(options){
  return [['notification','Λευτεριά FC',Object.keys(options).sort(),options],['wait']];
}

test('dedicated Fan worker ignores empty and poisoned push payloads and opens only Training Hub',async()=>{
  const dispatch=fixture('mobile/education-push/push-service-worker.js');
  const options={...genericAssets,
    body:'Άνοιξε την εφαρμογή για την εκπαιδευτική σου ενημέρωση.',
    tag:'lefteria-education-wake'};
  for(const asset of [options.icon,options.badge]){
    const url=new URL(asset,fixtureOrigin);
    assert.equal(url.origin,fixtureOrigin);
    assert.deepEqual([...readFileSync(new URL(url.pathname.slice(1),staticRoot)).subarray(0,8)],
      [137,80,78,71,13,10,26,10]);
  }
  assert.deepEqual(await dispatch('push'),expectedNotification(options));
  assert.deepEqual(await dispatch('push',true),expectedNotification(options));
  const click=await dispatch('notificationclick');
  assert.deepEqual(click,[['close'],['open','/app?tab=traininghub'],['wait']]);
  assert.equal(new URL(click[1][1],fixtureOrigin).href,fixtureOrigin+'/app?tab=traininghub');
});

test('generic announcement worker retains separate notification and destination',async()=>{
  const dispatch=fixture('mobile/push-service-worker.js');
  const options={...genericAssets,
    body:'Υπάρχει νέα ενημέρωση για την ομάδα σου.',
    tag:'lefteria-official-announcement',data:{url:'/app?tab=notifications'}};
  assert.deepEqual(await dispatch('push'),expectedNotification(options));
  assert.deepEqual(await dispatch('push',true),expectedNotification(options));
  const click=await dispatch('notificationclick');
  assert.deepEqual(click,[['close'],['open','/app?tab=notifications'],['wait']]);
  assert.equal(new URL(click[1][1],fixtureOrigin).href,fixtureOrigin+'/app?tab=notifications');
});
