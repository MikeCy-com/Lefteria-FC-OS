<script lang="ts">
  import {flushSync,onMount,tick} from 'svelte';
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

  let region:HTMLElement;
  async function act(action:'check'|'read'|'finish'){
    const exact=access;
    if(!alive||suspended||!exact||!exact.isCurrent()||!navigator.onLine||
      document.visibilityState!=='visible'||controller)return;
    const source=action==='read'&&mode==='offered'?offer:action==='finish'&&mode==='lesson'?offer:
      action==='finish'&&mode==='retry'?retry:null;
    if(action==='check'?(mode!=='idle'&&mode!=='none'&&mode!=='unavailable'&&mode!=='finish-denied'):!source)return;
    const followAction=region.contains(document.activeElement);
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
      if(followAction&&current()){
        await tick();
        if(current()&&document.activeElement===document.body){
          const next=region.querySelector<HTMLElement>('article h3')??region.querySelector('button')??region.querySelector<HTMLElement>('[role=status]');
          next?.focus();
        }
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

<section class="continuation" bind:this={region} aria-label="Ολοκλήρωση μαθήματος Ακαδημίας" lang="el"
  aria-busy={mode==='checking'||mode==='opening'||mode==='finishing'} data-testid="academy-youth-continuation">
  <header>
    <p class="eyebrow">ΑΚΑΔΗΜΙΑ · ΣΥΝΕΧΕΙΑ</p>
    <h2 tabindex="-1">Ολοκλήρωση μαθήματος Ακαδημίας</h2>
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
    {:else if mode==='done'}<p tabindex="-1" role="status">Η ολοκλήρωση του μαθήματος επιβεβαιώθηκε.</p>
    {:else if mode==='retry'}<p role="status">Δεν επιβεβαιώθηκε η ολοκλήρωση. Μπορείς να δοκιμάσεις ξανά για το ίδιο μάθημα.</p>
    {:else if mode==='finish-denied'}<p role="status">Δεν επιβεβαιώθηκε η ολοκλήρωση. Έλεγξε ξανά αν το μάθημα είναι διαθέσιμο.</p>
    {/if}

    {#if mode==='lesson'&&lesson}
      <article aria-label="Μάθημα Ακαδημίας">
        <h3 tabindex="-1" lang={lesson.locale}>{lesson.title}</h3>
        <p class="lesson-text" lang={lesson.locale}>{lesson.body}</p>
      </article>
      <button type="button" disabled={!access} onclick={()=>act('finish')}>Ολοκλήρωση μαθήματος</button>
    {:else if mode==='retry'}
      <button type="button" disabled={!access} onclick={()=>act('finish')}>Δοκιμή ολοκλήρωσης ξανά</button>
    {:else if mode==='offered'}
      <button type="button" disabled={!access} onclick={()=>act('read')}>Συνέχεια μαθήματος</button>
    {:else if mode==='idle'||mode==='none'||mode==='unavailable'||mode==='finish-denied'}
      <button type="button" class="check" disabled={!access} onclick={()=>act('check')}>Έλεγχος διαθέσιμου μαθήματος</button>
    {/if}
  {/if}
</section>

<style>
  section,header,article{display:grid;grid-template-columns:minmax(0,1fr);gap:10px;min-width:0}
  section{height:100%;box-sizing:border-box;align-content:start;padding:clamp(14px,3cqi,22px);background:#121212;color:var(--lf-text);border:1px solid #373737;border-top:3px solid #616161;overflow-wrap:anywhere}
  header{gap:6px}
  .eyebrow{color:var(--lf-accent);font-size:13px;font-weight:700;letter-spacing:.07em}
  h2,h3,p{margin:0}
  h2,h3{line-height:1.16;scroll-margin-block:96px}
  h2{font-size:clamp(21px,4cqi,24px)}
  h3{font-size:20px}
  p{line-height:1.48}
  header p:not(.eyebrow){color:var(--lf-muted)}
  article{background:#090909;border-inline-start:2px solid var(--lf-accent);padding:14px}
  article p{white-space:pre-wrap;line-height:1.55;max-width:65ch}
  [role=status]{border-inline-start:2px solid var(--lf-accent);padding-inline-start:12px}
  button{font:inherit;font-weight:700;cursor:pointer;min-height:44px;min-width:0;padding:10px 12px;color:#0c0c0c;background:var(--lf-accent);border:1px solid var(--lf-accent);border-radius:4px;overflow-wrap:anywhere}
  button:disabled{opacity:.6;cursor:default}
  :is(button,h2,h3):focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  .check{color:var(--lf-accent);background:transparent}
  [role=status]:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
</style>
