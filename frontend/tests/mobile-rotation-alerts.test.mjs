import {subscribeRotation} from '../src/lib/mobile/rotation-alerts.ts';
import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {runInNewContext} from 'node:vm';

const source=readFileSync(new URL('../static/mobile/rotation-alerts/worker.js',import.meta.url),'utf8');
test('a background wake exposes only a generic reminder and opens the signed-in match',async()=>{
  const handlers={},notifications=[],urls=[];
  const self={registration:{scope:'https://example.invalid/mobile/rotation-alerts/synthetic-game-1/',
    showNotification:async(title,options)=>notifications.push({title,options})},
    clients:{openWindow:async url=>urls.push(url)},addEventListener:(type,callback)=>{handlers[type]=callback;}};
  runInNewContext(source,{self,URL});
  let completion;
  handlers.push({get data(){throw new Error('Notification payload must not be read');},waitUntil:p=>{completion=p;}});
  await completion;
  assert.equal(notifications.length,1);
  assert.equal(notifications[0].options.tag,'lefteria-match-rotation');
  assert.doesNotMatch(JSON.stringify(notifications),/synthetic-game|token|player/i);
  handlers.notificationclick({notification:{close(){}},waitUntil:p=>{completion=p;}});
  await completion;
  assert.deepEqual(urls,['/app/match/synthetic-game-1#rotation-clock-title']);
});

test('a stale match opt-in stops before the next browser operation, including cleanup',async t=>{
  const replace=(name,value)=>{
    const original=Object.getOwnPropertyDescriptor(globalThis,name);
    Object.defineProperty(globalThis,name,{value,configurable:true});
    t.after(()=>{
      if(original)Object.defineProperty(globalThis,name,original);
      else delete globalThis[name];
    });
  };
  const origin='https://club.example';
  const key=Buffer.from([4,...Array(64).fill(1)]).toString('base64url');
  let action;
  const notification={requestPermission:()=>action('permission','granted')};
  const worker={scope:origin+'/mobile/rotation-alerts/match/',active:{state:'activated'},pushManager:{
    getSubscription:()=>action('lookup',{unsubscribe:()=>action('remove',true)}),
    subscribe:()=>action('subscribe',{endpoint:'synthetic',unsubscribe:()=>action('rollback',true)})
  }};
  replace('window',{isSecureContext:true,PushManager:{},Notification:notification});
  replace('Notification',notification);
  replace('location',{origin});
  replace('navigator',{serviceWorker:{register:()=>action('register',worker)}});
  const steps=['permission','register','lookup','remove','subscribe','save'];
  for(const stop of [...steps,'complete','rejected']){
    const calls=[];
    let active=true;
    action=async(name,value)=>{
      calls.push(name);
      if(name===stop)active=false;
      return value;
    };
    const accepted=await subscribeRotation('match',key,()=>action('save',stop!=='rejected'),()=>active);
    assert.equal(accepted,stop==='complete',stop);
    const expected=stop==='complete'?steps:stop==='rejected'?[...steps,'rollback']:steps.slice(0,steps.indexOf(stop)+1);
    assert.deepEqual(calls,expected,stop);
  }
});
