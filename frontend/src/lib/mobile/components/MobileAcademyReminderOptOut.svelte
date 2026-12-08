<script lang="ts">
  import {flushSync,onMount} from 'svelte';
  import type {AcademyReminderPreferenceAccess} from '../academy-reminder-preference.ts';

  let {access,checkOnMount=true}:{access:AcademyReminderPreferenceAccess;checkOnMount?:boolean}=$props();
  let enabled=$state<boolean|null>(null),busy=$state(false),failed=$state(false);
  let alive=false,suspended=false,request:AbortController|null=null;

  function live(){return alive&&!suspended&&access.isCurrent()&&navigator.onLine&&document.visibilityState==='visible';}
  function clear(){request?.abort();request=null;enabled=null;busy=false;failed=false;}
  async function check(disable=false){
    if(!live()||request||disable&&enabled!==true)return;
    const pending=new AbortController();
    request=pending;busy=true;failed=false;
    const current=()=>live()&&!pending.signal.aborted&&request===pending;
    try{
      const answer=disable?(await access.disableReminder(pending.signal)?false:null):await access.preference(pending.signal);
      if(!current())return;
      enabled=answer;
      failed=answer===null;
    }finally{
      if(request===pending){request=null;busy=false;}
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

<section class="off-only" aria-label="Υπενθυμίσεις αξιολόγησης" data-testid="academy-reminder-opt-out">
  {#if busy}<p role="status">Έλεγχος ρύθμισης υπενθυμίσεων…</p>
  {:else if enabled===true}
    <button type="button" onclick={()=>void check(true)}>Απενεργοποίηση υπενθυμίσεων αξιολόγησης</button>
  {:else if enabled===false}<p role="status">Οι υπενθυμίσεις αξιολόγησης είναι απενεργοποιημένες.</p>
  {:else}
    {#if failed}<p role="status">Δεν επιβεβαιώθηκε η ρύθμιση υπενθυμίσεων.</p>{/if}
    <button type="button" onclick={()=>void check()}>Έλεγχος ρύθμισης υπενθυμίσεων</button>
  {/if}
</section>

<style>
  .off-only{margin-block:12px}
  p,button{font:inherit;overflow-wrap:anywhere}
  button{min-height:44px;max-width:100%;padding:.55rem .8rem}
</style>
