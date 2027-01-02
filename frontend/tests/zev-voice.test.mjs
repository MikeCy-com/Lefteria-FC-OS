import test from 'node:test';
import assert from 'node:assert/strict';
import {browserVoiceHost,isWakeWord,LocalVoiceSession,spokenResponse,stopVoicePhrase} from '../src/lib/admin/zev-voice.ts';

function fixture(){
  const capture=[],speech=[],commands=[],states=[];
  const host={available:async()=> 'available',install:async()=>true,hasVoice:()=>true,
    listen:(lang,callbacks)=>{const entry={lang,callbacks,cancelled:0};capture.push(entry);return {cancel:()=>entry.cancelled++};},
    speak:(lang,text,callbacks)=>{const entry={lang,text,callbacks,cancelled:0};speech.push(entry);return {cancel:()=>entry.cancelled++};}};
  const session=new LocalVoiceSession(host,s=>states.push(s),text=>commands.push(text));
  return {host,session,capture,speech,commands,states};
}
test('Catreen uses the selected Greek voice and live profile greeting while retaining Zev wake alias',()=>{
  for(const name of ['Catreen','Κατρίν','Κατρήν','Zev','Ζεβ'])assert.equal(isWakeWord(name),true);
  assert.equal(isWakeWord('Catreen do something'),false);
  const f=fixture();f.host.hasVoice=lang=>lang==='el-GR';
  f.session.start('el-GR',true,{greetingName:'Μαλίν',assistantName:'Catreen'});
  f.capture[0].callbacks.result('Κατρίν');f.capture[0].callbacks.end();
  assert.equal(f.speech[0].lang,'el-GR');assert.match(f.speech[0].text,/Γεια σου Μαλίν.*Catreen/u);
  assert.deepEqual(f.commands,[]);f.session.stop();
});
test('local recognition and synthesis are required; never fall back to a remote voice',async()=>{
  let recognized,options,utterance;
  class LocalRecognition {
    processLocally=false;start(){recognized=this;}abort(){}
    static async available(value){options=value;return 'available';}
    static async install(value){options=value;return true;}
  }
  class Utterance{constructor(text){this.text=text;}}
  const remote={lang:'el-GR',localService:false},local={lang:'el-GR',localService:true};
  const w={isSecureContext:true,SpeechRecognition:LocalRecognition,SpeechSynthesisUtterance:Utterance,
    speechSynthesis:{getVoices:()=>[remote,local],speak:u=>utterance=u,cancel(){}}};
  const host=browserVoiceHost(w);assert.ok(host);
  assert.equal(await host.available('el-GR'),'available');
  assert.equal(options.processLocally,true);assert.equal(options.quality,'dictation');
  host.listen('el-GR',{result(){},end(){},error(){}});
  assert.equal(recognized.processLocally,true);assert.equal(recognized.continuous,false);assert.equal(recognized.interimResults,false);
  host.speak('el-GR','δοκιμή',{end(){},error(){}});
  assert.equal(utterance.voice,local);
  w.speechSynthesis.getVoices=()=>[remote];
  assert.equal(host.hasVoice('el-GR'),false);assert.throws(()=>host.speak('el-GR','δοκιμή',{}));
  assert.equal(browserVoiceHost({...w,isSecureContext:false}),null);
  class RemoteRecognition{static available=async()=> 'available';static install=async()=>true;}
  assert.equal(browserVoiceHost({...w,SpeechRecognition:RemoteRecognition}),null);
});
test('on-device wake requires local English, waits for disconnect and honors stop while armed',t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const {host,capture,speech,commands,states}=fixture();
  let stopped=0;
  const session=new LocalVoiceSession(host,state=>states.push(state),text=>commands.push(text),()=>stopped++);
  host.hasVoice=lang=>lang==='el-GR';
  session.start('el-GR',true,{greetingName:''});
  assert.equal(states.at(-1).phase,'error');assert.equal(capture.length,0);
  host.hasVoice=()=>true;
  session.start('el-GR',true,{greetingName:''});
  capture[0].callbacks.result('Ζεβ');assert.equal(speech.length,0);
  capture[0].callbacks.result('other speech');capture[0].callbacks.end();
  assert.equal(speech[0].lang,'en-US');
  session.setBlocked(true);speech[0].callbacks.end();session.setBlocked(false);
  t.mock.timers.tick(300);
  capture[1].callbacks.result('other speech');capture[1].callbacks.end();
  t.mock.timers.tick(300);
  capture[2].callbacks.result('Σταμάτα!');
  assert.equal(stopped,1);assert.deepEqual(commands,[]);assert.equal(states.at(-1).active,false);
});
test('hands-free turn dispatches one final transcript only after the mic disconnects',async()=>{
  const {session,capture,speech,commands,states}=fixture();
  try{
    session.start('el-GR');assert.equal(states.at(-1).phase,'listening');
    capture[0].callbacks.result('  Ποιοι χρωστούν αυτόν τον μήνα; ');
    capture[0].callbacks.result('duplicate');
    assert.equal(capture[0].cancelled,1);assert.deepEqual(commands,[]);
    capture[0].callbacks.end();
    assert.deepEqual(commands,['Ποιοι χρωστούν αυτόν τον μήνα;']);
    session.beginTurn();session.setBlocked(true);
    session.reply('Ιδιωτική αναφορά στην οθόνη.','review',false);
    assert.equal(states.at(-1).phase,'speaking');assert.equal(speech.length,1);
    speech[0].callbacks.end();assert.equal(states.at(-1).phase,'review');
    await new Promise(resolve=>setTimeout(resolve,350));assert.equal(capture.length,1);
    session.setBlocked(false);await new Promise(resolve=>setTimeout(resolve,350));
    assert.equal(capture.length,2);
  }finally{session.stop();}
});
test('manual stop and denial cleanup discard stale callbacks and do not send a command',()=>{
  const {session,capture,speech,commands}=fixture();
  session.start('en-US');capture[0].callbacks.result('financial report');
  session.stop();capture[0].callbacks.end();capture[0].callbacks.result('late result');
  assert.deepEqual(commands,[]);assert.equal(speech.length,0);
  session.start('en-US');capture[1].callbacks.result('stop listening');
  assert.deepEqual(commands,[]);assert.equal(capture[1].cancelled,1);
  capture[1].callbacks.end();session.stop();
});
test('speech is short by default and actual answers use only a verified local voice',()=>{
  const host={hasVoice:lang=>lang==='en-US'};
  assert.equal(spokenResponse('Ιδιωτικό αποτέλεσμα','result','en-US',true,host).text,'The answer is on the screen.');
  assert.equal(spokenResponse('Private result','result','en-US',false,host).text,'The answer is on the screen.');
  assert.equal(spokenResponse('Verified total','result','en-US',true,host).text,'Verified total');
  assert.equal(spokenResponse('x'.repeat(1000),'result','en-US',true,host).text.length,800);
  assert.ok(stopVoicePhrase('Σταμάτα!'));assert.ok(stopVoicePhrase('stop voice'));
  assert.equal(stopVoicePhrase('stop payment'),false);
});

