import test from 'node:test';
import assert from 'node:assert/strict';
import {sessionMinuteTimeline} from '../src/lib/admin/session-presentation.ts';

test('session timeline follows current order and durations without changing the drills',()=>{
  const drills=Object.freeze([
    Object.freeze({duration_minutes:10}),
    Object.freeze({duration_minutes:25}),
    Object.freeze({duration_minutes:20})
  ]);
  assert.deepEqual(sessionMinuteTimeline(drills),[
    {start:0,end:10},{start:10,end:35},{start:35,end:55}
  ]);
  assert.deepEqual(sessionMinuteTimeline([drills[2],drills[0],drills[1]]),[
    {start:0,end:20},{start:20,end:30},{start:30,end:55}
  ]);
  assert.deepEqual(sessionMinuteTimeline([]),[]);
});

test('invalid or unfinished minutes do not invent later session positions',()=>{
  for(const duration_minutes of [NaN,Infinity,-1,0,1.5,121]){
    assert.deepEqual(sessionMinuteTimeline([{duration_minutes:10},{duration_minutes},{duration_minutes:20}]),[
      {start:0,end:10},{start:10,end:null},{start:null,end:null}
    ]);
  }
  assert.deepEqual(sessionMinuteTimeline([{duration_minutes:120},{duration_minutes:120}]),[
    {start:0,end:120},{start:120,end:240}
  ]);
});
