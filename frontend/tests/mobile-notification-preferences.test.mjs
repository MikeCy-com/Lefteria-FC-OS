import assert from 'node:assert/strict';
import test from 'node:test';
import {readFileSync} from 'node:fs';
import {stripTypeScriptTypes} from 'node:module';
import {compile} from 'svelte/compiler';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';
import {validDevicePushConfig,browserPushSubscription,enableBrowserPush,disableBrowserPush} from '../src/lib/mobile/web-push.ts';

const source=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');

test('checking account device counts never subscribes and rejects responses above the three-device cap',async()=>{
  const calls=[];
  let config={enabled:true,public_key:'A'.repeat(87),active_devices:3};
  const controller=createMobileAuthController({
    baseUrl:'https://club.example',storage:{readToken:()=> 'isolated-member',write(){},clear(){}},
    async fetch(input,init){
      const request=new Request(input,init);
      if(request.url.endsWith('/auth/me'))return Response.json({
        id:'21111111-1111-4111-8111-111111111111',name:'Synthetic',role:'player',phone:'+35799000000',
        current_role_available:true,available_roles:['player'],platform:'Web/PWA',
        created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z'
      });
      calls.push(request);
      return Response.json(config);
    }
  });
  await controller.bootstrap();
  assert.deepEqual(await controller.getDevicePushConfig(),config);
  config={...config,active_devices:4};
  await assert.rejects(controller.getDevicePushConfig(),/Unverified device push configuration/);
  assert.equal(validDevicePushConfig({enabled:true,active_devices:0,public_key:null}),false);
  config={enabled:false,active_devices:0,public_key:null};
  assert.deepEqual(await controller.getDevicePushConfig(),config);
  assert.equal(calls.length,3);
  for(const request of calls){
    assert.equal(request.method,'GET');
    assert.equal(request.url,'https://club.example/api/mobile/app/push');
    assert.equal(request.cache,'no-store');
    assert.equal(request.body,null);
  }
});

