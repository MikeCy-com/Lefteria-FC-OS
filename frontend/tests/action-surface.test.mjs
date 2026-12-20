import test from 'node:test';
import assert from 'node:assert/strict';
import {actionSurfacePosition} from '../src/lib/public/action-surface.ts';

const contained=(result,surface,viewport)=>{
  assert.ok(result.left>=viewport.left+8);
  assert.ok(result.top>=viewport.top+8);
  assert.ok(result.left+Math.min(surface.width,result.maxWidth)<=viewport.left+viewport.width-8);
  assert.ok(result.top+Math.min(surface.height,result.maxHeight)<=viewport.top+viewport.height-8);
};

test('action surfaces remain inside narrow and panned visual viewports at every edge',()=>{
  for(const viewport of [{left:0,top:0,width:320,height:740},{left:82,top:120,width:160,height:280}]){
    for(const corner of ['top-left','top-right','bottom-left','bottom-right']){
      const left=viewport.left+(corner.endsWith('left')?0:viewport.width-44);
      const top=viewport.top+(corner.startsWith('top')?0:viewport.height-44);
      const anchor={left,right:left+44,top,bottom:top+44};
      for(const alignment of ['center','end']){
        const surface={width:350,height:180};
        contained(actionSurfacePosition(anchor,surface,viewport,alignment),surface,viewport);
      }
    }
  }
});

test('overflow uses space above a low row and leaves long lists scrollable',()=>{
  const viewport={left:0,top:0,width:390,height:844},anchor={left:330,right:374,top:750,bottom:794};
  const surface={width:230,height:1200},result=actionSurfacePosition(anchor,surface,viewport);
  assert.ok(result.top<anchor.top);
  assert.ok(result.maxHeight>500&&result.maxHeight<surface.height);
  contained(result,surface,viewport);
});

test('a long tooltip can use the full viewport when neither side has enough room',()=>{
  const viewport={left:35,top:70,width:180,height:240},anchor={left:100,right:144,top:160,bottom:204};
  const surface={width:164,height:210},result=actionSurfacePosition(anchor,surface,viewport,'center');
  assert.ok(result.maxHeight>=surface.height,'the label remains readable without being cut to one side of the button');
  contained(result,surface,viewport);
});