test('typed input pauses recognition and waits for disconnect before speaking',()=>{
  const {session,capture,speech,commands,states}=fixture();
  try{
    session.start('en-US');
    session.beginTurn();session.setBlocked(true);
    session.reply('Verified result','result',true);
    assert.equal(capture[0].cancelled,1);assert.equal(speech.length,0);
    capture[0].callbacks.result('late microphone text');
    capture[0].callbacks.end();
    assert.deepEqual(commands,[]);assert.equal(speech.length,1);
    assert.equal(speech[0].text,'Verified result');
    assert.equal(states.at(-1).phase,'speaking');
    session.stop();speech[0].callbacks.end();
    assert.equal(states.at(-1).active,false);
  }finally{session.stop();}
});

test('continuous foreground mode survives silence and reads a Greek result before listening again',t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const {session,capture,speech,commands,states}=fixture();
  try{
    session.start('el-GR',true);
    for(let i=0;i<4;i++){
      capture[i].callbacks.end();
      capture[i].callbacks.result('stale');
      t.mock.timers.tick(300);
    }
    t.mock.timers.tick(300001);
    assert.equal(states.at(-1).active,true);
    assert.equal(capture.length,5);
    capture[4].callbacks.result('Τι έχω σήμερα;');
    capture[4].callbacks.end();
    assert.deepEqual(commands,['Τι έχω σήμερα;']);
    session.reply('Προπόνηση στις έξι.','result',true);
    assert.equal(speech[0].text,'Προπόνηση στις έξι.');
    t.mock.timers.tick(1000);
    assert.equal(capture.length,5);
    speech[0].callbacks.end();
    t.mock.timers.tick(300);
    assert.equal(capture.length,6);
    capture[5].callbacks.result('Σταμάτα!');
    t.mock.timers.tick(1000);
    assert.equal(states.at(-1).active,false);
    assert.equal(capture.length,6);
  }finally{session.stop();}
});

