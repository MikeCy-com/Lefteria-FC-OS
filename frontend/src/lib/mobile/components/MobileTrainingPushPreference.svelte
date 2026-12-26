<script lang="ts">
  import {onMount} from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {TrainingPushQuietHoursRequest} from '../training-push-quiet-hours.ts';
  import MobileTrainingPushQuietHours from './MobileTrainingPushQuietHours.svelte';
  import {browserPushSubscription,educationalPushHash} from '../web-push.ts';
  let {controller}:{controller:MobileAuthController}=$props();
  let enabled=$state<boolean|null>(null),busy=$state(false),error=$state(false);
  let quietHash=$state<string|null>(null);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['passingGameSession']>=null;
  // Re-read after every await; the browser can change visibility in flight.
  function hidden():boolean{return document.visibilityState==='hidden';}
  function clear(){epoch++;quietHash=null;enabled=null;busy=false;error=false;}
  function isQuietCurrent(hash:string):boolean{
    return alive&&!hidden()&&enabled===true&&hash===quietHash&&!!session?.isCurrent();
  }
  async function hasQuietDevice(hash:string,current:()=>boolean):Promise<boolean>{
    if(!current())return false;
    const device=await browserPushSubscription();
    if(!current())return false;
    const currentHash=device?await educationalPushHash(device.endpoint):null;
    if(!current())return false;
    if(currentHash!==hash){quietHash=null;return false;}
    return true;
  }
  async function operateQuietHours(hash:string,request:TrainingPushQuietHoursRequest){
    // A later mount/check may confirm the same hash and actor; it must not
    // revive an operation from an earlier visibility or consent lifetime.
    const capability=session,lifecycle=epoch;
    if(!capability)return null;
    const current=()=>epoch===lifecycle&&session===capability&&isQuietCurrent(hash)&&capability.isCurrent();
    try{
      if(!await hasQuietDevice(hash,current)||!current())return null;
      const response=await capability.materialPushQuietHours(hash,request);
      if(!current()||!await hasQuietDevice(hash,current)||!current())return null;
      return response;
    }catch(error){
      if(!current())return null;
      try{if(!await hasQuietDevice(hash,current)||!current())return null;}
      catch{if(!current())return null;}
      throw error;
    }
  }
  async function check(wanted:boolean|null=null){
    const capability=session;
    if(!alive||busy||hidden()||!capability?.isCurrent())return;
    const id=++epoch;busy=true;quietHash=null;error=false;enabled=null;
    try{
      // Never create a generic subscription or prompt for browser permission
      // here; this is a distinct preference for an already registered device.
      const device=await browserPushSubscription();
      if(!alive||id!==epoch||!capability.isCurrent()||hidden())return;
      if(!device){error=wanted!==null;return;}
      const digest=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(device.endpoint));
      if(!alive||id!==epoch||!capability.isCurrent()||hidden())return;
      const hash=Array.from(new Uint8Array(digest),n=>n.toString(16).padStart(2,'0')).join('');
      const result=await capability.materialPushPreference(hash,wanted);
      if(!alive||id!==epoch||!capability.isCurrent()||hidden())return;
      enabled=result;quietHash=result===true?hash:null;error=wanted!==null&&result!==wanted;
    }catch{if(alive&&id===epoch){enabled=null;error=wanted!==null;}}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function visible(){if(hidden())clear();else void check();}
  function focus(){if(!busy)void check();}
  onMount(()=>{
    alive=true;session=controller.passingGameSession();void check();
    const unsubscribe=controller.subscribe(()=>{if(session&&!session.isCurrent())clear();});
    window.addEventListener('focus',focus);document.addEventListener('visibilitychange',visible);
    return()=>{alive=false;clear();unsubscribe();session=null;window.removeEventListener('focus',focus);
      document.removeEventListener('visibilitychange',visible);};
  });
</script>
{#if enabled!==null||error||busy}
  <section class="preference" data-testid="training-material-push-preference" aria-busy={busy}>
    <div class="layout" class:withHours={enabled===true&&!!quietHash}>
      <div class="consent">
        <h3><MobileIcon name="bell" size={20}/>Εκπαιδευτικές ειδοποιήσεις</h3>
        <div class="body">
          {#if busy}
            <p role="status">Έλεγχος ρύθμισης…</p>
          {:else if enabled===true}
            <p class="enabled" role="status"><MobileIcon name="check" size={18}/>Καταχωρίστηκε η συγκατάθεσή σου.</p>
          {:else if enabled===false}
            <p class="state" role="status">Η προτίμηση είναι ανενεργή.</p>
          {/if}
          <p>Για νέο υλικό της Ακαδημίας σε αυτή τη συσκευή. Η αποστολή θα ξεκινήσει όταν την ενεργοποιήσει ο σύλλογος.</p>
          {#if enabled!==null}
            <button type="button" class:primary={!enabled} aria-pressed={enabled} disabled={busy} onclick={()=>void check(!enabled)}>
              {enabled?'Απενεργοποίηση εκπαιδευτικών ειδοποιήσεων':'Ενεργοποίηση εκπαιδευτικών ειδοποιήσεων'}
            </button>
          {/if}
          {#if error}
            <p role="alert">Δεν επιβεβαιώθηκε η ρύθμιση.</p>
            <button type="button" disabled={busy} onclick={()=>void check()}>Έλεγχος ρύθμισης</button>
          {/if}
        </div>
      </div>
      {#if enabled===true&&quietHash}
        {#key quietHash}
          <MobileTrainingPushQuietHours track="academy" hash={quietHash} isCurrent={isQuietCurrent} operate={operateQuietHours}/>
        {/key}
      {/if}
    </div>
  </section>
{/if}
<style>
  .preference { min-width:0; margin:12px 0; color:var(--lf-text); container-type:inline-size; overflow-wrap:anywhere; }
  .layout { display:grid; grid-template-columns:minmax(0,1fr); align-items:start; gap:14px; }
  .consent { border:1px solid var(--lf-line); background:var(--lf-bg); }
  h3,.enabled { display:flex; align-items:center; gap:8px; }
  h3 { margin:0; padding:12px; border-left:3px solid var(--lf-accent); font:700 19px/1.2 var(--lf-heading); background:linear-gradient(112deg,transparent 77%,var(--lf-accent-wash) 77% 80%,transparent 80% 83%,var(--lf-accent-wash) 83% 86%,transparent 86%),var(--lf-surface); }
  .consent :global(svg) { flex:none; color:var(--lf-accent); }
  .body { display:grid; gap:12px; padding:12px; }
  p { margin:0; font:400 15px/1.4 var(--lf-body); color:var(--lf-muted); }
  .enabled,.state { color:var(--lf-accent); font:700 17px/1.2 var(--lf-heading); }
  .state { color:var(--lf-text); }
  button { min-height:44px; padding:8px 10px; border:1px solid var(--lf-brand-edge); background:var(--lf-surface); color:var(--lf-text); font:700 16px/1.2 var(--lf-heading); cursor:pointer; }
  .primary { color:var(--lf-on-accent); background:var(--lf-accent); }
  button:hover { border-color:var(--lf-accent); }
  button:focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  button:disabled { opacity:.55; cursor:default; }
  @container (max-width:379px){
    .body { padding:10px; gap:8px; }
    h3 { padding:10px; }
    button { padding:6px; }
    p { font-size:14px; }
  }
  @container (min-width:670px) {
    .layout.withHours { grid-template-columns:minmax(0,1fr) minmax(0,1.35fr); gap:20px; }
    h3,.body { padding:18px; }
    .layout:not(.withHours) button { justify-self:start; }
  }
</style>
