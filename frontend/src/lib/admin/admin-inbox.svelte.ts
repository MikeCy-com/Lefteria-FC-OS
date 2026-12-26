import {getContext,onDestroy,setContext} from 'svelte';
import {writable} from 'svelte/store';
import {ADMIN_AUTH_CONTEXT,type AdminAuthController,type WebAdminSession} from './controller.ts';
import {InboxAccessError,inboxScopes,readInbox,type InboxGroup,type InboxRequest} from './admin-inbox.ts';

type User = WebAdminSession['user'];
type Snapshot = {key:string;status:'idle'|'loading'|'ready'|'denied'|'error';groups:InboxGroup[]};
const INBOX=Symbol('admin-inbox');

/** One store per mounted admin frame. No private records in session storage or module-level caches. */
export function createAdminInbox(actor:()=>User,auth:Pick<AdminAuthController,'bootstrap'|'invalidateSession'>,request?:InboxRequest){
  const identity=()=>{
    const user=actor(),scopes=inboxScopes(user);
    return scopes.length?JSON.stringify([user.id,user.role,user.permissions,user.organizations.map(org=>org.id),scopes]):'';
  };
  const store=writable<Snapshot>({key:'',status:'idle',groups:[]});
  let active:AbortController|undefined;
  let pending:Promise<void>|undefined;
  let loadedKey='',loadedAt=0;
  function reset(){
    active?.abort();
    active=undefined;pending=undefined;loadedKey='';loadedAt=0;
    store.set({key:'',status:'idle',groups:[]});
  }
  function sync(){
    if(loadedKey!==identity())reset();
  }
  async function load(force=false){
    sync();
    const key=identity();
    if(!key)return;
    // The assistant, bell and dashboard must await the same verified snapshot.
    if(active)return pending;
    if(!force&&loadedAt&&Date.now()-loadedAt<30_000)return;
    const controller=new AbortController();
    active=controller;loadedKey=key;
    pending=refresh(key,controller);
    return pending;
  }
  async function refresh(key:string,controller:AbortController){
    store.set({key,status:'loading',groups:[]});
    try{
      const groups=await readInbox(actor(),controller.signal,request,()=>auth.bootstrap());
      if(controller.signal.aborted||identity()!==key)return;
      loadedAt=Date.now();
      store.set({key,status:'ready',groups});
    }catch(error){
      if(controller.signal.aborted||identity()!==key)return;
      controller.abort();
      loadedAt=0;
      store.set({key,status:error instanceof InboxAccessError?'denied':'error',groups:[]});
      if(error instanceof InboxAccessError&&error.status===401)auth.invalidateSession();
    }finally{
      if(active===controller){active=undefined;pending=undefined;}
    }
  }
  return {subscribe:store.subscribe,identity,sync,reset,load};
}

export function provideAdminInbox(actor:()=>User){
  const inbox=createAdminInbox(actor,getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT));
  setContext(INBOX,inbox);
  onDestroy(inbox.reset);
}
export const useAdminInbox=()=>getContext<ReturnType<typeof createAdminInbox>>(INBOX);
