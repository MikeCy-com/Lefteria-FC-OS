<script lang="ts">
  import {flushSync,onMount,tick} from 'svelte';
  import type {AcademyReminderPreferenceAccess} from '../academy-reminder-preference.ts';

  let {access,checkOnMount=true}:{access:AcademyReminderPreferenceAccess;checkOnMount?:boolean}=$props();
  let enabled=$state<boolean|null>(null),busy=$state(false),failed=$state(false),saving=$state(false);
  let region:HTMLElement;
  let alive=false,suspended=false,request:AbortController|null=null;

  function live(){return alive&&!suspended&&access.isCurrent()&&navigator.onLine&&document.visibilityState==='visible';}
  function clear(){request?.abort();request=null;enabled=null;busy=false;failed=false;saving=false;}
  $effect.pre(()=>{
    // Never carry a verified preference over to another access capability.
    void access;
    clear();
  });
  async function check(disable=false){
    if(!live()||request||disable&&enabled!==true)return;
    const pending=new AbortController(),exact=access;
    const followAction=region?.contains(document.activeElement);
    request=pending;busy=true;failed=false;saving=disable;
    // The gate drops its selected pathway on teardown. Check cancellation
    // before dereferencing a prop that belongs to the previous selection.
    const current=()=>request===pending&&!pending.signal.aborted&&live()&&access===exact;
    try{
      const answer=disable?(await access.disableReminder(pending.signal)?false:null):await access.preference(pending.signal);
      if(!current())return;
      enabled=answer;
      failed=answer===null;
    }catch{
      if(current()){enabled=null;failed=true;}
    }finally{
      if(request===pending){
        busy=false;saving=false;
        if(followAction&&current()){
          await tick();
          if(current()&&document.activeElement===document.body){
            const target=region.querySelector('button')??region.querySelector<HTMLElement>('[role=status]');
            target?.focus();
          }
        }
        if(request===pending)request=null;
      }
    }
  }
  onMount(()=>{
    alive=true;if(checkOnMount)void check();
    const hide=()=>flushSync(clear);
    const visibility=()=>{if(document.visibilityState!=='visible')hide();};
    const pagehide=()=>{suspended=true;hide();};
    const pageshow=(event:PageTransitionEvent)=>{if(event.persisted){suspended=false;hide();}};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',pagehide);window.addEventListener('pageshow',pageshow);
    window.addEventListener('offline',hide);window.addEventListener('online',hide);
    return()=>{
      alive=false;clear();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',pagehide);window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('offline',hide);window.removeEventListener('online',hide);
    };
  });
</script>

<section class="off-only" bind:this={region} aria-label="Υπενθυμίσεις αξιολόγησης" aria-busy={busy} data-testid="academy-reminder-opt-out">
  <div>
    <h2 tabindex="-1">Υπενθυμίσεις αξιολόγησης</h2>
    {#if busy}
      <p role="status">{saving?'Απενεργοποίηση υπενθυμίσεων…':'Έλεγχος ρύθμισης υπενθυμίσεων…'}</p>
    {:else if enabled===true}
      <p role="status">Οι υπενθυμίσεις αξιολόγησης είναι ενεργές.</p>
    {:else if enabled===false}
      <p role="status" tabindex="-1">Οι υπενθυμίσεις αξιολόγησης είναι απενεργοποιημένες.</p>
    {:else if failed}
      <p role="status">Δεν επιβεβαιώθηκε η ρύθμιση υπενθυμίσεων.</p>
    {:else}
      <p>Ο έλεγχος εμφανίζει την τρέχουσα ρύθμιση χωρίς να την αλλάξει.</p>
    {/if}
  </div>
  {#if !busy}
    {#if enabled===true}
      <button type="button" onclick={()=>void check(true)}>Απενεργοποίηση υπενθυμίσεων αξιολόγησης</button>
    {:else if enabled===null}
      <button type="button" onclick={()=>void check()}>Έλεγχος ρύθμισης υπενθυμίσεων</button>
    {/if}
  {/if}
</section>
<style>
  .off-only{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:12px;padding:16px;background:#101010;border:1px solid #373737;color:var(--lf-text);min-width:0;overflow-wrap:anywhere}
  .off-only div{flex:1 1 270px;min-width:0}
  h2{margin:0;font-size:19px;line-height:1.2;scroll-margin-block:96px}
  p{margin:5px 0 0;color:var(--lf-muted);line-height:1.45;font-size:15px}
  button{font:inherit;font-weight:700;overflow-wrap:anywhere;min-width:0;min-height:44px;max-width:100%;padding:10px 12px;border:1px solid #575757;background:#181818;color:var(--lf-text);border-radius:4px;cursor:pointer}
  :is(button,h2,p):focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
</style>
