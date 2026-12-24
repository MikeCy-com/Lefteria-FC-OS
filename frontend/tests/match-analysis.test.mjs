import test from 'node:test';
import assert from 'node:assert/strict';
import {validVideoFile,durationMs,videoTimeMs,createEvent,clipWindow,clockText,normalizedPoint,createMark,filterEvents} from '../src/lib/football/match-analysis.ts';
test('local analysis accepts bounded supported video types',()=>{
  assert.equal(validVideoFile({type:'video/mp4',size:10}),true);
  for(const file of [{type:'text/html',size:10},{type:'video/webm',size:0},{type:'video/mp4',size:2000000001}])assert.equal(validVideoFile(file),false);
  assert.equal(durationMs(120.5),120500);assert.equal(durationMs(Infinity),null);assert.equal(durationMs(10801),null);
  assert.equal(videoTimeMs(1.23,2000),1230);assert.equal(videoTimeMs(-1,2000),null);assert.equal(videoTimeMs(3,2000),null);
});
test('tags are independent observations and clips clamp to actual file duration',()=>{
  const a=createEvent(1,1000,12000,'pass'),b=createEvent(2,11000,12000,'press');
  assert.deepEqual(clipWindow(a,12000),{startMs:0,endMs:6000});
  assert.deepEqual(clipWindow(b,12000),{startMs:6000,endMs:12000});
  assert.equal(createEvent(1,12001,12000,'pass'),null);
  assert.equal(createEvent(0,1000,12000,'pass'),null);assert.equal(createEvent(1,1000,12000,'unknown'),null);
  assert.equal(clockText(61300),'01:01.3');
});
test('annotation geometry is normalized, immutable and bounded',()=>{
  const a=normalizedPoint(100,50,400,200),b=normalizedPoint(300,150,400,200);
  assert.deepEqual(a,{x:.25,y:.25});assert.equal(normalizedPoint(-1,0,400,200),null);
  const mark=createMark('arrow',a,b);a.x=0;assert.equal(mark.from.x,.25);
  assert.equal(createMark('zone',{x:0,y:0},{x:0,y:1}),null);
  assert.equal(createMark('circle',{x:0,y:0},{x:2,y:.5}),null);
  assert.equal(createMark('line',b,b),null);
});
test('filters sort tags without mutating their original order',()=>{
  const a=createEvent(1,9000,12000,'press'),b=createEvent(2,1000,12000,'pass');
  b.favorite=true;b.quality='positive';
  const events=[a,b];assert.deepEqual(filterEvents(events,'all','all',false),[b,a]);
  assert.deepEqual(filterEvents(events,'all','positive',true),[b]);assert.deepEqual(events,[a,b]);
});
