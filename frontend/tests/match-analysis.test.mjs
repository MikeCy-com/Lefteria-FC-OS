import test from 'node:test';
import assert from 'node:assert/strict';
import {validVideoFile,durationMs,videoTimeMs,createEvent,clipWindow,clockText,normalizedPoint,createMark,filterEvents,validateClipRange,eventClipRange,playlistEvents,movePlaylistEntry,summarizeTags} from '../src/lib/football/match-analysis.ts';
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

test('custom clip boundaries stay within the file, contain the tag and remain bounded',()=>{
 const event=createEvent(1,5000,200000,'pass');
 assert.deepEqual(validateClipRange(event,200000,1000,7000),{startMs:1000,endMs:7000});
 for(const [a,b] of [[-1,6000],[0,200001],[6000,7000],[0,4999],[5000,5000],[0,120001],[NaN,6000],[0,6000.5]])
   assert.equal(validateClipRange(event,200000,a,b),null);
 assert.deepEqual(eventClipRange(event,200000),{startMs:0,endMs:10000});
 assert.deepEqual(eventClipRange(event,200000,{startMs:4000,endMs:6000}),{startMs:4000,endMs:6000});
 assert.equal(eventClipRange(event,200000,{startMs:6000,endMs:7000}),null);
 const edge=createEvent(2,200000,200000,'other');
 assert.deepEqual(validateClipRange(edge,200000,199999,200000),{startMs:199999,endMs:200000});
});
test('presentation order is explicit and deleted or duplicate events are excluded',()=>{
 const a=createEvent(1,9000,12000,'press'),b=createEvent(2,1000,12000,'pass'),c=createEvent(3,5000,12000,'shot');
 const ids=[3,1,2],events=[a,b,c];
 assert.deepEqual(playlistEvents(events,[3,1,3,99,2]),[c,a,b]);
 assert.deepEqual(movePlaylistEntry(ids,1,-1),[1,3,2]);
 assert.deepEqual(movePlaylistEntry(ids,1,1),[3,2,1]);
 assert.deepEqual(movePlaylistEntry(ids,3,-1),ids);
 assert.deepEqual(movePlaylistEntry(ids,99,1),ids);
 assert.deepEqual(ids,[3,1,2]);
 assert.deepEqual(playlistEvents([b,c],ids),[c,b]);
});
test('tag summary describes only entered observations',()=>{
 const a=createEvent(1,1000,10000,'pass'),b=createEvent(2,2000,10000,'pass'),c=createEvent(3,3000,10000,'shot');
 a.quality='positive';b.quality='review';c.favorite=true;
 const summary=summarizeTags([a,b,c]);
 assert.equal(summary.total,3);assert.equal(summary.byKind.pass,2);assert.equal(summary.byKind.shot,1);assert.equal(summary.byKind.goal,0);
 assert.equal(summary.positive,1);assert.equal(summary.review,1);assert.equal(summary.favorites,1);
});
