<script lang="ts">
  import {flushSync,onMount} from 'svelte';
  import {finishYouthContinuation,inspectYouthContinuation,readYouthContinuation,
    type AcademyYouthContinuationAccess,type ContinuationLesson,type ContinuationPair} from '../academy-youth-continuation.ts';

  let {access}:{access:AcademyYouthContinuationAccess|null}=$props();
  type Mode='idle'|'checking'|'offered'|'opening'|'lesson'|'finishing'|'retry'|'done'|'none'|'unavailable'|'finish-denied';
  let mode=$state<Mode>('idle'), offline=$state(false);
  let lesson=$state<ContinuationLesson|null>(null);
  // Only service-returned metadata for this exact mounted session. Never read
  // a caller selector or an old "started" state, and never store a body.
  let offer:ContinuationPair|null=null, retry:ContinuationPair|null=null;
  let alive=false,suspended=false,generation=0,controller:AbortController|null=null;

  function clear(){
    generation++;controller?.abort();controller=null;
    offer=null;retry=null;lesson=null;mode='idle';
  }

  $effect.pre(()=>{
    const exact=access;
    clear();
    let subscribing=true;
    const unsubscribe=exact?.subscribe(()=>{
      clear();
      if(!subscribing)flushSync();
    });
    subscribing=false;
    return unsubscribe;
  });

  async function act(action:'check'|'read'|'finish'){
    const exact=access;
    if(!alive||suspended||!exact||!exact.isCurrent()||!navigator.onLine||
      document.visibilityState!=='visible'||controller)return;
    const source=action==='read'&&mode==='offered'?offer:action==='finish'&&mode==='lesson'?offer:
      action==='finish'&&mode==='retry'?retry:null;
    if(action==='check'?(mode!=='idle'&&mode!=='none'&&mode!=='unavailable'&&mode!=='finish-denied'):!source)return;
    const pending=new AbortController();
    const id=++generation;
    controller=pending;
    const live=()=>alive&&!suspended&&access===exact&&generation===id&&
      document.visibilityState==='visible'&&navigator.onLine;
    const current=()=>!pending.signal.aborted&&live()&&exact.isCurrent();
    // Drop the rendered lesson before a finish can be sent, even if the
    // service later refuses it or the response becomes uncertain.
    flushSync(()=>{
      lesson=null;offer=null;retry=null;
      mode=action==='check'?'checking':action==='read'?'opening':'finishing';
    });
    try {
      if(action==='check'){
        const state=await inspectYouthContinuation(exact,pending.signal,live);
        if(!current())return;
        if(!state){mode='unavailable';return;}
        if(state.status==='no_continuation'){mode='none';return;}
        offer={assignment_id:state.assignment_id,unit_version_id:state.unit_version_id};
        mode='offered';
      }else if(action==='read'&&source){
        const body=await readYouthContinuation(exact,source,pending.signal,live);
        if(!current())return;
        if(!body){mode='unavailable';return;}
        offer=source;lesson=body;mode='lesson';
      }else if(action==='finish'&&source){
        const result=await finishYouthContinuation(exact,source,pending.signal,live);
        if(!current())return;
        if(result==='confirmed')mode='done';
        else if(result==='uncertain'){retry=source;mode='retry';}
        else mode='finish-denied';
      }
    }catch{
      if(!current())return;
      if(action==='finish'&&source){retry=source;mode='retry';}
      else mode='unavailable';
    }finally{
      if(controller===pending){
        if(current())controller=null;
        else clear();
      }
    }
  }

  onMount(()=>{
    alive=true;offline=!navigator.onLine;
    const hide=()=>{flushSync(clear);};
    const visibility=()=>{if(document.visibilityState!=='visible')hide();};
    const pagehide=()=>{suspended=true;hide();};
    const pageshow=(event:PageTransitionEvent)=>{if(event.persisted){suspended=false;hide();}};
    const network=()=>{flushSync(()=>{offline=!navigator.onLine;clear();});};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',pagehide);window.addEventListener('pageshow',pageshow);
    window.addEventListener('offline',network);window.addEventListener('online',network);
    return()=>{
      alive=false;clear();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',pagehide);window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('offline',network);window.removeEventListener('online',network);
    };
  });
