// Web Push is an explicit member/device opt-in. It does not cache bearer
// tokens or private announcement content in the service worker.
export type DevicePushConfig={
  enabled:boolean;public_key:string|null;active_devices:number
};
export function validDevicePushConfig(raw:unknown):raw is DevicePushConfig {
  return !!raw&&typeof raw==='object'&&!Array.isArray(raw)&&
    'enabled' in raw&&typeof raw.enabled==='boolean'&&
    'public_key' in raw&&(raw.public_key===null||
      typeof raw.public_key==='string'&&/^[A-Za-z0-9_-]{80,128}$/.test(raw.public_key))&&
    'active_devices' in raw&&Number.isSafeInteger(raw.active_devices)&&
    (raw.active_devices as number)>=0&&(raw.active_devices as number)<=3&&
    (!raw.enabled||typeof raw.public_key==='string');
}
export function hasDevicePushSupport():boolean{
  return typeof window!=='undefined'&&window.isSecureContext&&
    'serviceWorker' in navigator&&'PushManager' in window&&
    'Notification' in window;
}
export function decodeBase64Url(value:string):Uint8Array<ArrayBuffer> {
  if(!/^[A-Za-z0-9_-]+={0,2}$/.test(value))throw new Error('Invalid device push key.');
  const text=atob(value.replace(/-/g,'+').replace(/_/g,'/')
    .padEnd(Math.ceil(value.length/4)*4,'='));
  const result=new Uint8Array(new ArrayBuffer(text.length));
  for(let i=0;i<text.length;i++)result[i]=text.charCodeAt(i);
  return result;
}
function encodeKey(key:ArrayBuffer|null):string {
  if(!key)throw new Error('This browser did not supply its push key.');
  const bytes=new Uint8Array(key);
  let text='';
  for(const byte of bytes)text+=String.fromCharCode(byte);
  return btoa(text).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');
}
const CLUB_PUSH_SCOPE='/mobile/';
function clubWorker(registration:ServiceWorkerRegistration|undefined){
  return registration?.scope===new URL(CLUB_PUSH_SCOPE,window.location.origin).href;
}

export async function browserPushSubscription(isCurrent:()=>boolean=()=>true):Promise<PushSubscription|null> {
  if(!hasDevicePushSupport()||!isCurrent())return null;
  const reg=await navigator.serviceWorker.getRegistration(CLUB_PUSH_SCOPE);
  return reg&&isCurrent()&&clubWorker(reg)?reg.pushManager.getSubscription():null;
}
// The same account can replace its local registration from another tab while
// a write is pending. An unavailable lookup cannot authorize removal either.
async function stillRegistered(device:PushSubscription,isCurrent:()=>boolean){
  if(!isCurrent()||!device.endpoint)return false;
  const live=await browserPushSubscription(isCurrent).catch(()=>null);
  return live?.endpoint===device.endpoint;
}
export async function enableBrowserPush(publicKey:string,
  persist:(endpoint:string,p256dh:string,auth:string)=>Promise<boolean>,
  isCurrent:()=>boolean=()=>true,
  reviewedEndpoint?:string|null):Promise<boolean> {
  if(!isCurrent())return false;
  if(!hasDevicePushSupport())throw new Error('Η συσκευή δεν υποστηρίζει ειδοποιήσεις.');
  const key=decodeBase64Url(publicKey);
  if(key.length!==65||key[0]!==4)throw new Error('Μη έγκυρο δημόσιο κλειδί ειδοποιήσεων.');
  // Must be called directly from an explicit user click (no automatic
  // permission prompts or silent subscription on app startup).
  const permission=await Notification.requestPermission();
  if(!isCurrent())return false;
  if(permission!=='granted')throw new Error('Δεν επιτράπηκαν οι ειδοποιήσεις συσκευής.');
  const reg=await navigator.serviceWorker.register(
    '/mobile/push-service-worker.js',{scope:CLUB_PUSH_SCOPE,updateViaCache:'none'});
  if(!isCurrent())return false;
  if(!clubWorker(reg))throw new Error('Δεν επιβεβαιώθηκε η υπηρεσία ειδοποιήσεων συλλόγου.');
  // On first use, registration can resolve before this worker can accept push.
  await waitForPushActivation(reg);
  if(!isCurrent())return false;
  const existing=await reg.pushManager.getSubscription();
  if(!isCurrent())return false;
  if(reviewedEndpoint!==undefined&&(existing?.endpoint??null)!==reviewedEndpoint)
    throw new Error('Η εγγραφή άλλαξε. Κάνε επανέλεγχο.');
  // A browser profile may have changed from one mobile identity to another.
  // Rotate its endpoint on explicit opt-in rather than assuming that the
  // previous subscription belongs to this role/identity.
  if(existing){
    const removed=await existing.unsubscribe();
    if(!isCurrent())return false;
    if(!removed)throw new Error('Η προηγούμενη εγγραφή δεν αφαιρέθηκε.');
  }
  const current=await reg.pushManager.subscribe({
    userVisibleOnly:true,applicationServerKey:key
  });
  if(!isCurrent())return false;
  try{
    const auth=encodeKey(current.getKey('auth'));
    const p256dh=encodeKey(current.getKey('p256dh'));
    const saved=current.endpoint&&await persist(current.endpoint,p256dh,auth);
    if(!isCurrent())return false;
    if(!saved)
      throw new Error('Η συσκευή δεν επιβεβαιώθηκε από τον εξυπηρετητή.');
    return await stillRegistered(current,isCurrent)&&isCurrent();
  }catch(error){
    // Roll back only our own subscription in the still-active session.
    const ours=await stillRegistered(current,isCurrent);
    if(!isCurrent())return false;
    if(ours)await current.unsubscribe().catch(()=>false);
    throw error;
  }
}
export async function disableBrowserPush(
  remove:(endpoint:string)=>Promise<boolean>,
  isCurrent:()=>boolean=()=>true,
  reviewedEndpoint?:string|null):Promise<boolean> {
  if(!isCurrent())return false;
  const subscription=await browserPushSubscription(isCurrent);
  if(!isCurrent())return false;
  if(reviewedEndpoint!==undefined&&(subscription?.endpoint??null)!==reviewedEndpoint)
    throw new Error('Η εγγραφή άλλαξε. Κάνε επανέλεγχο.');
  if(!subscription)return true;
  const removed=await remove(subscription.endpoint);
  if(!isCurrent())return false;
  if(!removed)
    throw new Error('Δεν επιβεβαιώθηκε η διαγραφή της συσκευής.');
  if(!await stillRegistered(subscription,isCurrent)||!isCurrent())return false;
  const disabled=await subscription.unsubscribe();
  return isCurrent()&&disabled;
}

