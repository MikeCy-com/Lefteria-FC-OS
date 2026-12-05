import test from 'node:test';
import assert from 'node:assert/strict';
import {authorizedEducationalShareCard} from '../src/lib/mobile/training-achievement-share-card.ts';
import {prepareEducationalShare} from '../src/lib/mobile/training-achievement-browser-share.ts';

const auth=(code='first_lesson',format='story')=>({status:'authorized',catalog_version:1,code,format});
test('authorization projection strictly binds badge and format and excludes private fields',()=>{
  assert.equal(authorizedEducationalShareCard(auth(),'first_lesson','story').height,1920);
  for(const x of [null,[],{...auth(),player_id:'private'},{...auth(),score:100},{...auth(),catalog_version:2},
    {...auth(),status:'denied'},auth('first_assessment'),auth('first_lesson','square')]){
    assert.equal(authorizedEducationalShareCard(x,'first_lesson','story'),null);
  }
  assert.equal(authorizedEducationalShareCard(auth('mvp'),'mvp','story'),null);
});
test('preview never exports automatically; each explicit action rechecks authority',async()=>{
  const texts=[],downloads=[],shares=[],copies=[],revokes=[];
  let current=true,allowed=true,requests=0,supported=true,cancel=false,visible='visible';
  const restore=[];
  function install(object,key,value){
    const original=Object.getOwnPropertyDescriptor(object,key);
    Object.defineProperty(object,key,{configurable:true,value});
    restore.push(()=>original?Object.defineProperty(object,key,original):delete object[key]);
  }
  const canvas={getContext:()=>({fillRect(){},strokeRect(){},beginPath(){},arc(){},stroke(){},moveTo(){},lineTo(){},fillText(v){texts.push(v)}}),
    toBlob(callback,type){callback(new Blob(['png-fixture'],{type}))}};
  install(globalThis,'document',{get visibilityState(){return visible;},createElement(tag){
    if(tag==='canvas')return canvas;
    assert.equal(tag,'a');return {click(){downloads.push({href:this.href,filename:this.download});}};
  }});
  install(globalThis,'navigator',{canShare(){return supported;},async share(data){
    if(cancel)throw new DOMException('cancelled','AbortError');shares.push(data);
  },clipboard:{async writeText(value){copies.push(value);}}});
  install(URL,'createObjectURL',()=> 'blob:local-fixture');
  install(URL,'revokeObjectURL',value=>revokes.push(value));
  try{
    const capability={isCurrent:()=>current,authorize:async(code,format)=>{requests++;return allowed?auth(code,format):null;}};
    const prepared=await prepareEducationalShare(capability,'first_lesson','story');
    assert.ok(prepared);assert.equal(requests,1);
    assert.deepEqual([shares.length,downloads.length,copies.length],[0,0,0]);
    assert.deepEqual([prepared.width,prepared.height],[1080,1920]);
    supported=false;assert.equal(await prepared.perform('share'),'unsupported');
    assert.equal(downloads.length,0);
    supported=true;cancel=true;assert.equal(await prepared.perform('share'),'cancelled');assert.equal(downloads.length,0);
    cancel=false;assert.equal(await prepared.perform('share'),'share-sheet-completed');
    assert.equal(shares[0].files[0].name,'training-hub-story.png');
    assert.equal(shares[0].files[0].type,'image/png');
    assert.equal(shares[0].files[0].lastModified,0);
    assert.equal(await prepared.perform('copy'),'caption-copied');
    assert.equal(copies[0],prepared.caption);
    assert.equal(await prepared.perform('download'),'download-requested');
    assert.deepEqual(downloads,[{href:'blob:local-fixture',filename:'training-hub-story.png'}]);
    assert.equal(requests,6);
    visible='hidden';assert.equal(await prepared.perform('download'),'denied');visible='visible';
    allowed=false;assert.equal(await prepared.perform('share'),'denied');
    assert.deepEqual(revokes,['blob:local-fixture']);
    assert.equal(await prepared.perform('copy'),'denied');
    prepared.dispose();assert.equal(revokes.length,1);
    assert.equal(await prepareEducationalShare(capability,'first_lesson','story'),null);
    current=false;allowed=true;
    assert.equal(await prepareEducationalShare(capability,'first_lesson','story'),null);
    assert.equal(shares.length,1);assert.equal(downloads.length,1);
  }finally{for(const undo of restore.reverse())undo();}
});

