import test from 'node:test';
import assert from 'node:assert/strict';
import {NoColorSpace,SRGBColorSpace} from 'three';
import {footballPixelRatio,FOOTBALL_PIXEL_BUDGET,FOOTBALL_ECONOMY_PIXEL_BUDGET,FOOTBALL_HIGH_PIXEL_BUDGET} from '../src/lib/football/renderer.ts';
import {FOOTBALL_GRAPHICS_STORAGE_KEY,readFootballGraphicsQuality,saveFootballGraphicsQuality,parseFootballGraphicsQuality} from '../src/lib/football/graphics-quality.ts';
import {createFootballResources} from '../src/lib/football/resources.ts';

test('phone silhouettes can render at2x while large screens stay inside the framebuffer budget',()=>{
  assert.equal(footballPixelRatio(334,514,3),2);
  assert.equal(footballPixelRatio(334,514,1.5),1.5);
  for(const [width,height] of [[320,420],[844,390],[1440,900],[3840,2160]]){
    const ratio=footballPixelRatio(width,height,3);
    assert.ok(ratio>0&&ratio<=2);
    assert.ok(width*height*ratio*ratio<=FOOTBALL_PIXEL_BUDGET+1);
  }
  for(const ratio of [NaN,Infinity,-1,0])assert.equal(footballPixelRatio(390,600,ratio),1);
});

test('shared graphics quality keeps HD explicit and caps all framebuffers',()=>{
  assert.equal(footballPixelRatio(390,844,3,'auto'),2);
  assert.equal(footballPixelRatio(390,844,3,'high'),3,'HD mode can render true 3x phone silhouettes');
  assert.equal(footballPixelRatio(390,844,3,'economy'),1.25);
  for(const [quality,limit,cap] of [
    ['auto',FOOTBALL_PIXEL_BUDGET,2],
    ['economy',FOOTBALL_ECONOMY_PIXEL_BUDGET,1.25],
    ['high',FOOTBALL_HIGH_PIXEL_BUDGET,3]
  ]){
    for(const [width,height] of [[320,420],[844,390],[1440,900],[3840,2160]]){
      const ratio=footballPixelRatio(width,height,3,quality);
      assert.ok(Number.isFinite(ratio)&&ratio>0&&ratio<=cap,quality);
      assert.ok(width*height*ratio*ratio<=limit+1,`${quality} respects the frame budget`);
    }
  }
});

test('player and coach share a device-local quality preference without requiring storage',()=>{
  const values=new Map();
  const storage={
    getItem:key=>values.get(key)??null,
    setItem:(key,value)=>values.set(key,value)
  };
  assert.equal(readFootballGraphicsQuality(storage),'auto');
  assert.equal(saveFootballGraphicsQuality('high',storage),true);
  assert.equal(values.get(FOOTBALL_GRAPHICS_STORAGE_KEY),'high');
  assert.equal(readFootballGraphicsQuality(storage),'high');
  assert.equal(saveFootballGraphicsQuality('economy',storage),true);
  assert.equal(readFootballGraphicsQuality(storage),'economy');
  values.set(FOOTBALL_GRAPHICS_STORAGE_KEY,'ultra');
  assert.equal(readFootballGraphicsQuality(storage),'auto','outdated or forged values are never used');
  assert.equal(parseFootballGraphicsQuality('prototype'),'auto');
  assert.equal(readFootballGraphicsQuality({getItem(){throw Error('blocked');}}),'auto');
  assert.equal(saveFootballGraphicsQuality('high',{setItem(){throw Error('blocked');}}),false);
  assert.equal(readFootballGraphicsQuality(null),'auto');
  assert.equal(saveFootballGraphicsQuality('high',null),false);
});

test('late local texture completion wakes a live scene once and never revives a disposed scene',()=>{
  const PreviousImage=globalThis.Image,images=[];
  class LocalImage{
    complete=false;naturalWidth=0;onload=null;onerror=null;src='';
    constructor(){images.push(this);}
    removeAttribute(name){if(name==='src')this.src='';}
  }
  globalThis.Image=LocalImage;
  try{
    let redraws=0;
    const resources=createFootballResources({capabilities:{getMaxAnisotropy:()=>4}},()=>redraws++);
    const fallback={width:8,height:8};
    const colour=resources.imageMap('/football/test-colour.jpg',fallback);
    const colourImage=images.at(-1);
    const normal=resources.imageMap('/football/test-normal.jpg',fallback,false);
    const normalImage=images.at(-1);
    assert.equal(colour.colorSpace,SRGBColorSpace);assert.equal(normal.colorSpace,NoColorSpace);
    assert.equal(colour.image,fallback);assert.equal(colour.anisotropy,4);
    let replacedStorage=0;colour.addEventListener('dispose',()=>replacedStorage++);
    colourImage.onload();assert.equal(colour.image,colourImage);assert.equal(redraws,1);
    assert.equal(replacedStorage,1,'fallback GPU dimensions are released before the full image is uploaded');
    const late=normalImage.onload;
    let disposed=0;colour.addEventListener('dispose',()=>disposed++);normal.addEventListener('dispose',()=>disposed++);
    resources.dispose();resources.dispose();
    assert.equal(disposed,2);assert.equal(normalImage.onload,null);assert.equal(normalImage.src,'');
    assert.equal(replacedStorage,2,'only one final scene disposal follows the image replacement');
    late();assert.equal(normal.image,fallback);assert.equal(redraws,1);
  }finally{if(PreviousImage===undefined)delete globalThis.Image;else globalThis.Image=PreviousImage;}
});

test('missing surface detail retains its valid fallback without an ongoing rendering wake',()=>{
  const PreviousImage=globalThis.Image,images=[];
  globalThis.Image=class{complete=false;naturalWidth=0;onload=null;onerror=null;src='';constructor(){images.push(this);}removeAttribute(){}};
  try{
    let redraws=0;
    const resources=createFootballResources({capabilities:{getMaxAnisotropy:()=>1}},()=>redraws++);
    const fallback={width:8,height:8},map=resources.imageMap('/football/missing.jpg',fallback);
    images.at(-1).onerror();assert.equal(map.image,fallback);assert.equal(redraws,0);
    assert.equal(images.at(-1).onload,null);resources.dispose();
  }finally{if(PreviousImage===undefined)delete globalThis.Image;else globalThis.Image=PreviousImage;}
});