/** Educational-only registration, never falls back to the announcement scope. */
export const EDUCATIONAL_PUSH_SCOPE='/mobile/education-push/';
export async function educationalPushSubscription():Promise<PushSubscription|null>{
  if(!hasDevicePushSupport())return null;
  const reg=await navigator.serviceWorker.getRegistration(EDUCATIONAL_PUSH_SCOPE);
  return reg?.scope===new URL(EDUCATIONAL_PUSH_SCOPE,window.location.origin).href?
    reg.pushManager.getSubscription():null;
}
export async function educationalPushHash(endpoint:string):Promise<string>{
  const bytes=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(endpoint));
  return Array.from(new Uint8Array(bytes),n=>n.toString(16).padStart(2,'0')).join('');
}
export async function waitForPushActivation(reg:ServiceWorkerRegistration):Promise<void>{
  if(reg.active?.state==='activated')return;
  const worker=reg.installing??reg.waiting??reg.active;
  if(!worker)throw new Error('Δεν ενεργοποιήθηκε η υπηρεσία ειδοποιήσεων.');
  await new Promise<void>((resolve,reject)=>{
    const done=(error?:Error)=>{window.clearTimeout(timer);worker.removeEventListener('statechange',changed);error?reject(error):resolve();};
    const changed=()=>{if(worker.state==='activated')done();else if(worker.state==='redundant')done(new Error('Η υπηρεσία δεν ενεργοποιήθηκε.'));};
    const timer=window.setTimeout(()=>done(new Error('Η υπηρεσία δεν είναι έτοιμη. Δοκίμασε ξανά.')),10000);
    worker.addEventListener('statechange',changed);changed();
  });
}
export async function enableEducationalPush(publicKey:string,
  persist:(endpoint:string)=>Promise<boolean>,isCurrent:()=>boolean):Promise<boolean>{
  if(!hasDevicePushSupport()||!isCurrent())return false;
  const key=decodeBase64Url(publicKey);
  if(key.length!==65||key[0]!==4)throw new Error('Μη έγκυρο δημόσιο κλειδί.');
  // Called directly from a click, never on mount or focus.
  if(await Notification.requestPermission()!=='granted'||!isCurrent())return false;
  const reg=await navigator.serviceWorker.register(EDUCATIONAL_PUSH_SCOPE+'push-service-worker.js',
    {scope:EDUCATIONAL_PUSH_SCOPE,updateViaCache:'none'});
  if(reg.scope!==new URL(EDUCATIONAL_PUSH_SCOPE,window.location.origin).href||!isCurrent())return false;
  await waitForPushActivation(reg);
  if(!isCurrent())return false;
  const existing=await reg.pushManager.getSubscription();
  if(!isCurrent())return false;
  const current=existing??await reg.pushManager.subscribe({userVisibleOnly:true,applicationServerKey:key});
  try{
    if(!isCurrent()||!current.endpoint||!await persist(current.endpoint)||!isCurrent())
      throw new Error('Δεν επιβεβαιώθηκε η εκπαιδευτική συσκευή.');
    return true;
  }catch(error){
    // Never unsubscribe an existing device belonging to a different account.
    if(!existing)await current.unsubscribe().catch(()=>false);
    throw error;
  }
}