test('device inspection, actual opt-in and device count refresh remain separate',()=>{
  const panel=source('WebPushControls');
  const refresh=panel.slice(panel.indexOf('async function refresh'),panel.indexOf('async function enable'));
  assert.match(refresh,/controller\.getDevicePushConfig\(\)/);
  assert.match(refresh,/browserPushSubscription\(\(\)=>current\(\)\)/);
  assert.doesNotMatch(refresh,/enableBrowserPush|disableBrowserPush|requestPermission|subscribeDevicePush/);
  assert.match(panel,/data-testid="device-push-retry"[^>]+onclick=\{\(\)=>void refresh\(\)\}/);
  assert.equal(panel.match(/countStale=true/g)?.length,2);
  assert.match(panel,/\{#if !countStale\}[\s\S]*settings\.active_devices/);
});

test('delayed device prompts and removals cannot cross inbox identities or publish stale receipts',async()=>{
  const panel=source('WebPushControls');
  const script=stripTypeScriptTypes(panel.slice(panel.indexOf('  let supported='),panel.indexOf('</script>')));
  const mount=new Function('controller','device','prompt','remove',`
    const $state=value=>value,hasDevicePushSupport=()=>true;
    const browserPushSubscription=async()=>device;
    const enableBrowserPush=(_,persist)=>prompt(persist),disableBrowserPush=prompt;
    let dispose;
    const onMount=fn=>{dispose=fn();};
    ${script}
    return {start:remove?disable:enable,dispose,replace:next=>{controller=next;},
      status:()=>({success,error,countStale,busy})};
  `);
  for(const remove of [false,true])for(const change of ['none','logout','role','actor','busy','denied','dispose','replace','late','actorAfterWrite','organizationAfterWrite']){
    const gate=Promise.withResolvers(),receipt=Promise.withResolvers(),writing=Promise.withResolvers();
    const user={id:'first',role:change==='organizationAfterWrite'?'management':'player',current_role_available:true};
    let state={status:'authenticated',user,busy:false,organization:{organization_id:'lefteria_fc'}},notify,accepted;
    const calls=[];
    const write=async kind=>{calls.push(kind);writing.resolve();return receipt.promise;};
    const owner={
      subscribe(fn){notify=fn;fn();return ()=>{};},getState:()=>state,
      getDevicePushConfig:async()=>({enabled:true,public_key:'synthetic',active_devices:0}),
      subscribeDevicePush:()=>write('enable'),unsubscribeDevicePush:()=>write('disable')
    };
    const mounted=mount(owner,remove?{}:null,async persist=>{
      await gate.promise;
      accepted=await persist('fake-endpoint','fake-key','fake-auth');
      if(!accepted)throw new Error('Rejected');
      return true;
    },remove);
    await new Promise(resolve=>setImmediate(resolve));
    assert.equal(mounted.status().busy,false);
    const pending=mounted.start();
    const inFlight=['late','actorAfterWrite','organizationAfterWrite'].includes(change);
    if(inFlight){gate.resolve();await writing.promise;}
    if(change==='actorAfterWrite')state.user={...user,id:'replacement'};
    if(change==='organizationAfterWrite')state.organization={organization_id:'lefteria_fc_academy'};
    if(change==='logout'||change==='late'){
      state={status:'anonymous',user:null};notify();
      state={status:'authenticated',user,busy:false};
    }
    if(change==='role')state.user={...user,role:'coach'};
    if(change==='actor')state.user={...user,id:'other'};
    if(change==='busy')state.busy=true;
    if(change==='denied')state.user={...user,current_role_available:false};
    if(change==='dispose')mounted.dispose();
    if(change==='replace')mounted.replace({...owner});
    notify();gate.resolve();receipt.resolve(true);await pending;
    assert.deepEqual(calls,change==='none'||inFlight?[remove?'disable':'enable']:[],change);
    assert.equal(accepted,change==='none',change);
    assert.equal(Boolean(mounted.status().success),change==='none',change);
    assert.equal(mounted.status().countStale,change==='none',change);
    if(change!=='busy')assert.equal(mounted.status().error,null,change);
  }
});

test('browser operations stop at delayed permission, worker, subscription and receipt boundaries',async t=>{
  const key=Buffer.from([4,...Array(64).fill(1)]).toString('base64url');
  const replace=(name,value)=>{
    const original=Object.getOwnPropertyDescriptor(globalThis,name);
    Object.defineProperty(globalThis,name,{value,configurable:true});
    t.after(()=>{
      if(original)Object.defineProperty(globalThis,name,original);
      else delete globalThis[name];
    });
  };
  let step;
  const notification={requestPermission:()=>step('permission','granted')};
  const device={endpoint:'synthetic',getKey:()=>new ArrayBuffer(16),unsubscribe:()=>step('unsubscribe',true)};
  const worker={scope:'https://example.test/mobile/',active:{state:'activated'},pushManager:{
    getSubscription:()=>step('lookup',device),
    subscribe:()=>step('subscribe',{...device,unsubscribe:()=>step('rollback',true)})
  }};
  replace('window',{location:{origin:'https://example.test'},isSecureContext:true,PushManager:{},Notification:notification,setTimeout,clearTimeout});
  replace('Notification',notification);
  replace('navigator',{serviceWorker:{register:()=>step('register',worker),getRegistration:()=>step('worker',worker)}});
  const enable=current=>enableBrowserPush(key,()=>step('save',true),current);
  const disable=current=>disableBrowserPush(()=>step('remove',true),current);
  // A second tab can replace the device without changing this account.
  for(const action of ['enable','reject','disable']){
    for(const result of ['changed','unavailable']){
      const calls=[];
      let written=false;
      step=async(name,value)=>{
        calls.push(name);
        if(name==='lookup'&&written){
          if(result==='unavailable')throw new Error('Unavailable');
          return {...device,endpoint:'replacement'};
        }
        if(name==='remove'||name==='save'){
          written=true;
          if(action==='reject')throw new Error('Rejected');
        }
        return value;
      };
      if(action==='reject')await assert.rejects(enable(),/Rejected/);
      else assert.equal(await (action==='enable'?enable():disable()),false);
      assert.equal(calls.filter(n=>n==='permission').length,action==='disable'?0:1);
      assert.equal(calls.filter(n=>n==='save'||n==='remove').length,1);
      assert.deepEqual(calls.slice(calls.indexOf(action==='disable'?'remove':'save')+1),['worker','lookup']);
    }
  }
  for(const [operation,order] of [
    [enable,['permission','register','lookup','unsubscribe','subscribe','save','worker','lookup']],
    [disable,['worker','lookup','remove','worker','lookup','unsubscribe']]
  ]){
    for(const [index,boundary] of order.entries()){
      const waiting=Promise.withResolvers(),release=Promise.withResolvers();
      const calls=[];
      let active=true;
      step=async(name,value)=>{
        calls.push(name);
        if(calls.length===index+1){waiting.resolve();await release.promise;}
        return value;
      };
      const pending=operation(()=>active);
      await waiting.promise;
      active=false;release.resolve();
      assert.equal(await pending,false,boundary);
      assert.deepEqual(calls,order.slice(0,index+1),boundary);
    }
    const calls=[];
    step=async(name,value)=>{calls.push(name);return value;};
    assert.equal(await operation(),true);
    assert.deepEqual(calls,order);
  }
  // A fresh worker can still be installing after register() resolves.
  for(const outcome of ['activated','redundant','account-change']){
    const calls=[];
    let current=true;
    step=async(name,value)=>{calls.push(name);return value;};
    worker.active=null;
    const installing=worker.installing=Object.assign(new EventTarget(),{state:'installing'});
    const pending=enable(()=>current);
    await new Promise(resolve=>setImmediate(resolve));
    assert.deepEqual(calls,['permission','register'],'do not access subscriptions before activation');
    current=outcome!=='account-change';
    installing.state=outcome==='redundant'?'redundant':'activated';
    installing.dispatchEvent(new Event('statechange'));
    if(outcome==='redundant')await assert.rejects(pending,/ενεργοποιήθηκε/);
    else assert.equal(await pending,current);
    assert.deepEqual(calls,outcome==='activated'
      ?['permission','register','lookup','unsubscribe','subscribe','save','worker','lookup']
      :['permission','register']);
  }
  worker.active={state:'activated'};worker.installing=null;
  const calls=[];
  step=async(name,value)=>{calls.push(name);return value;};
  worker.scope='https://example.test/';
  assert.equal(await browserPushSubscription(),null,'a root service worker cannot prove club registration');
  await assert.rejects(enable());
  assert.deepEqual(calls,['worker','permission','register']);
  worker.scope='https://example.test/mobile/';
  calls.length=0;
  await assert.rejects(disableBrowserPush(()=>step('remove',true),()=>true,'another-device'));
  await assert.rejects(enableBrowserPush(key,()=>step('save',true),()=>true,null));
  assert.deepEqual(calls,['worker','lookup','permission','register','lookup'],'never remove a replacement endpoint');
  calls.length=0;
  step=async(name,value)=>{calls.push(name);return name==='unsubscribe'?false:value;};
  await assert.rejects(enable());
  assert.deepEqual(calls,['permission','register','lookup','unsubscribe']);
  for(const stale of [false,true]){
    let active=true;
    const calls=[];
    step=async(name,value)=>{calls.push(name);return value;};
    const rejected=enableBrowserPush(key,async()=>{active=!stale;throw new Error('Rejected');},()=>active);
    if(stale)assert.equal(await rejected,false);
    else await assert.rejects(rejected,/Rejected/);
    assert.equal(calls.includes('rollback'),!stale);
  }
});

test('quiet hours display tracks the chosen wall times, undo requires no operation or permission',()=>{
  const quiet=source('TrainingPushQuietHours');
  assert.match(quiet,/endMinute<startMinute/);
  assert.match(quiet,/data-testid="quiet-hours-preview"/);
  assert.match(quiet,/type="button" disabled=\{busy\} onclick=\{reset\}/);
  const reset=quiet.slice(quiet.indexOf('function reset'),quiet.indexOf('function visible'));
  assert.match(reset,/zone=savedZone;start=savedStart;end=savedEnd/);
  assert.doesNotMatch(reset,/run\(|operate\(|fetch\(/);
  assert.match(source('TrainingPushPreference'),/track="academy"/);
  assert.match(source('FanTrainingPushPreference'),/track="fan"/);
});

test('notification surfaces compile cleanly without independent permission prompts or storage',()=>{
  for(const name of ['WebPushControls','TrainingPushPreference','FanTrainingPushPreference','TrainingPushQuietHours']){
    const text=source(name);
    assert.deepEqual(compile(text,{filename:'Mobile'+name+'.svelte',generate:'client'}).warnings.map(w=>w.code),[],name);
    assert.doesNotMatch(text,/requestPermission\(|localStorage|sessionStorage|fetch\(|showNotification\(/);
    assert.match(text,/:focus-visible/);
  }
});
