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
  <MobileAcademyAdultPathway access={selected.access}/>
  <MobileAcademyYouthContinuation access={selected.continuation}/>
  <MobileAcademyReminderOptOut access={selected.reminderPreference} checkOnMount={false}/>
{:else}
  <section class="app-surface pathway-entry" aria-label="Training Hub" data-testid="academy-age-pathway">
    {#if selected?.status==='adult'}
      <h2>Training Hub</h2>
      <p>Football IQ και αθλητική ψυχολογία για ενήλικες.</p>
      <button type="button" class="primary" onclick={()=>void onOpen()}>Άνοιγμα Training Hub</button>
    {:else if offline}<p role="status">Ο έλεγχος πρόσβασης χρειάζεται σύνδεση στο διαδίκτυο.</p>
    {:else if busy}<p role="status">Επαλήθευση πρόσβασης στο Training Hub…</p>
    {:else}
      <p role="status">{denied?'Δεν επιβεβαιώθηκε διαθέσιμη διαδρομή.':'Η πρόσβαση χρειάζεται νέο έλεγχο.'}</p>
      <button type="button" onclick={()=>void check()}>Έλεγχος πρόσβασης</button>
    {/if}
  </section>
{/if}

<style>
  .pathway-entry{display:grid;gap:.55rem;padding:1rem;min-width:0}
  h2,p{margin:0;overflow-wrap:anywhere}
  button{font:inherit;min-height:44px;max-width:100%;justify-self:start;text-align:start;padding:.55rem .8rem}
</style>
