import test from 'node:test';
import assert from 'node:assert/strict';
import {setImmediate as flush} from 'node:timers/promises';
import {catreenBuildLimit,catreenStateMessage,createCatreenRenderer,parseCatreenManifest,readCatreenManifest} from '../src/lib/admin/catreen-runtime.ts';
import {playbackJaw,sampleVisemeTimeline,validateVisemeTimeline} from '../src/lib/admin/catreen-speech.ts';

const id='a'.repeat(64),prefix='/catreen/Build/'+id+'/Catreen.';
const manifest={version:1,buildId:id,loaderUrl:prefix+'loader.js',dataUrl:prefix+'data',frameworkUrl:prefix+'framework.js',
  codeUrl:prefix+'wasm',loaderIntegrity:'sha384-'+'A'.repeat(64),totalBytes:100};
test('only an immutable same-origin reviewed Unity build is accepted',()=>{
  assert.deepEqual(parseCatreenManifest(manifest),manifest);
  for(const changed of [{version:2},{buildId:'../escape'},{loaderUrl:'https://remote.test/code.js'},
    {dataUrl:prefix+'data?leak=1'},{codeUrl:prefix+'../code.wasm'},{frameworkUrl:prefix+'framework.js#x'},
    {loaderIntegrity:''},{totalBytes:catreenBuildLimit+1},{totalBytes:1.5},{extra:'private'}])
    assert.equal(parseCatreenManifest({...manifest,...changed}),null);
});
test('manifest body is bounded by bytes even when response length is absent',async()=>{
  let options;
  const parsed=await readCatreenManifest(async(path,value)=>{options={path,...value};return Response.json(manifest);},new AbortController().signal);
  assert.equal(parsed.buildId,id);assert.equal(options.path,'/catreen/manifest.json');
  assert.equal(options.credentials,'same-origin');assert.equal(options.redirect,'error');
  for(const response of [new Response('x'.repeat(8193)),new Response('{}',{headers:{'Content-Length':'9000'}}),
    new Response('{}',{status:404}),new Response(new Uint8Array([0xff]))])
    await assert.rejects(readCatreenManifest(async()=>response,new AbortController().signal));
});
test('avatar state is a closed non-secret projection and hidden playback is zeroed',()=>{
  const wire=JSON.parse(catreenStateMessage({phase:'speaking',visible:true,reducedMotion:false,speaking:true,jaw:4,
    visemeA:.2,visemeE:.4,visemeI:.6,visemeO:.8,visemeU:1,text:'private answer',token:'secret'},8));
  assert.deepEqual(wire,{version:1,sequence:8,phase:'speaking',visible:true,reducedMotion:false,speaking:true,jaw:1,
    visemeA:.2,visemeE:.4,visemeI:.6,visemeO:.8,visemeU:1});
  assert.deepEqual(JSON.parse(catreenStateMessage({...wire,visible:false},9)),{...wire,sequence:9,visible:false,speaking:false,jaw:0,
    visemeA:0,visemeE:0,visemeI:0,visemeO:0,visemeU:0});
  // A late playback callback cannot emit an invalid Unity protocol packet
  // after the session has already moved to another phase.
  assert.deepEqual(JSON.parse(catreenStateMessage({...wire,phase:'processing'},10)),{...wire,sequence:10,phase:'processing',speaking:false,jaw:0,
    visemeA:0,visemeE:0,visemeI:0,visemeO:0,visemeU:0});
  const malformed=JSON.parse(catreenStateMessage({...wire,visemeA:NaN,visemeE:-2,visemeI:4},11));
  assert.deepEqual([malformed.visemeA,malformed.visemeE,malformed.visemeI],[0,0,1]);
});
function fixture(factory){
  const messages=[],statuses=[];let loads=0,quits=0;
  const instance={SendMessage:(...args)=>messages.push(args),Quit:async()=>{quits++;}};
  const w={devicePixelRatio:3,fetch:async()=>Response.json(manifest),document:{
    createElement:()=>({remove(){}}),head:{append(script){loads++;w.createUnityInstance=factory??(async()=>instance);queueMicrotask(()=>script.onload?.());}}
  }};
  const renderer=createCatreenRenderer(w,{},value=>statuses.push(value));
  return {w,renderer,messages,statuses,instance,get loads(){return loads;},get quits(){return quits;}};
}
test('one renderer survives state updates, enters once, and releases on disposal',async()=>{
  const f=fixture();
  f.renderer.setState({phase:'idle',visible:true,reducedMotion:false,speaking:false,jaw:0});
  await Promise.all([f.renderer.load(),f.renderer.load()]);
  assert.equal(f.loads,1);assert.deepEqual(f.statuses,['loading','ready']);
  f.renderer.setState({phase:'speaking',visible:true,reducedMotion:false,speaking:true,jaw:.3});
  f.renderer.setState({phase:'idle',visible:false,reducedMotion:true,speaking:false,jaw:0});
  assert.equal(f.messages.filter(row=>row[1]==='Enter').length,1);
  await f.renderer.dispose();assert.equal(f.quits,1);
  await f.renderer.load();assert.equal(f.loads,1);
});
test('logout while Unity initializes quits the late instance and never enters',async()=>{
  let complete;
  const f=fixture(()=>new Promise(resolve=>{complete=resolve;}));
  const pending=f.renderer.load();await flush();assert.equal(typeof complete,'function');
  await f.renderer.dispose();complete(f.instance);await pending;
  assert.equal(f.quits,1);assert.equal(f.messages.length,0);assert.deepEqual(f.statuses,['loading']);
});
test('unload and Retry cannot overlap an initializing or retiring Unity heap',async()=>{
  let complete,finishQuit,creates=0;
  const f=fixture(()=>{creates++;return new Promise(resolve=>{complete=resolve;});});
  const pending=f.renderer.load();await flush();
  await f.renderer.unload();await f.renderer.load();assert.equal(creates,1);assert.equal(f.loads,1);
  const late={SendMessage(){},Quit:()=>new Promise(resolve=>{finishQuit=resolve;})};
  complete(late);await flush();await f.renderer.load();assert.equal(creates,1);
  finishQuit();await pending;await flush();
  const next=f.renderer.load();await flush();assert.equal(creates,2);complete(f.instance);await next;
  await f.renderer.dispose();
});
test('a new authenticated renderer waits for the old session heap to finish initialization and Quit',async()=>{
  let complete,finishQuit,creates=0;
  const f=fixture(()=>{creates++;return new Promise(resolve=>{complete=resolve;});});
  const old=f.renderer.load();await flush();await f.renderer.dispose();
  const fresh=createCatreenRenderer(f.w,{},()=>{}),next=fresh.load();await flush();
  assert.equal(creates,1);assert.equal(f.loads,1);
  complete({SendMessage(){},Quit:()=>new Promise(resolve=>{finishQuit=resolve;})});await flush();
  assert.equal(creates,1,'New account initialized while old account was still quitting');
  finishQuit();await old;await flush();assert.equal(creates,2);
  complete(f.instance);await next;await fresh.dispose();
});
test('a rejected Quit blocks new heaps across session owners until a page reload',async()=>{
  const f=fixture(async()=>({SendMessage(){},Quit:async()=>{throw Error('Termination not confirmed');}}));
  await f.renderer.load();await f.renderer.unload();
  assert.equal(f.statuses.at(-1),'reload-required');await f.renderer.load();assert.equal(f.loads,1);
  await f.renderer.dispose();const statuses=[];
  const next=createCatreenRenderer(f.w,{},value=>statuses.push(value));await next.load();
  assert.deepEqual(statuses,['loading','reload-required']);assert.equal(f.loads,1);await next.dispose();
});
test('missing build is explicit and does not create a loader',async()=>{
  let loads=0;const statuses=[];
  const renderer=createCatreenRenderer({fetch:async()=>new Response('',{status:404}),document:{head:{append(){loads++;}}}}, {},value=>statuses.push(value));
  await renderer.load();assert.deepEqual(statuses,['loading','unavailable']);assert.equal(loads,0);
  await renderer.dispose();
});
test('mouth opening follows current PCM energy, stays zero outside playback, and stores no samples',()=>{
  const samples=new Float32Array(4096);samples.fill(.1,1024,2048);
  const buffer={sampleRate:1024,length:samples.length,numberOfChannels:1,getChannelData:()=>samples};
  assert.equal(playbackJaw(buffer,0),0);assert.ok(Math.abs(playbackJaw(buffer,1)-.5)<.001);
  assert.equal(playbackJaw(buffer,2),0);assert.equal(playbackJaw(buffer,-1),0);assert.equal(playbackJaw(buffer,4),0);
  assert.equal(playbackJaw(buffer,NaN),0);
});