</script>

<section class="continuation" aria-label="Ολοκλήρωση μαθήματος Ακαδημίας" lang="el"
  aria-busy={mode==='checking'||mode==='opening'||mode==='finishing'} data-testid="academy-youth-continuation">
  <header>
    <h2>Ολοκλήρωση μαθήματος Ακαδημίας</h2>
    <p>Μπορείς να ολοκληρώσεις μόνο το μάθημα που είχες ήδη ξεκινήσει πριν από τα 18.</p>
  </header>
  {#if offline}
    <p role="status">Είσαι εκτός σύνδεσης. Σύνδεση χρειάζεται για έλεγχο και ολοκλήρωση.</p>
  {:else}
    {#if mode==='checking'}<p role="status">Ελέγχεται αν υπάρχει διαθέσιμο μάθημα…</p>
    {:else if mode==='opening'}<p role="status">Ελέγχεται ξανά η πρόσβαση στο μάθημα…</p>
    {:else if mode==='finishing'}<p role="status">Ελέγχεται η ολοκλήρωση…</p>
    {:else if mode==='none'}<p role="status">Δεν υπάρχει μάθημα που μπορείς να συνεχίσεις.</p>
    {:else if mode==='unavailable'}<p role="status">Δεν επιβεβαιώθηκε διαθέσιμο μάθημα αυτή τη στιγμή.</p>
    {:else if mode==='offered'}<p role="status">Υπάρχει ένα μάθημα που μπορείς να ολοκληρώσεις.</p>
    {:else if mode==='done'}<p role="status">Η ολοκλήρωση του μαθήματος επιβεβαιώθηκε.</p>
    {:else if mode==='retry'}<p role="status">Δεν επιβεβαιώθηκε η ολοκλήρωση. Μπορείς να δοκιμάσεις ξανά για το ίδιο μάθημα.</p>
    {:else if mode==='finish-denied'}<p role="status">Δεν επιβεβαιώθηκε η ολοκλήρωση. Έλεγξε ξανά αν το μάθημα είναι διαθέσιμο.</p>
    {/if}

    {#if mode==='lesson'&&lesson}
      <article aria-label="Μάθημα Ακαδημίας">
        <!-- The legacy DTO carries no language signal; do not relabel or translate the stored text. -->
        <h3 lang="">{lesson.title}</h3>
        <p class="lesson-text" lang="">{lesson.body}</p>
      </article>
      <button type="button" disabled={!access} onclick={()=>act('finish')}>Ολοκλήρωση μαθήματος</button>
    {:else if mode==='retry'}
      <button type="button" disabled={!access} onclick={()=>act('finish')}>Δοκιμή ολοκλήρωσης ξανά</button>
    {:else if mode==='offered'}
      <button type="button" disabled={!access} onclick={()=>act('read')}>Συνέχεια μαθήματος</button>
    {:else if mode==='idle'||mode==='none'||mode==='unavailable'||mode==='finish-denied'}
      <button type="button" disabled={!access} onclick={()=>act('check')}>Έλεγχος διαθέσιμου μαθήματος</button>
    {/if}
  {/if}
</section>

<style>
  .continuation,header,article{display:grid;min-width:0;gap:.7rem}
  .continuation{padding:1rem}
  h2,h3,p{margin:0;overflow-wrap:anywhere}
  article{border-inline-start:2px solid currentColor;padding-inline-start:.85rem}
  .lesson-text{white-space:pre-wrap;line-height:1.55}
  button{font:inherit;min-height:44px;max-width:100%;justify-self:start;text-align:start;padding:.55rem .8rem}
</style>
