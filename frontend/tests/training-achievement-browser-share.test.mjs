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
