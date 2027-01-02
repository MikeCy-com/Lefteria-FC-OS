import test from 'node:test';
import assert from 'node:assert/strict';
import {PcmCapture,speechChunks} from '../src/lib/admin/zev-audio.ts';
import {inputMode,privatePrompt} from '../src/lib/admin/zev-chat-input.ts';

test('capture keeps a fixed 640 KB buffer across microphone rates and matches whole-clip PCM',()=>{
  for(const hz of [16000,44100,48000,192000]){
    const capture=new PcmCapture(hz);
    assert.equal(capture.byteLength,640000);
    const input=Float32Array.from({length:Math.floor(hz*.7)},(_,i)=>Math.sin(i*.07)*.3);
    for(let i=0;i<input.length;i+=2048)assert.equal(capture.append(input.subarray(i,i+2048)),true);
    const pcm=Buffer.from(capture.base64(0),'base64');
    assert.equal(pcm.length,Math.floor(input.length*16000/hz)*2);
    let start=0;
    for(let i=0;i<pcm.length/2;i++){
      const end=Math.floor((i+1)*hz/16000);
      let sum=0;for(let j=start;j<end;j++)sum+=input[j];
      assert.equal(pcm.readInt16LE(i*2),Math.round(sum*32768/(end-start)));start=end;
    }
    capture.clear();assert.equal(capture.base64(0),'');assert.equal(capture.sourceLength,0);
  }
});

test('capture cannot exceed 20 seconds and wake samples use the same normalized waveform',()=>{
  const capture=new PcmCapture(48000);
  assert.equal(capture.append(new Float32Array(48000*20).fill(.25)),true);
  assert.equal(capture.append(new Float32Array(1)),false);
  assert.equal(capture.base64(0).length,4*Math.ceil(640000/3));
  const wake=capture.floats(48000*19);
  assert.equal(wake.length,16000);assert.ok(wake.every(sample=>sample===.25));
  for(const hz of [8000,NaN,Infinity,192001])assert.throws(()=>new PcmCapture(hz));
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
