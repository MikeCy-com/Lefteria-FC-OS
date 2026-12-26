import {decodeBase64Url,hasDevicePushSupport,waitForPushActivation} from './web-push.ts';

function scopeFor(match:string):string{
  if(!/^[A-Za-z0-9_-]{1,128}$/.test(match))throw new Error('Μη έγκυρος αγώνας.');
  return '/mobile/rotation-alerts/'+match+'/';
}

export async function rotationSubscription(match:string):Promise<PushSubscription|null>{
  if(!hasDevicePushSupport())return null;
  const scope=scopeFor(match);
  const registration=await navigator.serviceWorker.getRegistration(scope);
  return registration?.scope===new URL(scope,location.origin).href?registration.pushManager.getSubscription():null;
}

export async function subscribeRotation(match:string,publicKey:string,
  persist:(endpoint:string)=>Promise<boolean>,alive:()=>boolean):Promise<boolean>{
  const scope=scopeFor(match);
  const key=decodeBase64Url(publicKey);
  if(!hasDevicePushSupport()||key.length!==65||key[0]!==4||!alive())return false;
  if(await Notification.requestPermission()!=='granted'||!alive())return false;
  const reg=await navigator.serviceWorker.register('/mobile/rotation-alerts/worker.js',{scope,updateViaCache:'none'});
  if(reg.scope!==new URL(scope,location.origin).href||!alive())return false;
  await waitForPushActivation(reg);
  if(!alive())return false;
  // A shared phone may switch accounts. A fresh endpoint prevents the previous
  // identity from receiving wakes on this registration after a new opt-in.
  const old=await reg.pushManager.getSubscription();
  if(!alive())return false;
  if(old&&!await old.unsubscribe())return false;
  if(!alive())return false;
  const device=await reg.pushManager.subscribe({userVisibleOnly:true,applicationServerKey:key});
  // A new session may already own the endpoint when a prompt or request returns.
  if(!alive())return false;
  let saved:boolean;
  try{
    saved=await persist(device.endpoint);
  }catch(error){
    if(alive())await device.unsubscribe().catch(()=>false);
    throw error;
  }
  if(!alive())return false;
  if(!saved)await device.unsubscribe();
  return saved;
}
