import test from 'node:test';
import assert from 'node:assert/strict';
import {educationalCatalog} from '../src/lib/mobile/training-achievements.ts';
import {educationalShareCard,renderEducationalSharePng} from '../src/lib/mobile/training-achievement-share-card.ts';
const collection=(earned=true)=>({status:'available',catalog_version:1,items:educationalCatalog.map((x,i)=>({code:x.code,target:x.target,progress:i===0&&earned?1:0,earned:i===0&&earned}))});
test('earned badge only, fixed safe copy and story/square sizes',()=>{
  const story=educationalShareCard(collection(),'first_lesson','story');
  assert.deepEqual([story.width,story.height],[1080,1920]);
  const square=educationalShareCard(collection(),'first_lesson','square');
  assert.deepEqual([square.width,square.height],[1080,1080]);
  assert.equal(story.title,educationalCatalog[0].title);
  assert.equal(story.url,'https://lefteriafc.cy/');
  assert.match(story.label,/ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ/);
  assert.ok(Object.isFrozen(story));
  assert.equal(educationalShareCard(collection(false),'first_lesson','story'),null);
  for(const code of ['mvp','football_scholar','<private>',null,{}])assert.equal(educationalShareCard(collection(),code,'story'),null);
  assert.equal(educationalShareCard(collection(),'first_lesson','landscape'),null);
  assert.equal(educationalShareCard({...collection(),player_id:'private'},'first_lesson','story'),null);
  const tampered=collection();tampered.items[0].score=100;
  assert.equal(educationalShareCard(tampered,'first_lesson','story'),null);
});
test('renderer refuses server-side calls without a browser',async()=>{
  assert.equal(await renderEducationalSharePng(collection(),'first_lesson','story'),null);
});
test('canvas rendering stays local and produces a PNG with fixed copy',async()=>{
  const texts=[];const canvas={width:0,height:0,getContext:()=>({
    fillRect(){},strokeRect(){},beginPath(){},arc(){},stroke(){},moveTo(){},lineTo(){},
    fillText(value){texts.push(value)}
  }),toBlob(callback,type){callback(new Blob(['fixture'],{type}))}};
  const previous=Object.getOwnPropertyDescriptor(globalThis,'document');
  Object.defineProperty(globalThis,'document',{configurable:true,value:{createElement(tag){assert.equal(tag,'canvas');return canvas}}});
  try{
    const blob=await renderEducationalSharePng(collection(),'first_lesson','story');
    assert.equal(blob.type,'image/png');
    assert.deepEqual([canvas.width,canvas.height],[1080,1920]);
    assert.deepEqual(texts,['ΛΕΥΤΕΡΙΑ FC ACADEMY','TRAINING HUB · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ','Πρώτο μάθημα','Ολοκλήρωσα το πρώτο μου μάθημα.','ONE TEAM • ONE DREAM','https://lefteriafc.cy/']);
    assert.equal(await renderEducationalSharePng(collection(false),'first_lesson','story'),null);
  }finally{
    if(previous)Object.defineProperty(globalThis,'document',previous);else delete globalThis.document;
  }
});
