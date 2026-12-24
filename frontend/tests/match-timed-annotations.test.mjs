import test from 'node:test';
import assert from 'node:assert/strict';
import {annotationKeyframe,createTimedAnnotation,annotationWithinClip,timedMarkAt,activeTimedMarks,maximumTimedAnnotations,maximumTimedSpanMs} from '../src/lib/football/match-timed-annotations.ts';

const clip={startMs:1000,endMs:15000};
const key=(timeMs,x,y,kind='arrow')=>({timeMs,mark:{kind,from:{x,y},to:{x:x+.2,y}}});
test('manual keyframes interpolate both endpoints only inside the confirmed time interval',()=>{
 const first=key(2000,.1,.2),last=key(6000,.5,.6);
 const before=structuredClone({first,last,clip}),track=createTimedAnnotation(first,last,clip);
 assert.ok(track);assert.deepEqual(timedMarkAt(track,2000,clip),first.mark);
 const mid=timedMarkAt(track,4000,clip);
 for(const [actual,expected] of [[mid.from.x,.3],[mid.from.y,.4],[mid.to.x,.5],[mid.to.y,.4]])assert.ok(Math.abs(actual-expected)<1e-9);
 assert.deepEqual(timedMarkAt(track,6000,clip),last.mark);
 assert.equal(timedMarkAt(track,1999,clip),null);assert.equal(timedMarkAt(track,6001,clip),null);
 assert.deepEqual({first,last,clip},before);
 first.mark.from.x=.99;assert.equal(track.start.mark.from.x,.1);
});
test('reject invalid shape, chronology, duration, mismatched type and clip overflow',()=>{
 const a=key(2000,.1,.2);
 for(const b of [key(2000,.5,.5),key(1999,.5,.5),key(2000+maximumTimedSpanMs+1,.5,.5),key(6000,.5,.5,'line'),key(15001,.5,.5),key(6000,.9,.5)]){
  assert.equal(createTimedAnnotation(a,b,clip),null);
 }
 assert.equal(annotationKeyframe(999,a.mark,clip),null);
 assert.equal(annotationKeyframe(NaN,a.mark,clip),null);
 assert.equal(annotationKeyframe(2000,{kind:'zone',from:{x:.5,y:.5},to:{x:.5,y:.6}},clip),null);
 const track=createTimedAnnotation(a,key(6000,.5,.6),clip);
 assert.equal(annotationWithinClip(track,{startMs:3000,endMs:7000}),false);
 assert.equal(timedMarkAt(track,4000,{startMs:3000,endMs:7000}),null);
 assert.equal(timedMarkAt(track,NaN,clip),null);
});
test('hide degenerate interpolated geometry and cap visible annotation count',()=>{
 const a=key(2000,.1,.2),b={timeMs:6000,mark:{kind:'arrow',from:{...a.mark.to},to:{...a.mark.from}}};
 const crossing=createTimedAnnotation(a,b,clip);assert.ok(crossing);
 assert.equal(timedMarkAt(crossing,4000,clip),null);
 const normal=createTimedAnnotation(a,key(6000,.5,.6),clip);
 assert.equal(activeTimedMarks(Array.from({length:20},()=>normal),4000,clip).length,maximumTimedAnnotations);
 assert.deepEqual(activeTimedMarks([normal],8000,clip),[]);
});
