/** The avatar is a presentation client. It never receives prompts, names,
 * credentials, tool arguments or authority to execute club operations. */
export const catreenManifestPath='/catreen/manifest.json';
export const catreenManifestLimit=8192;
export const catreenBuildLimit=100*1024*1024;
export type CatreenPhase='idle'|'listening'|'processing'|'speaking'|'review'|'error';
export type CatreenState={phase:CatreenPhase;visible:boolean;reducedMotion:boolean;speaking:boolean;jaw:number;visemeA?:number;visemeE?:number;visemeI?:number;visemeO?:number;visemeU?:number};
export type CatreenManifest={version:1;buildId:string;loaderUrl:string;dataUrl:string;frameworkUrl:string;
  codeUrl:string;loaderIntegrity:string;totalBytes:number};
export type CatreenStatus='waiting'|'loading'|'ready'|'unavailable'|'unloaded'|'reload-required';
type UnityInstance={SendMessage:(object:string,method:string,value:string)=>void;Quit:()=>Promise<void>};
type CreateUnity=(canvas:HTMLCanvasElement,config:Record<string,unknown>,progress?:(value:number)=>void)=>Promise<UnityInstance>;
type UnityWindow=Window & {createUnityInstance?:CreateUnity};
const phases=new Set(['idle','listening','processing','speaking','review','error']);
const manifestKeys=['version','buildId','loaderUrl','dataUrl','frameworkUrl','codeUrl','loaderIntegrity','totalBytes'];
type RuntimeLease={owner:object;done:Promise<void>;release:()=>void;failed:boolean};
class AvatarReloadRequired extends Error{}
// Session owners can be replaced while an old WASM initialization is pending.
// The window-level lease also serializes those different component instances.
const runtimeLeases=new WeakMap<object,RuntimeLease>();
function waitForLease(lease:RuntimeLease,signal:AbortSignal){
  return new Promise<void>((resolve,reject)=>{
    const abort=()=>{signal.removeEventListener('abort',abort);reject(Error('Avatar wait cancelled'));};
    if(signal.aborted){abort();return;}
    signal.addEventListener('abort',abort,{once:true});
    void lease.done.then(()=>{signal.removeEventListener('abort',abort);resolve();});
  });
}

export function parseCatreenManifest(value:unknown):CatreenManifest|null{
  if(!value||typeof value!=='object'||Array.isArray(value))return null;
  const row=value as Record<string,unknown>;
  if(Object.keys(row).length!==manifestKeys.length||manifestKeys.some(key=>!(key in row))||row.version!==1||
    typeof row.buildId!=='string'||!/[a-f0-9]{64}/u.test(row.buildId)||row.buildId.length!==64||
    typeof row.loaderIntegrity!=='string'||!/^sha384-[A-Za-z0-9+/]{64}$/u.test(row.loaderIntegrity)||
    !Number.isSafeInteger(row.totalBytes)||(row.totalBytes as number)<1||(row.totalBytes as number)>catreenBuildLimit)return null;
  const prefix='/catreen/Build/'+row.buildId+'/Catreen.';
  for(const [key,suffix] of [['loaderUrl','loader.js'],['dataUrl','data'],['frameworkUrl','framework.js'],['codeUrl','wasm']])
    if(row[key]!==prefix+suffix)return null;
  return row as CatreenManifest;
}

export async function readCatreenManifest(fetcher:typeof fetch,signal:AbortSignal):Promise<CatreenManifest>{
  const response=await fetcher(catreenManifestPath,{signal,credentials:'same-origin',cache:'no-cache',redirect:'error'});
  if(!response.ok||!response.body)throw Error('Avatar manifest unavailable');
  const declared=response.headers.get('Content-Length');
  if(declared&&(!/^\d+$/u.test(declared)||Number(declared)>catreenManifestLimit))throw Error('Avatar manifest too large');
  const reader=response.body.getReader(),decoder=new TextDecoder('utf-8',{fatal:true});
  let bytes=0,text='';
  try{
    while(true){
      signal.throwIfAborted();
      const {value,done}=await reader.read();
      if(done)break;
      bytes+=value.byteLength;
      if(bytes>catreenManifestLimit)throw Error('Avatar manifest too large');
      text+=decoder.decode(value,{stream:true});
    }
    text+=decoder.decode();
  }finally{await reader.cancel().catch(()=>{});reader.releaseLock();}
  const manifest=parseCatreenManifest(JSON.parse(text));
  if(!manifest)throw Error('Avatar manifest invalid');
  return manifest;
}

function boundedViseme(value:number|undefined,speaking:boolean){return speaking&&Number.isFinite(value)?Math.max(0,Math.min(1,value!)):0;}\n\nexport function catreenStateMessage(state:CatreenState,sequence:number):string{
  const phase=phases.has(state.phase)?state.phase:'idle';
  const visible=state.visible===true,speaking=visible&&phase==='speaking'&&state.speaking===true;
  return JSON.stringify({version:1,sequence:Number.isSafeInteger(sequence)&&sequence>=0?sequence:0,
    phase,visible,reducedMotion:state.reducedMotion===true,speaking,
    jaw:speaking&&Number.isFinite(state.jaw)?Math.max(0,Math.min(1,state.jaw)):0,\n    visemeA:boundedViseme(state.visemeA,speaking),visemeE:boundedViseme(state.visemeE,speaking),\n    visemeI:boundedViseme(state.visemeI,speaking),visemeO:boundedViseme(state.visemeO,speaking),\n    visemeU:boundedViseme(state.visemeU,speaking)});
}

