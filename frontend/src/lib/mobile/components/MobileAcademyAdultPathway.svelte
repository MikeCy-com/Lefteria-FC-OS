<script lang="ts">
  import {flushSync,onMount} from 'svelte';
  import {readAcademyAdultLesson,type AcademyAdultLesson,type AcademyAdultPathwayAccess} from '../academy-adult-pathway.ts';

  let {access}:{access:AcademyAdultPathwayAccess|null}=$props();
  let lesson=$state<AcademyAdultLesson|null>(null);
  let busy=$state(false), unavailable=$state(false), offline=$state(false);
  let suspended=false, alive=false, generation=0, controller:AbortController|null=null;

  function reset(){
    generation++;
    controller?.abort();
    controller=null;lesson=null;busy=false;unavailable=false;
  }

  // Prop replacement also discards any approved content from the old session.
  $effect.pre(()=>{
    const exact=access;
    reset();
    // Some subscriptions notify as they attach. The initial effect already
    // clears the shell synchronously; subsequent invalidation flushes the DOM
    // immediately, even when the parent retains the same capability object.
    let subscribing=true;
    const unsubscribe=exact?.subscribe(()=>{
      reset();
      if(!subscribing)flushSync();
    });
    subscribing=false;
    return unsubscribe;
  });

  async function read(){
    const exact=access;
    if(!alive||suspended||busy||!exact||!exact.isCurrent()||
      document.visibilityState!=='visible'||!navigator.onLine) return;
    reset();
    const id=generation;
    const pending=new AbortController();
    controller=pending;
    const liveView=()=>alive&&!suspended&&access===exact&&generation===id&&
      document.visibilityState==='visible'&&navigator.onLine;
    const current=()=>!pending.signal.aborted&&liveView()&&exact.isCurrent();
    busy=true;
    try{
      const data=await readAcademyAdultLesson(exact,pending.signal,liveView);
      if(!current())return;
      lesson=data;unavailable=data===null;
    } catch { if(current()) unavailable=true; }
    finally{
      if(controller===pending){
        if(!current())reset();
        else {controller=null;busy=false;}
      }
    }
  }

  onMount(()=>{
    alive=true;offline=!navigator.onLine;
    const hide=()=>{flushSync(reset);};
    const visibility=()=>{if(document.visibilityState!=='visible')hide();};
    const pagehide=()=>{suspended=true;hide();};
    const pageshow=(event:PageTransitionEvent)=>{if(event.persisted){suspended=false;hide();}};
    const network=()=>{flushSync(()=>{offline=!navigator.onLine;reset();});};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',pagehide);window.addEventListener('pageshow',pageshow);
    window.addEventListener('offline',network);window.addEventListener('online',network);
    return()=>{
      alive=false;reset();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',pagehide);window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('offline',network);window.removeEventListener('online',network);
    };
  });
</script>

<section class="adult-pathway" aria-label="Εκπαίδευση ενηλίκων" lang="el" aria-busy={busy} data-testid="academy-adult-pathway">
  <header>
    <p class="eyebrow">TRAINING HUB · 18+</p>
    <h2>Εκπαίδευση ενηλίκων</h2>
    <p>Football IQ και αθλητική ψυχολογία.</p>
  </header>
  {#if offline}
    <p role="status">Είσαι εκτός σύνδεσης. Μόλις συνδεθείς ξανά, μπορείς να ανοίξεις το μάθημα.</p>
  {:else if busy}
    <p role="status">Ελέγχεται η πρόσβαση…</p>
  {:else if unavailable}
    <p role="status">Δεν επιβεβαιώθηκε διαθέσιμο μάθημα αυτή τη στιγμή.</p>
  {/if}
  {#if lesson}
    <article aria-label="Εγκεκριμένο μάθημα" lang={lesson.locale}>
      <h3>{lesson.title}</h3>
      <p class="text">{lesson.body}</p>
      <h4>Ισότιμη γραπτή περιγραφή</h4>
      <p class="text">{lesson.accessible_text}</p>
    </article>
  {/if}
  {#if !offline}
    <button type="button" disabled={busy||!access} onclick={read}>
      {lesson?'Έλεγχος διαθεσιμότητας':'Άνοιγμα εγκεκριμένου μαθήματος'}
    </button>
  {/if}
</section>

<style>
  .adult-pathway,header,article{display:grid;min-width:0;gap:.7rem}
  .adult-pathway{padding:1rem}
  .eyebrow{font-size:.75rem;letter-spacing:.08em;font-weight:700}
  h2,h3,h4,p{margin:0;overflow-wrap:anywhere}
  .text{white-space:pre-wrap;line-height:1.55}
  article{border-inline-start:2px solid currentColor;padding-inline-start:.85rem}
  button{font:inherit;min-height:44px;max-width:100%;justify-self:start;text-align:start;padding:.55rem .8rem}
</style>
