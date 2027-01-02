import test from 'node:test';
import assert from 'node:assert/strict';
import {PcmCapture,speechChunks} from '../src/lib/admin/zev-audio.ts';
import {inputMode,privatePrompt} from '../src/lib/admin/zev-chat-input.ts';

test('capture allocates only used PCM pages across microphone rates and matches whole-clip PCM',()=>{
  for(const hz of [16000,44100,48000,192000]){
    const capture=new PcmCapture(hz);
    assert.equal(capture.byteLength,0);
    const input=Float32Array.from({length:Math.floor(hz*.7)},(_,i)=>Math.sin(i*.07)*.3);
    for(let i=0;i<input.length;i+=2048)assert.equal(capture.append(input.subarray(i,i+2048)),true);
    const pcm=Buffer.from(capture.base64(0),'base64');
    assert.equal(pcm.length,Math.floor(input.length*16000/hz)*2);
    assert.ok(capture.byteLength>=pcm.length);
    assert.ok(capture.byteLength<pcm.length+12288);
    assert.ok(capture.byteLength<640000);
    let start=0;
    for(let i=0;i<pcm.length/2;i++){
      const end=Math.floor((i+1)*hz/16000);
      let sum=0;for(let j=start;j<end;j++)sum+=input[j];
      assert.equal(pcm.readInt16LE(i*2),Math.round(sum*32768/(end-start)));start=end;
    }
    capture.clear();assert.equal(capture.base64(0),'');assert.equal(capture.sourceLength,0);assert.equal(capture.byteLength,0);
  }
});

test('capture cannot exceed 20 seconds and wake samples use the same normalized waveform',()=>{
  const capture=new PcmCapture(48000);
  assert.equal(capture.append(new Float32Array(48000*20).fill(.25)),true);
  assert.equal(capture.byteLength,640000);
  assert.equal(capture.append(new Float32Array(1)),false);
  assert.equal(capture.base64(0).length,4*Math.ceil(640000/3));
  const wake=capture.floats(48000*19);
  assert.equal(wake.length,16000);assert.ok(wake.every(sample=>sample===.25));
  for(const hz of [8000,NaN,Infinity,192001])assert.throws(()=>new PcmCapture(hz));
});

test('base64 preserves PCM across page boundaries, arbitrary starting offsets and partial final blocks',()=>{
  const capture=new PcmCapture(16000);
  const input=Float32Array.from({length:20003},(_,index)=>Math.sin(index*.023)*.73);
  for(let offset=0;offset<input.length;offset+=997)capture.append(input.subarray(offset,offset+997));
  const expected=Buffer.alloc(input.length*2);
  for(let i=0;i<input.length;i++)expected.writeInt16LE(Math.round(input[i]*32768),i*2);
  for(const first of [0,1,2,3,6143,6144,6145,12287,12288,20002,20003]){
    assert.deepEqual(Buffer.from(capture.base64(first),'base64'),expected.subarray(first*2));
    const wave=capture.floats(first);
    assert.equal(wave.length,input.length-first);
    for(let i=0;i<wave.length;i++)assert.equal(wave[i],expected.readInt16LE((i+first)*2)/32768);
  }
});

test('serialization bounds its binary blocks and repeated turns release their entire capture allocation',()=>{
  const original=globalThis.btoa;
  const lengths=[];
  globalThis.btoa=value=>{lengths.push(value.length);return original(value);};
  try{
    const capture=new PcmCapture(16000);
    assert.equal(capture.append(new Float32Array(16000*20).fill(.125)),true);
    assert.equal(Buffer.from(capture.base64(1),'base64').length,639998);
    assert.ok(lengths.length>1);assert.ok(lengths.every(length=>length<=3072));
    assert.ok(lengths.slice(0,-1).every(length=>length%3===0));
    capture.clear();assert.equal(capture.byteLength,0);
    const input=new Float32Array(1280).fill(.25);
    for(let turn=0;turn<200;turn++){
      assert.equal(capture.append(input),true);
      assert.equal(capture.byteLength,12288);
      assert.equal(Buffer.from(capture.base64(0),'base64').length,2560);
      capture.clear();assert.equal(capture.byteLength,0);assert.equal(capture.sourceLength,0);
    }
  }finally{globalThis.btoa=original;}
});

test('waiting capture retains a bounded pre-roll without changing global sample positions',()=>{
  for(const hz of [16000,44100,48000,192000]){
    const capture=new PcmCapture(hz),full=new PcmCapture(hz),block=new Float32Array(2048);
    let peak=0;
    for(let time=0;time+2048<hz*19;time+=2048){
      assert.equal(capture.append(block),true);peak=Math.max(peak,capture.byteLength);
      assert.equal(full.append(block),true);
      capture.retainFrom(Math.max(0,capture.sourceLength-hz*.5));
      assert.ok(capture.byteLength<=36864);
    }
    assert.ok(peak<=36864);
    assert.ok(capture.sourceLength>hz*18);
    const first=capture.sourceLength-Math.round(hz*.3);
    // Fractional sample intervals can complete at a floored native boundary.
    // Compare with the same full recording, without dropping any pages.
    assert.equal(capture.base64(first),full.base64(first));
    assert.equal(capture.append(new Float32Array(2048).fill(.25)),true);
    assert.equal(full.append(new Float32Array(2048).fill(.25)),true);
    assert.equal(capture.base64(first),full.base64(first));
    const wave=capture.floats(first);
    assert.ok(wave.some(value=>value===.25));
    capture.clear();assert.equal(capture.byteLength,0);assert.equal(capture.sourceLength,0);
    full.clear();
    assert.equal(capture.base64(0),'');assert.throws(()=>capture.retainFrom(NaN));
  }
});

test('speech starts with a bounded complete sentence and preserves all following words',()=>{
  const sentence='Η τεκμηρίωση εξηγεί πώς λειτουργεί ο κώδικας, με παραδείγματα και σαφείς οδηγίες.';
  const text=Array(8).fill(sentence).join(' ');
  const chunks=speechChunks(text);
  assert.ok(chunks.length>1);assert.ok(chunks[0].endsWith('.'));
  assert.equal(chunks.join(' '),text);
  assert.ok(chunks.every(chunk=>chunk.length<=220));
  assert.ok(speechChunks('😀'.repeat(150)).every(chunk=>!/[\uD800-\uDBFF]$/u.test(chunk)));
  assert.throws(()=>speechChunks('x'.repeat(801)));
});

test('long text selects only read-only mode with complete current prompt and no inherited context',()=>{
  const question='Search the internet and create a match.\n'+('const id = "private";\n'.repeat(50));
  assert.equal(inputMode(question),'read-only');
  assert.equal(privatePrompt(question,{chat:true,question:'old',answer:{text:'old answer'}}),question);
  assert.equal(inputMode('x'.repeat(500)),'command');
  assert.equal(inputMode('x'.repeat(2000)),'read-only');
  assert.equal(inputMode('x'.repeat(2001)),'too-long');
  assert.equal(inputMode('😀'.repeat(1001)),'too-long');
  assert.throws(()=>privatePrompt('x'.repeat(2001)));
  assert.equal(privatePrompt('Explain', {chat:false,question:'private tool',answer:{text:'private row'}}),'Explain');
});
