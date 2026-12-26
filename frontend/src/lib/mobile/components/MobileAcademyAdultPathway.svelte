<script lang="ts">
  import {flushSync,onMount,tick} from 'svelte';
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

  let heading=$state<HTMLHeadingElement>();
  async function read(event:MouseEvent){
    const trigger=event.currentTarget;
    const focusReading=document.activeElement===trigger;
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
      if(data&&focusReading){
        await tick();
        if(current()&&(document.activeElement===document.body||document.activeElement===trigger)){
          heading?.focus({preventScroll:true});
          heading?.scrollIntoView({block:'start'});
        }
      }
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
    <h2 tabindex="-1">Εκπαίδευση ενηλίκων</h2>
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
      <h3 tabindex="-1" bind:this={heading}>{lesson.title}</h3>
      <p class="text">{lesson.body}</p>
      <h4>Ισότιμη γραπτή περιγραφή</h4>
      <p class="text">{lesson.accessible_text}</p>
    </article>
  {/if}
  {#if !offline}
    <button type="button" class:secondary={!!lesson} disabled={busy||!access} onclick={read}>
      {lesson?'Έλεγχος διαθεσιμότητας':'Άνοιγμα εγκεκριμένου μαθήματος'}
    </button>
  {/if}
</section>

<style>
  section,header,article{display:grid;grid-template-columns:minmax(0,1fr);gap:10px;min-width:0}
  section{height:100%;box-sizing:border-box;align-content:start;padding:clamp(14px,3cqi,22px);background:#121212;color:var(--lf-text);border:1px solid #373737;border-top:3px solid var(--lf-accent);overflow-wrap:anywhere}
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
  h4{border-top:1px solid #3c3c3c;padding-top:12px;margin:2px 0 0;color:var(--lf-accent);font-size:16px}
  button.secondary{background:transparent;color:var(--lf-accent)}
</style>