/** One owner per authenticated workspace. Disposal handles a late Unity
 * initialization too; changing a sidebar slot does not load another runtime. */
export function createCatreenRenderer(w:UnityWindow,canvas:HTMLCanvasElement,notify:(status:CatreenStatus)=>void){
  let instance:UnityInstance|null=null,controller:AbortController|null=null,script:HTMLScriptElement|null=null;
  let state:CatreenState={phase:'idle',visible:false,reducedMotion:false,speaking:false,jaw:0};
  let sequence=0,generation=0,entered=false,disposed=false;
  let initializing:Promise<void>|null=null,retiring:Promise<void>|null=null;
  const owner={};let lease:RuntimeLease|null=null;
  function releaseLease(){
    if(!lease||lease.failed||instance||controller||initializing||retiring)return;
    if(runtimeLeases.get(w)===lease)runtimeLeases.delete(w);
    lease.release();lease=null;
  }
  const released=new WeakSet<UnityInstance>();
  async function release(value:UnityInstance|null){
    if(!value||released.has(value))return;
    released.add(value);
    const cleanup=(async()=>{
      try{await value.Quit();}
      catch{
        // A rejected Quit does not prove that the WASM heap is gone. Keep
        // ownership blocked until the page reloads, including across logins.
        if(lease){lease.failed=true;lease.release();}
        if(!disposed)notify('reload-required');
      }
    })();
    retiring=cleanup;
    try{await cleanup;}finally{if(retiring===cleanup)retiring=null;releaseLease();}
  }
  function send(){
    if(!instance)return;
    try{
      instance.SendMessage('CatreenBridge','ApplyState',catreenStateMessage(state,sequence++));
      if(!entered&&state.visible){instance.SendMessage('CatreenBridge','Enter','1');entered=true;}
    }catch{void unload('unavailable');}
  }
  async function unload(status:CatreenStatus='unloaded'){
    ++generation;controller?.abort();controller=null;script?.remove();script=null;
    const previous=instance;instance=null;
    if(!disposed)notify(status);
    await release(previous);
    releaseLease();
  }
  async function load(){
    if(disposed||instance||controller||initializing||retiring)return;
    if(lease?.failed){notify('reload-required');return;}
    const token=++generation,c=new AbortController();controller=c;notify('loading');
    const current=()=>!disposed&&token===generation&&!c.signal.aborted;
    try{
      const waitSignal=AbortSignal.any([c.signal,AbortSignal.timeout(10000)]);
      let existing=runtimeLeases.get(w);
      while(existing){
        if(existing.failed)throw new AvatarReloadRequired();
        if(existing.owner===owner)break;
        await waitForLease(existing,waitSignal);if(!current())return;existing=runtimeLeases.get(w);
      }
      if(!lease){
        let release!:()=>void;const done=new Promise<void>(resolve=>{release=resolve;});
        lease={owner,done,release,failed:false};runtimeLeases.set(w,lease);
      }
      const manifest=await readCatreenManifest(w.fetch.bind(w),AbortSignal.any([c.signal,AbortSignal.timeout(10000)]));
      if(!current())return;
      const create=await new Promise<CreateUnity>((resolve,reject)=>{
        const element=w.document.createElement('script');script=element;
        const previous=w.createUnityInstance;
        const timer=setTimeout(()=>finish(Error('Avatar loader timed out')),20000);
        const abort=()=>finish(Error('Avatar loader cancelled'));
        function finish(error?:Error){
          clearTimeout(timer);c.signal.removeEventListener('abort',abort);
          element.onload=null;element.onerror=null;
          const factory=w.createUnityInstance;
          if(previous)w.createUnityInstance=previous;else delete w.createUnityInstance;
          if(error||!factory||factory===previous)reject(error??Error('Avatar loader unavailable'));else resolve(factory);
        }
        element.src=manifest.loaderUrl;element.integrity=manifest.loaderIntegrity;element.crossOrigin='anonymous';
        element.onload=()=>finish();element.onerror=()=>finish(Error('Avatar loader rejected'));
        c.signal.addEventListener('abort',abort,{once:true});
        w.document.head.append(element);
      });
      if(!current())return;
      const initialization=create(canvas,{dataUrl:manifest.dataUrl,frameworkUrl:manifest.frameworkUrl,codeUrl:manifest.codeUrl,
        companyName:'Lefteria FC',productName:'Catreen',productVersion:manifest.buildId,
        matchWebGLToCanvasSize:true,devicePixelRatio:Math.min(w.devicePixelRatio||1,1.5)});
      let expired=false,timer:ReturnType<typeof setTimeout>|undefined;
      // A timeout cannot cancel Unity's native initialization promise. Keep
      // its lock until the late runtime has also finished Quit, so Retry can
      // never overlap two WASM heaps or race their loader globals.
      const completion=initialization.then(async value=>{if(expired||!current())await release(value);},()=>{});
      initializing=completion;
      void completion.finally(()=>{if(initializing===completion)initializing=null;releaseLease();});
      let created:UnityInstance;
      try{
        created=await Promise.race([initialization,new Promise<never>((_,reject)=>{
          timer=setTimeout(()=>{expired=true;reject(Error('Avatar initialization timed out'));},60000);
        })]);
      }finally{clearTimeout(timer);}
      if(!current()){await release(created);return;}
      instance=created;controller=null;notify('ready');send();
    }catch(error){
      if(current()){controller=null;script?.remove();script=null;notify(error instanceof AvatarReloadRequired?'reload-required':'unavailable');}
    }finally{releaseLease();}
  }
  return {load,unload,setState(next:CatreenState){state={...next};send();},
    async dispose(){disposed=true;await unload();}};
}
