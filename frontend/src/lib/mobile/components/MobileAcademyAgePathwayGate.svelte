<script lang="ts">
  import {flushSync,onMount,type Snippet} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {AcademyAgeSelection,AcademyAgeSession} from '../academy-age-pathway.ts';
  import MobileAcademyReminderOptOut from './MobileAcademyReminderOptOut.svelte';
  import type {AcademyYouthLessonAccess} from '../academy-youth-lesson.ts';
  import MobileAcademyAdultPathway from './MobileAcademyAdultPathway.svelte';
  import MobileAcademyYouthContinuation from './MobileAcademyYouthContinuation.svelte';

  let {controller,scopeCurrent,youth,onOpen,compact=false}:{
    controller:MobileAuthController;scopeCurrent:()=>boolean;youth:Snippet<[AcademyYouthLessonAccess]>;
    onOpen:()=>void|Promise<void>;compact?:boolean;
  }=$props();
  let selected=$state<AcademyAgeSelection|null>(null);
  let busy=$state(false), denied=$state(false), offline=$state(false);
  let bound:AcademyAgeSession|null=null, request:AbortController|null=null;
  let alive=false,suspended=false,epoch=0;
  // No client DOB is consulted. A civil-day change only invalidates an
  // existing display, so overnight open tabs require a fresh server answer.
  const day=new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'});
  const civilDay=()=>day.format(new Date());
  let checkedDay:string|null=null;
  let pathways=$state<HTMLDivElement>();

  function jumpTo(section:'adult'|'continuation'|'reminders'){
    if(!scopeCurrent()||!bound?.isCurrent())return;
    const heading=pathways?.querySelector<HTMLElement>('[data-path="'+section+'"] h2');
    heading?.focus({preventScroll:true});
    heading?.scrollIntoView({block:'start'});
  }

  function clear(){
    epoch++;request?.abort();request=null;bound=null;checkedDay=null;
    selected=null;busy=false;denied=false;
  }
  function hide(){clear();flushSync();}
  async function check(){
    if(!alive||suspended||!scopeCurrent()||document.visibilityState!=='visible'||!navigator.onLine)return;
    const session=controller.academyAgePathwaySession();
    clear();
    if(!session){denied=true;return;}
    const pending=new AbortController(),id=epoch,today=civilDay();
    request=pending;bound=session;checkedDay=today;busy=true;
    const live=()=>alive&&!suspended&&scopeCurrent()&&epoch===id&&checkedDay===today&&civilDay()===today&&
      document.visibilityState==='visible'&&navigator.onLine;
    try{
      const answer=await session.read(pending.signal,live);
      if(!live()||!session.isCurrent()||pending.signal.aborted)return;
      if(answer?.status==='youth'||answer?.status==='adult')selected=answer;
      else denied=true;
    }finally{
      if(request===pending){
        if(!live()||!session.isCurrent()||pending.signal.aborted)clear();
        else {request=null;busy=false;}
      }
    }
  }
  onMount(()=>{
    alive=true;offline=!navigator.onLine;
    const forget=controller.subscribe(()=>{if(bound&&!bound.isCurrent())hide();});
    const visibility=()=>{if(document.visibilityState!=='visible')hide();};
    const pagehide=()=>{suspended=true;hide();};
    const pageshow=(event:PageTransitionEvent)=>{if(event.persisted){suspended=false;hide();}};
    const network=()=>{offline=!navigator.onLine;hide();};
    const timer=window.setInterval(()=>{
      if(checkedDay!==null&&checkedDay!==civilDay())hide();
    },15_000);
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',pagehide);window.addEventListener('pageshow',pageshow);
    window.addEventListener('offline',network);window.addEventListener('online',network);
    void check();
    return()=>{
      alive=false;clear();forget();window.clearInterval(timer);
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',pagehide);window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('offline',network);window.removeEventListener('online',network);
    };
  });
</script>

{#if selected?.status==='youth'}
  {@render youth(selected.access)}
{:else if selected?.status==='adult'&&!compact}
  <div class="pathways" bind:this={pathways}>
    <div class="shortcuts" role="group" aria-label="Μετάβαση στην ενότητα">
      <button type="button" onclick={()=>jumpTo('adult')}>Μάθημα 18+</button>
      <button type="button" onclick={()=>jumpTo('continuation')}>Συνέχεια</button>
      <button type="button" onclick={()=>jumpTo('reminders')}>Υπενθυμίσεις</button>
    </div>
    <div class="lessons">
      <div data-path="adult"><MobileAcademyAdultPathway access={selected.access}/></div>
      <div data-path="continuation"><MobileAcademyYouthContinuation access={selected.continuation}/></div>
    </div>
    <div data-path="reminders">
      <MobileAcademyReminderOptOut access={selected.reminderPreference} checkOnMount={false}/>
    </div>
  </div>
{:else}
  <section class="app-surface pathway-entry" aria-label="Training Hub" data-testid="academy-age-pathway">
    {#if selected?.status==='adult'}
      <h2>Training Hub · 18+</h2>
      <p>Football IQ και αθλητική ψυχολογία για ενήλικες.</p>
      <button type="button" class="primary" onclick={()=>void onOpen()}>Άνοιγμα Training Hub</button>
    {:else if offline}<h2>Training Hub</h2><p role="status">Ο έλεγχος πρόσβασης χρειάζεται σύνδεση στο διαδίκτυο.</p>
    {:else if busy}<p role="status">Επαλήθευση πρόσβασης στο Training Hub…</p>
    {:else}
      <h2>Πρόσβαση στο Training Hub</h2>
      <p role="status">{denied?'Δεν επιβεβαιώθηκε διαθέσιμη διαδρομή.':'Η πρόσβαση χρειάζεται νέο έλεγχο.'}</p>
      <button type="button" onclick={()=>void check()}>Έλεγχος πρόσβασης</button>
    {/if}
  </section>
{/if}

<style>
  .pathways,.lessons,.pathway-entry{display:grid;grid-template-columns:minmax(0,1fr);gap:12px;min-width:0}
  .pathways{container-type:inline-size}
  .shortcuts{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:5px}
  button{min-height:44px;min-width:0;background:#141414;color:var(--lf-text);font:inherit;font-weight:700;border:1px solid #444;border-radius:4px;padding:8px;overflow-wrap:anywhere;cursor:pointer}
  .shortcuts button{font-size:14px;padding-inline:3px}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  .shortcuts button:hover{color:var(--lf-accent);border-color:var(--lf-accent)}
  .pathway-entry{background:#121212;border:1px solid var(--lf-line);border-inline-start:3px solid var(--lf-accent);padding:16px}
  .pathway-entry button{justify-self:start;background:var(--lf-accent);color:#101010;border:0;padding:10px 16px}
  h2,p{margin:0;overflow-wrap:anywhere}h2{font-size:21px;line-height:1.2}
  @container (min-width:680px){
    .lessons{grid-template-columns:repeat(2,minmax(0,1fr))}
    .shortcuts{justify-self:start;grid-template-columns:repeat(3,auto)}
    .shortcuts button{padding-inline:20px}
  }
</style>
