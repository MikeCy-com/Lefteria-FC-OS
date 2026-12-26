export type ProbeResult = {
  kind:'live'|'ready';
  status:'ok'|'unavailable'|'unknown';
  ms:number|null;
};

type ProbeResponse = {data?:{status:string};error?:unknown;response:Response};

export async function probeHealth(get:(signal:AbortSignal)=>Promise<ProbeResponse>,
  parent:AbortSignal):Promise<ProbeResult[]>{
  const controller=new AbortController();
  const cancel=()=>controller.abort();
  if(parent.aborted)cancel();
  parent.addEventListener('abort',cancel,{once:true});
  // Readiness has its own three-second server budget. Allow time for transport too.
  const timeout=setTimeout(cancel,6000);
  const start=performance.now();
  try{
    const {response,data,error}=await get(controller.signal);
    const ms=Math.round(performance.now()-start);
    const ready=response.status===200 && data?.status==='ready';
    const unavailable=response.status===503 && typeof error==='object' && error && 'status' in error &&
      error.status==='unavailable';
    // Both documented responses prove that the API answered the authenticated request.
    if(ready || unavailable)return [
      {kind:'live',status:'ok',ms},
      {kind:'ready',status:ready?'ok':'unavailable',ms:null}
    ];
  }catch{
    // A timeout, proxy HTML or offline browser cannot diagnose the underlying service.
  }finally{
    clearTimeout(timeout);
    parent.removeEventListener('abort',cancel);
  }
  return [{kind:'live',status:'unknown',ms:null},{kind:'ready',status:'unknown',ms:null}];
}
