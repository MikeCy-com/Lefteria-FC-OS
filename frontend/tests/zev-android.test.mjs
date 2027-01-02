import test from 'node:test';
import assert from 'node:assert/strict';
import {androidVoiceHost} from '../src/lib/admin/zev-android.ts';
import {LocalVoiceSession} from '../src/lib/admin/zev-voice.ts';

function fixture(){
  const sent=[];
  const bridge={postMessage:data=>sent.push(JSON.parse(data))};
  const w={crypto,isSecureContext:true,document:{hidden:false},LefteriaZev:bridge,
    location:{origin:'https://srv1649602.hstgr.cloud:8443',pathname:'/admin'}};
  w.top=w;
  const host=androidVoiceHost(w);
  const reply=(type,fields={},id=sent.at(-1).id)=>bridge.onmessage?.({data:JSON.stringify({id,type,...fields})});
  const probe=async()=>{
    const pack=host.available('el-GR');
    reply('available',{listen:true,speak:true});
    assert.equal(await pack,'available');
  };
  return {w,sent,bridge,host,reply,probe};
}

test('Android voice is restricted to the top-level secure preview overview',()=>{
  const {w,host}=fixture();
  host.dispose();
  for(const change of [{top:{}},{isSecureContext:false},{LefteriaZev:undefined},
    {location:{...w.location,origin:'https://srv1649602.hstgr.cloud'}},
    {location:{...w.location,pathname:'/admin/login'}}]){
    const altered={...w,...change};
    if(!change.top)altered.top=altered;
    assert.equal(androidVoiceHost(altered),null);
  }
});

test('device checks do not start listening and both local capabilities must be available',async()=>{
  const {host,sent,reply}=fixture();
  try{
    const pack=host.available('el-GR');
    assert.deepEqual(sent.map(x=>x.action),['available']);
    reply('available',{listen:true,speak:false});
    assert.equal(await pack,'available');
    assert.equal(host.hasVoice('el-GR'),false);
    assert.throws(()=>host.speak('el-GR','δοκιμή',{}));
    const english=host.available('en-US');
    reply('error',{error:'unavailable'});
    assert.equal(await english,'unavailable');
    assert.equal(await host.install('en-US'),false);
    const stale=host.available('el-GR'),oldId=sent.at(-1).id;
    const current=host.available('el-GR');
    reply('available',{listen:true,speak:true},oldId);
    reply('available',{listen:false,speak:true});
    assert.equal(await stale,'unavailable');
    assert.equal(await current,'unavailable');
    assert.throws(()=>host.listen('el-GR',{}));
  }finally{host.dispose();}
});

test('one Android result enters the assistant once and private text stays off the speech bridge by default',async()=>{
  const {host,sent,reply,probe,bridge}=fixture();
  const commands=[];
  const session=new LocalVoiceSession(host,()=>{},value=>commands.push(value));
  try{
    await probe();
    session.start('el-GR');
    const listen=sent.at(-1);
    assert.equal(listen.action,'listen');assert.equal(listen.lang,'el-GR');
    assert.equal(listen.continuous,false);
    bridge.onmessage({data:'malformed'});
    reply('result',{text:'stale'},crypto.randomUUID());
    reply('listening');
    assert.deepEqual(commands,[]);
    reply('result',{text:'Τι έχω σήμερα;'});
    reply('result',{text:'δεύτερη εντολή'},listen.id);
    assert.deepEqual(commands,['Τι έχω σήμερα;']);
    session.beginTurn();
    session.reply('Ιδιωτική αναφορά','result',false);
    assert.equal(sent.at(-1).action,'speak');
    assert.equal(sent.at(-1).text,'Η απάντηση είναι στην οθόνη.');
    reply('done');
  }finally{session.stop();host.dispose();}
});

test('speech waits for microphone cancellation and a stopped turn ignores late text',async()=>{
  const {host,sent,reply,probe}=fixture();
  const commands=[];
  const session=new LocalVoiceSession(host,()=>{},value=>commands.push(value));
  try{
    await probe();
    session.start('el-GR');
    const mic=sent.at(-1).id;
    session.beginTurn();
    session.reply('Καλημέρα','result',true);
    assert.deepEqual(sent.at(-1),{id:mic,action:'cancel'});
    reply('done');
    assert.equal(sent.at(-1).text,'Καλημέρα');
    session.stop();
    reply('result',{text:'αγνόησε'},mic);
    assert.deepEqual(commands,[]);
    assert.deepEqual(sent.slice(-2).map(item=>item.action),['cancel','stop']);
  }finally{session.stop();host.dispose();}
});

test('continuous Android capture ends native consent between turns and on disposal',async()=>{
  const {host,sent,reply,probe}=fixture();
  const commands=[];
  const session=new LocalVoiceSession(host,()=>{},value=>commands.push(value));
  try{
    await probe();
    session.start('el-GR',true);
    const first=sent.at(-1);
    assert.equal(first.continuous,true);
    reply('error',{error:'no-speech'});
    session.stop();
    const stop=sent.at(-1);
    assert.equal(stop.action,'stop');
    assert.notEqual(stop.id,first.id);
    reply('result',{text:'καθυστερημένη εντολή'},first.id);
    assert.deepEqual(commands,[]);
    host.dispose();
    assert.equal(sent.at(-1).action,'stop');
    assert.notEqual(sent.at(-1).id,stop.id);
  }finally{session.stop();host.dispose();}
});

test('denial, hidden overview and disposal fail closed without restarting the microphone',async()=>{
  const {host,sent,reply,probe,bridge,w}=fixture();
  const states=[],commands=[];
  const session=new LocalVoiceSession(host,state=>states.push(state),value=>commands.push(value));
  try{
    await probe();
    session.start('el-GR');
    reply('error',{error:'denied'});
    assert.equal(states.at(-1).active,false);
    session.start('el-GR');
    w.document.hidden=true;
    reply('result',{text:'κρυφό'});
    assert.deepEqual(commands,[]);assert.equal(states.at(-1).active,false);
    w.document.hidden=false;
    const pending=host.available('en-US');
    host.dispose();
    assert.equal(await pending,'unavailable');
    assert.equal(bridge.onmessage,null);
    assert.equal(sent.filter(x=>x.action==='listen').length,2);
  }finally{session.stop();host.dispose();}
});

test('Android presentation starts only on a validated live native speaking event',async()=>{
  const f=fixture();let started=0;
  try{
    await f.probe();
    const speech=f.host.speak('el-GR','δοκιμή',{start:()=>started++,end(){},error(){}});
    assert.equal(started,0);
    f.reply('speaking');assert.equal(started,1);
    speech.cancel();f.reply('speaking');assert.equal(started,1);
    f.host.speak('el-GR','δοκιμή',{start:()=>started++,end(){},error(){}});
    f.w.document.hidden=true;f.reply('speaking');assert.equal(started,1);
  }finally{f.host.dispose();}
});

test('native voice allows only the pinned overview and Catreen stage routes',()=>{
  const allowed=['/admin','/admin/','/admin/zev','/admin/zev/'];
  const denied=['/admin/zev/settings','/admin/zev/settings/','/administrator','/admin/zev-extra','/admin/zev/child','/admin//zev','/admin/%7Aev','/admin/login','/app'];
  for(const path of [...allowed,...denied]){
    const f=fixture();f.host.dispose();f.w.location.pathname=path;
    const host=androidVoiceHost(f.w);
    assert.equal(!!host,allowed.includes(path),path);host?.dispose();
  }
});
