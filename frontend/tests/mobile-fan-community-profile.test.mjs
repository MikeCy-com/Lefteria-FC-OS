import assert from 'node:assert/strict';
import test from 'node:test';
import {readPrivateFanCover, readFanCommunityProfile} from '../src/lib/mobile/fan-community-profile.ts';

const jpeg=Uint8Array.of(255,216,255,217);
const headers={'content-type':'image/jpeg'};

test('private covers accept bounded JPEG bytes and reject corrupt, wrong or oversized input', async()=>{
  const cover=await readPrivateFanCover(new Response(jpeg,{headers}));
  assert.equal(cover.type,'image/jpeg');
  assert.equal(cover.size,jpeg.length);
  for (const response of [
    new Response(jpeg,{headers:{'content-type':'text/html'}}),
    new Response(jpeg,{headers:{...headers,'content-length':String(1024*1024+1)}}),
    new Response(Uint8Array.of(0,0,0,0),{headers}),
    new Response(Uint8Array.of(255,216,255),{headers}),
    new Response(new Uint8Array(1024*1024+1),{headers})
  ]) await assert.rejects(()=>readPrivateFanCover(response));
});

test('fan owner profile keeps the server revision and rejects invalid identities',()=>{
  const owner={handle:null,display_name:'Φίλαθλος',bio:'',city:'',revision:0,has_cover:false,can_use_cover:false};
  assert.deepEqual(readFanCommunityProfile(owner),owner);
  for(const update of [{handle:'x/y'},{revision:-1},{has_cover:'true'},{bio:'a'.repeat(241)},{display_name:''}])
    assert.throws(()=>readFanCommunityProfile({...owner,...update}));
});
