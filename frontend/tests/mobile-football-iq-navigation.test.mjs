import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {stripTypeScriptTypes} from 'node:module';
import {compile} from 'svelte/compiler';

const source=name=>readFileSync(new URL('../src/lib/mobile/components/MobileFootballIq'+name+'.svelte',import.meta.url),'utf8');

test('active Football IQ views compile and keep private information in the current session',()=>{
  for(const name of ['Journey','Pitch','Progress','Recommendation','Review']){
    const text=source(name);
    assert.deepEqual(compile(text,{filename:name+'.svelte',generate:'client'}).warnings.map(w=>w.code),[],name);
    assert.doesNotMatch(text,/localStorage|sessionStorage|fetch\(|\{@html/);
    assert.match(text,/:focus-visible/);
  }
});

test('the movement pad places both horizontal arrows on the same row as wait',()=>{
  const pitch=source('Pitch');
  assert.match(pitch,/\.movement button\{[^}]*grid-row:2/);
  assert.match(pitch,/\.movement \.up\{grid-row:1\}/);
  assert.match(pitch,/\.movement \.down\{grid-row:3\}/);
  assert.match(pitch,/aria-label="Αριστερά"[\s\S]*aria-label="Αναμονή"[\s\S]*aria-label="Δεξιά"/);
  assert.match(pitch,/reviewing&&receipt\}\s*<MobileFootballIqReview/);
  assert.match(pitch,/bind:this=\{reviewButton\} data-testid="football-iq-review-open"/);
});

test('private review, reading and history navigation restore focus only within the still-active view',async()=>{
  for(const [name,fn,invoke] of [
    ['Pitch','returnToResult','returnToResult()'],
    ['Recommendation','closeReading','closeReading()'],
    ['Progress','changePage','changePage(1)']
  ]){
    const text=source(name);
    const body=stripTypeScriptTypes(text.slice(text.indexOf('async function '+fn)).split('\n  }')[0]+'\n}');
    const run=new Function('tick',`
      let alive=true,reviewing=true,receipt={},epoch=1,article={},readingNotice=false;
      let history={},busy=false,pageCount=2,page=0,focused=0;
      const currentScope=()=>true,session={isCurrent:()=>true},hidden=()=>false;
      const pageIsHidden=hidden,isExpired=hidden;
      const reviewButton={focus(){focused++;}},openButton=reviewButton,samplesHeading=reviewButton;
      ${body}
      return {start:()=>${invoke},dispose:()=>{alive=false;},focused:()=>focused};
    `);
    for(const disposed of [true,false]){
      const gate=Promise.withResolvers(),view=run(()=>gate.promise);
      const command=view.start();
      assert.equal(view.focused(),0);
      if(disposed)view.dispose();
      gate.resolve();await command;
      assert.equal(view.focused(),disposed?0:1,name);
    }
  }
});
