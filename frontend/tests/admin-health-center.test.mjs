import test from 'node:test';
import assert from 'node:assert/strict';
import {probeHealth} from '../src/lib/admin/health-status.ts';

const result=async (status,body)=>{
  const probes=await probeHealth(async()=>({response:new Response(null,{status}),[status===200?'data':'error']:body}),new AbortController().signal);
  return probes.map(row=>row.status);
};

test('a documented readiness failure confirms the API responded while reporting unavailability',async()=>{
  assert.deepEqual(await result(200,{status:'ready'}),['ok','ok']);
  assert.deepEqual(await result(503,{status:'unavailable'}),['ok','unavailable']);
});
test('proxies, denied access, timeouts and malformed responses cannot certify health',async()=>{
  for(const [status,body] of [[401,{}],[403,{}],[200,{status:'live'}],[503,{}],[502,'proxy']])
    assert.deepEqual(await result(status,body),['unknown','unknown']);
  const parent=new AbortController();
  const response=probeHealth(signal=>new Promise((resolve,reject)=>{
    signal.addEventListener('abort',()=>reject(new Error('cancelled')),{once:true});
  }),parent.signal);
  parent.abort();
  assert.ok((await response).every(row=>row.status==='unknown'&&row.ms===null));
});
