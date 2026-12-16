import test from 'node:test';
import assert from 'node:assert/strict';
import {NoColorSpace,SRGBColorSpace} from 'three';
import {footballPixelRatio,FOOTBALL_PIXEL_BUDGET} from '../src/lib/football/renderer.ts';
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
