import test from 'node:test';
import assert from 'node:assert/strict';
import {setImmediate as flush} from 'node:timers/promises';
import {privateVoiceHost} from '../src/lib/admin/zev-private-voice.ts';
import {LocalVoiceSession} from '../src/lib/admin/zev-voice.ts';

function fixture(){
  const track={stopped:false,stop(){this.stopped=true;}};
  const device={getTracks:()=>[track],getAudioTracks:()=>[track]};
  const calls=[],events=[],commands=[],states=[];
  const processor={connect(){},disconnect(){}};
  const player={connect(){},disconnect(){},start(){events.push('play');},stop(){events.push('stop');}};
  class AudioContext {
    sampleRate=48000;
    async resume(){}
    async close(){events.push('close');}
    createMediaStreamSource(){return {connect(){},disconnect(){}};}
    createScriptProcessor(){return processor;}
    async decodeAudioData(){return {duration:1};}
    createBufferSource(){return player;}
  }
  const media={async getUserMedia(){events.push('permission');return device;}};
  const w=Object.assign(new EventTarget(),{isSecureContext:true,document:new EventTarget(),
    navigator:{mediaDevices:media},AudioContext});
  w.top=w;
  const api={async respond(op){
    return op==='transcribe'?{text:' Γεια σου ' }:{audio:btoa('RIFF0000WAVE')};
  }};
  const call=async(op,payload,signal)=>{
    calls.push({op,payload,signal,micOff:track.stopped});
    return api.respond(op);
  };
  const host=privateVoiceHost(w,call);
  const session=new LocalVoiceSession(host,state=>states.push(state),text=>commands.push(text));
  function feed(level,n){
    const data=new Float32Array(2048).fill(level);
    for(let i=0;i<n;i++)processor.onaudioprocess?.({inputBuffer:{getChannelData:()=>data}});
  }
  return {w,session,track,calls,events,commands,states,media,device,processor,player,feed,api,call,host};
}

test('private voice requires secure foreground and explicit start, with no recognition API',async()=>{
  const {w,call,events,host}=fixture();
  w.isSecureContext=false;assert.equal(privateVoiceHost(w,call),null);
  w.isSecureContext=true;w.top={};assert.equal(privateVoiceHost(w,call),null);
  w.document.hidden=true;
  assert.throws(()=>host.listen('el-GR',{}));
  assert.equal(await host.available('el-GR'),'available');
  assert.deepEqual(events,[]);
});

test('mono PCM16 LE speech followed by silence closes mic before a single request and WAV reply',async t=>{
  const f=fixture();t.after(()=>f.session.stop());
  f.session.start('el-GR',true);await flush();
  f.feed(.25,5);f.feed(0,20);await flush();
  assert.equal(f.calls.length,1);
  const {op,payload,micOff}=f.calls[0];
  assert.equal(op,'transcribe');assert.equal(micOff,true);assert.equal(payload.language,'el-GR');
  const bytes=Buffer.from(payload.audio,'base64');
  assert.equal(bytes.length,Math.floor(25*2048/3)*2);assert.equal(bytes.readInt16LE(0),8192);
  assert.deepEqual(f.commands,['Γεια σου']);
  f.session.reply('Καλημέρα','result',true);await flush();
  assert.deepEqual(f.calls[1].payload,{language:'el-GR',text:'Καλημέρα'});
  assert.deepEqual(f.events,['permission','play']);assert.equal(f.processor.onaudioprocess,null);
  f.player.onended();await new Promise(resolve=>setTimeout(resolve,350));
  assert.deepEqual(f.events,['permission','play','stop','permission']);
});

test('cancel while permission is pending releases late mic and never submits audio',async()=>{
  const f=fixture();const pending=Promise.withResolvers();
  f.media.getUserMedia=()=>pending.promise;
  f.session.start('el-GR',true);f.session.stop();pending.resolve(f.device);await flush();
  assert.equal(f.track.stopped,true);assert.equal(f.calls.length,0);assert.deepEqual(f.events,['close']);
});

test('foreground exit aborts transcription and discards late text',async t=>{
  const f=fixture();t.after(()=>f.session.stop());
  const pending=Promise.withResolvers();f.api.respond=()=>pending.promise;
  f.session.start('el-GR',true);await flush();f.feed(-.25,4);f.feed(0,20);
  f.w.document.hidden=true;f.w.document.dispatchEvent(new Event('visibilitychange'));
  assert.equal(f.calls[0].signal.aborted,true);
  pending.resolve({text:'stale'});await flush();
  assert.deepEqual(f.commands,[]);assert.equal(f.events.at(-1),'close');
});

test('silence and an overlong unfinished command never upload audio',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  for(const level of [0,.5]){
    const f=fixture();t.after(()=>f.session.stop());
    f.session.start('en-US',true);await flush();f.feed(level,6);t.mock.timers.tick(20000);
    assert.equal(f.track.stopped,true);assert.equal(f.calls.length,0);
    if(level)assert.equal(f.states.at(-1).phase,'error');
    f.session.stop();
  }
});

test('permission denial and invalid WAV stop the session instead of silently resuming',async t=>{
  const f=fixture();t.after(()=>f.session.stop());
  f.media.getUserMedia=async()=>{throw Error('denied');};
  f.session.start('el-GR',true);await flush();assert.equal(f.states.at(-1).phase,'error');
  f.media.getUserMedia=async()=>f.device;f.session.start('el-GR',true);await flush();
  f.feed(.1,5);f.feed(0,20);await flush();f.api.respond=async()=>({audio:'YQ=='});
  f.session.reply('hello','result',true);await flush();
  assert.equal(f.states.at(-1).phase,'error');assert.ok(!f.events.includes('play'));
});

test('preview APK requires a matching native consent message and tears down on native interruption',async t=>{
  const f=fixture(),messages=[],states=[];
  f.w.LefteriaZev={};assert.equal(privateVoiceHost(f.w,f.call),null);
  f.w.crypto=crypto;
  const bridge=f.w.LefteriaZevPrivate={postMessage:value=>messages.push(value)};
  const session=new LocalVoiceSession(privateVoiceHost(f.w,f.call),state=>states.push(state),()=>{});
  t.after(()=>session.stop());
  session.start('el-GR',true);await flush();
  assert.equal(messages.length,1);assert.deepEqual(f.events,[]);
  bridge.onmessage({data:'stale'});await flush();assert.deepEqual(f.events,[]);
  bridge.onmessage({data:messages[0]});await flush();assert.deepEqual(f.events,['permission']);
  bridge.onmessage({data:'stop:'+messages[0]});await flush();
  assert.equal(f.track.stopped,true);assert.equal(states.at(-1).active,false);
  assert.equal(messages[1],'stop');assert.equal(bridge.onmessage,null);
});

test('stopping while native consent is pending ignores a late permission result',async()=>{
  const f=fixture(),messages=[];
  f.w.crypto=crypto;
  const bridge=f.w.LefteriaZevPrivate={postMessage:value=>messages.push(value)};
  const session=new LocalVoiceSession(privateVoiceHost(f.w,f.call),()=>{},()=>{});
  session.start('el-GR',true);
  const receive=bridge.onmessage;
  session.stop();
  receive({data:messages[0]});await flush();
  assert.deepEqual(f.events,['close']);assert.equal(f.calls.length,0);
});