test('short session still stops after five minutes',t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const {session,capture,states}=fixture();
  session.start('el-GR');
  t.mock.timers.tick(300000);
  assert.equal(states.at(-1).active,false);
  assert.equal(capture[0].cancelled,1);
});

test('speech tells the user when a long screen answer continues beyond the spoken excerpt',()=>{
  for(const [text,lang,ending] of [
    [('A sentence with useful details. ').repeat(40),'en-US','The rest is on the screen.'],
    [('Μία πρόταση με χρήσιμες λεπτομέρειες. ').repeat(40),'el-GR','Η συνέχεια βρίσκεται στην οθόνη.']
  ]){
    const reply=spokenResponse(text,'result',lang,true,{hasVoice:()=>true});
    assert.ok(reply.text.length<=800);assert.ok(reply.text.endsWith(ending));
  }
});

test('complete long voice transcript reaches only the caller and over 2000 UTF-16 is rejected',()=>{
  for(const size of [501,2000,2001]){
    const f=fixture();f.session.start('en-US');
    f.capture[0].callbacks.result('x'.repeat(size));f.capture[0].callbacks.end();
    assert.deepEqual(f.commands,size<=2000?['x'.repeat(size)]:[]);
    f.session.stop();
  }
});

test('speech presentation waits for observed playback and rejects cancelled callbacks',()=>{
  const f=fixture(),playback=[];
  const session=new LocalVoiceSession(f.host,()=>{},()=>{},undefined,value=>playback.push(value));
  session.start('en-US');
  session.beginTurn();session.reply('Verified answer','result',true);
  f.capture[0].callbacks.end();
  assert.equal(playback.includes(true),false,'Scheduling synthesis must not claim audible playback');
  const speech=f.speech[0];speech.callbacks.start();
  assert.equal(playback.at(-1),true);
  speech.callbacks.end();assert.equal(playback.at(-1),false);
  session.stop();
  const count=playback.length;
  speech.callbacks.start();speech.callbacks.end();
  assert.equal(playback.length,count,'Retired speech events must not animate the current character');
});

test('local synthesis forwards the browser start event without inventing jaw movement',()=>{
  let utterance,started=0,ended=0;
  class Recognition{processLocally=false;static available=async()=> 'available';static install=async()=>true;}
  class Utterance{constructor(text){this.text=text;}}
  const host=browserVoiceHost({isSecureContext:true,SpeechRecognition:Recognition,SpeechSynthesisUtterance:Utterance,
    speechSynthesis:{getVoices:()=>[{lang:'en-US',localService:true}],speak:value=>utterance=value,cancel(){}}});
  host.speak('en-US','Hello',{start:()=>started++,end:()=>ended++,error(){}});
  assert.equal(started,0);utterance.onstart();assert.equal(started,1);
  utterance.onend();assert.equal(ended,1);
});