test('deferred authority can expire only native activation without exporting or discarding the preview',async()=>{
  const effects={shares:0,downloads:0,copies:0,revocations:[]};
  const restore=[];
  function install(object,key,value){
    const original=Object.getOwnPropertyDescriptor(object,key);
    Object.defineProperty(object,key,{configurable:true,value});
    restore.push(()=>original?Object.defineProperty(object,key,original):delete object[key]);
  }
  let active=true,visible='visible',current=true,supported=true,allowed=true;
  let activationReads=0,authorizations=0,nativeError=null,deferred;
  const canvas={getContext:()=>({fillRect(){},strokeRect(){},beginPath(){},arc(){},stroke(){},moveTo(){},lineTo(){},fillText(){}}),
    toBlob(callback,type){callback(new Blob(['png-fixture'],{type}));}};
  const browser={canShare(){return supported;},async share(){
    effects.shares++;
    // A native API can reject for reasons unrelated to expired activation.
    // Its eventual error must not be reclassified from a later reading.
    if(nativeError){active=false;throw new DOMException('Native rejection',nativeError);}
  },clipboard:{async writeText(){effects.copies++;}}};
  const activation={configurable:true,get(){activationReads++;return {isActive:active};}};
  Object.defineProperty(browser,'userActivation',activation);
  install(globalThis,'navigator',browser);
  install(globalThis,'document',{get visibilityState(){return visible;},createElement(tag){
    if(tag==='canvas')return canvas;
    assert.equal(tag,'a');return {click(){effects.downloads++;}};
  }});
  install(URL,'createObjectURL',()=> 'blob:quiet-gesture-fixture');
  install(URL,'revokeObjectURL',value=>effects.revocations.push(value));
  const capability={isCurrent:()=>current,authorize(code,format){
    authorizations++;
    if(deferred){
      const promised=deferred.promise;
      deferred=null;
      return promised;
    }
    return Promise.resolve(allowed?auth(code,format):null);
  }};
  function deferAuthorization(){
    let resolve;
    const promise=new Promise(done=>{resolve=done;});
    deferred={promise};
    return resolve;
  }

  try{
    const preview=await prepareEducationalShare(capability,'first_lesson','story');
    assert.ok(preview);
    assert.equal(authorizations,1);
    assert.equal(activationReads,0,'Preparing a preview must not inspect transient activation');
    const resolve=deferAuthorization();
    const sharing=preview.perform('share');
    assert.equal(authorizations,2,'A native share must still start with an independent authorization');
    assert.equal(activationReads,0,'Do not inspect activation while server authority is pending');
    active=false;
    resolve(auth());
    assert.equal(await sharing,'gesture-expired');
    assert.equal(activationReads,1);
    assert.deepEqual(effects,{shares:0,downloads:0,copies:0,revocations:[]});
    assert.equal(preview.previewUrl,'blob:quiet-gesture-fixture');

    assert.equal(await preview.perform('download'),'download-requested');
    assert.equal(await preview.perform('copy'),'caption-copied');
    assert.equal(authorizations,4,'Each explicitly chosen fallback must revalidate the preview');
    assert.equal(activationReads,1,'Fallback does not require a Web Share activation check');

    allowed=false;
    assert.equal(await preview.perform('download'),'denied','Explicit fallback must honor a newly revoked authorization');
    assert.equal(authorizations,5);
    assert.deepEqual(effects,{shares:0,downloads:1,copies:1,revocations:['blob:quiet-gesture-fixture']});

    allowed=true;
    for(const kind of ['superseded-session','hidden-document','withdrawn-authorization']){
      active=true;current=true;visible='visible';
      const pending=await prepareEducationalShare(capability,'first_lesson','story');
      assert.ok(pending);
      const resolvePending=deferAuthorization();
      const action=pending.perform('share');
      const prior=activationReads;
      active=false;
      if(kind==='superseded-session')current=false;
      if(kind==='hidden-document')visible='hidden';
      resolvePending(kind==='withdrawn-authorization'?null:auth());
      assert.equal(await action,'denied',kind+' must never surface as gesture expiration');
      assert.equal(activationReads,prior,kind+' must not read activation before denial');
      assert.equal(effects.shares,0);
    }
    current=true;visible='visible';active=false;
    const legacy=await prepareEducationalShare(capability,'first_lesson','story');
    assert.ok(legacy);
    supported=false;
    const beforeUnsupported=activationReads;
    assert.equal(await legacy.perform('share'),'unsupported');
    assert.equal(activationReads,beforeUnsupported,'Browser support check precedes gesture status');
    supported=true;
    delete browser.userActivation;
    assert.equal(await legacy.perform('share'),'share-sheet-completed','Missing activation API must retain native share compatibility');
    assert.equal(effects.shares,1);
    Object.defineProperty(browser,'userActivation',activation);
    for(const [name,outcome] of [['NotAllowedError','failed'],['AbortError','cancelled']]){
      active=true;
      nativeError=name;
      assert.equal(await legacy.perform('share'),outcome);
    }
    assert.equal(effects.shares,3);
    assert.equal(effects.downloads,1);
    assert.equal(effects.copies,1);
    legacy.dispose();
  }finally{for(const undo of restore.reverse())undo();}
});