test('provider-timed viseme frames are validated and sampled at actual playback time',()=>{
  const raw=[{timeMs:0,a:0,e:0,i:0,o:0,u:0},{timeMs:100,a:1,e:0,i:0,o:0,u:0},
    {timeMs:200,a:0,e:1,i:0,o:0,u:0}];
  const frames=validateVisemeTimeline(raw,1);
  assert.equal(frames.length,3);
  assert.deepEqual(sampleVisemeTimeline(frames,.05),{visemeA:.5,visemeE:0,visemeI:0,visemeO:0,visemeU:0});
  assert.deepEqual(sampleVisemeTimeline(frames,.15),{visemeA:.5,visemeE:.5,visemeI:0,visemeO:0,visemeU:0});
  assert.deepEqual(sampleVisemeTimeline(frames,.3),{visemeA:0,visemeE:1,visemeI:0,visemeO:0,visemeU:0});
  assert.deepEqual(sampleVisemeTimeline([],0),{visemeA:0,visemeE:0,visemeI:0,visemeO:0,visemeU:0});
});
test('invalid, unordered, oversized or out-of-duration provider viseme marks are rejected',()=>{
  const valid=[{timeMs:0,a:0,e:0,i:0,o:0,u:0},{timeMs:100,a:1,e:0,i:0,o:0,u:0}];
  assert.equal(validateVisemeTimeline(valid,1).length,2);
  assert.deepEqual(validateVisemeTimeline([{...valid[0],a:NaN}],1),[]);
  assert.deepEqual(validateVisemeTimeline([{...valid[0],u:1.1}],1),[]);
  assert.deepEqual(validateVisemeTimeline([{...valid[0]}, {...valid[0]}],1),[]);
  assert.deepEqual(validateVisemeTimeline([{...valid[0],timeMs:1001}],1),[]);
  assert.deepEqual(validateVisemeTimeline(Array(501).fill(valid[0]),1),[]);
  assert.deepEqual(sampleVisemeTimeline(valid,NaN),{visemeA:0,visemeE:0,visemeI:0,visemeO:0,visemeU:0});
});
