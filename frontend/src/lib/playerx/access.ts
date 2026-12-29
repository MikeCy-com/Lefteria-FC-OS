import type {components} from '../api/schema';
export type Member = components['schemas']['PlayerXUser'] & {role:'player'|'fan'};
export type Subscription = components['schemas']['Subscription'];
export const SESSION='playerx.session.v1';
export const REQUEST='playerx.request.v1';
export const WEB_CALLBACK='/auth/web-callback';
export const WEB_APPROVAL='/app/playerx/web-approve';
const proof=/^[A-Za-z0-9_-]{43}$/;
const uuid=/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i;

export function registeredOrigin(value:string|undefined):string{
  if(!value)return '';
  try{
    const url=new URL(value);
    return url.protocol==='https:'&&url.origin===value&&url.hostname.includes('.')&&
      !url.port&&!url.hostname.endsWith('.')?url.origin:'';
  }catch{return '';}
}

export function validSession(token:unknown):token is string{
  return typeof token==='string'&&/^px1\.[A-Za-z0-9_-]{43}$/.test(token);
}

export function member(data:components['schemas']['PlayerXUser']|undefined):Member|null{
  if(!data||(data.role!=='player'&&data.role!=='fan')||!uuid.test(data.identity_id)||
    !(Date.parse(data.expires_at)>Date.now()))return null;
  return {...data,role:data.role};
}

export function paid(receipt:Subscription|null):boolean{
  return receipt?.status==='active'&&receipt.currency==='EUR'&&!!receipt.expires_at&&
    Date.parse(receipt.expires_at)>Date.now();
}
export function schoolOpen(identity:Member|null,subscription:Subscription|null){
  return !!identity&&Date.parse(identity.expires_at)>Date.now()&&
    (identity.role==='player'||identity.role==='fan'&&paid(subscription));
}

const encode=(bytes:Uint8Array)=>btoa(String.fromCharCode(...bytes)).replaceAll('+','-').replaceAll('/','_').replace(/=+$/,'');
const random=()=>encode(crypto.getRandomValues(new Uint8Array(32)));
export async function beginHandoff(storage:Storage,club:string){
  if(!registeredOrigin(club))throw Error('Missing club registration');
  const state=random(),verifier=random();
  const challenge=encode(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(verifier))));
  storage.setItem(REQUEST,JSON.stringify({state,verifier,created:Date.now()}));
  return club+WEB_APPROVAL+'?'+new URLSearchParams({client:'web',state,challenge});
}
export function invitation(params:URLSearchParams,web=true){
  const client=params.get('client'),state=params.get('state'),challenge=params.get('challenge');
  if(params.size!==3||!client||(web?client!=='web':client!=='ios'&&client!=='android')||!state||!proof.test(state)||
    !challenge||!proof.test(challenge))return null;
  return {client,state,challenge};
}
export function grantUrl(data:components['schemas']['PlayerXGrant'],state:string,origin:string,web=true){
  if(!registeredOrigin(origin)||!proof.test(data.code)||data.state!==state||!proof.test(state)||
     data.redirect_uri!==origin+(web?WEB_CALLBACK:'/auth/callback'))throw Error('Unexpected handoff');
  return data.redirect_uri+'?'+new URLSearchParams({code:data.code,state});
}
export function consumeHandoff(storage:Storage,params:URLSearchParams){
  const raw=storage.getItem(REQUEST);
  storage.removeItem(REQUEST);
  const state=params.get('state'),code=params.get('code');
  if(!raw||params.size!==2||!state||!proof.test(state)||!code||!proof.test(code))return null;
  try{
    const tx=JSON.parse(raw);
    if(tx?.state!==state||typeof tx.verifier!=='string'||!proof.test(tx.verifier)||
      !Number.isSafeInteger(tx.created)||tx.created>Date.now()||Date.now()-tx.created>600000)return null;
    return {client:'web',verifier:tx.verifier as string,state,code};
  }catch{return null;}
}
