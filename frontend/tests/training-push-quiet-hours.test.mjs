import test from 'node:test';
import assert from 'node:assert/strict';
import {
  trainingPushQuietMinute,trainingPushQuietTime,validTrainingPushQuietHours,validTrainingPushQuietHoursRequest,
  validTrainingPushQuietTimezone
} from '../src/lib/mobile/training-push-quiet-hours.ts';

const schedule={timezone_name:'Asia/Nicosia',quiet_start_minute:1335,quiet_end_minute:405};
const request={operation:'set',...schedule};
const projection={configured:true,...schedule};

test('quiet-hours inputs round trip exact local wall minutes without rollover',()=>{
  for(const [input,minute] of [['00:00',0],['06:45',405],['22:15',1335],['23:59',1439]]){
    assert.equal(trainingPushQuietMinute(input),minute);
    assert.equal(trainingPushQuietTime(minute),input);
  }
  for(const input of ['',null,'7:01','07:1','24:00','00:60','00:00\n'])assert.equal(trainingPushQuietMinute(input),null);
  for(const input of [-1,1440,1.5,'1',NaN,Infinity])assert.equal(trainingPushQuietTime(input),null);
});

test('quiet-hours requests retain exact shape and require explicit unequal schedule',()=>{
  assert.equal(validTrainingPushQuietHoursRequest(request),true);
  assert.equal(validTrainingPushQuietHoursRequest({operation:'read'}),true);
  assert.equal(validTrainingPushQuietHoursRequest({operation:'clear'}),true);
  for(const value of [null,[],{operation:'read',timezone_name:null},{operation:'clear',quiet_end_minute:null},
    {...request,endpoint_hash:'a'.repeat(64)},{...request,quiet_start_minute:405},{...request,quiet_end_minute:1440},
    {...request,timezone_name:'EST'}, {...request,timezone_name:'right/Asia/Nicosia'}]){
    assert.equal(validTrainingPushQuietHoursRequest(value),false);
  }
  assert.equal(validTrainingPushQuietTimezone('UTC'),true);
  assert.equal(validTrainingPushQuietTimezone('Europe/London'),true);
});

test('quiet-hours response cannot replace or widen the exact verified setting',()=>{
  assert.equal(validTrainingPushQuietHours(projection,request),true);
  assert.equal(validTrainingPushQuietHours(projection,{operation:'read'}),true);
  assert.equal(validTrainingPushQuietHours({configured:false},{operation:'read'}),true);
  assert.equal(validTrainingPushQuietHours({configured:false},{operation:'clear'}),true);
  assert.equal(validTrainingPushQuietHours({configured:false},request),false);
  assert.equal(validTrainingPushQuietHours(projection,{operation:'clear'}),false);
  for(const value of [{...projection,timezone_name:'Europe/London'},{...projection,quiet_end_minute:400},
    {...projection,device_id:'unauthorized'},{configured:false,timezone_name:null},null,[]]){
    assert.equal(validTrainingPushQuietHours(value,request),false);
  }
});
