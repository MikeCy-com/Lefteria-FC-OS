<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import {createApiClient} from '../../lib/api/client.ts';
  import {createMobileAuthController} from '../../lib/mobile/controller.ts';
  import {confirmDiscardSchoolAnswers,protectSchoolAnswers} from '../../lib/mobile/navigation.ts';
  import MobileTrainingHub from '../../lib/mobile/components/MobileTrainingHub.svelte';
  import MobileAcademyAgePathwayGate from '../../lib/mobile/components/MobileAcademyAgePathwayGate.svelte';
  import MobilePersonalLearningJourney from '../../lib/mobile/components/MobilePersonalLearningJourney.svelte';
  import MobilePlayerClassrooms from '../../lib/mobile/components/MobilePlayerClassrooms.svelte';
  import MobilePlayerWeeklyQuiz from '../../lib/mobile/components/MobilePlayerWeeklyQuiz.svelte';
  import PlayerXSignIn from '../../lib/playerx/PlayerXSignIn.svelte';
  import PlayerXIntro from '../../lib/playerx/PlayerXIntro.svelte';
  import {claimIntro} from '../../lib/playerx/intro.ts';
  import PlayerXBrand from '../../lib/playerx/PlayerXBrand.svelte';
  import MembershipCenter from '../../lib/playerx/MembershipCenter.svelte';
  import ExternalLessons from '../../lib/playerx/ExternalLessons.svelte';
  import MatchPitch from '../../lib/playerx/match/MatchPitch.svelte';
  import PracticePitch from '../../lib/playerx/PracticePitch.svelte';
  import StudioAssignment from '../../lib/playerx/StudioAssignment.svelte';
  import ReadingSchool from '../../lib/playerx/ReadingSchool.svelte';
  import {SESSION,validSession,member,schoolOpen,type Member,type Subscription} from '../../lib/playerx/access.ts';
  import '../../lib/mobile/components/mobile-theme.css';
  import type {PageProps} from './$types';

  let {data}:PageProps=$props();
  let handling=$state(false);
  let identity=$state<Member|null>(null),receipt=$state<Subscription|null>(null);
  let busy=$state(true),error=$state(''),session=$state('');
  let opening=$state(false);
  let controller=$state.raw<ReturnType<typeof createMobileAuthController>|null>(null);
  type SchoolView='journey'|'classroom'|'first'|'lessons'|'reading'|'unity'|'practice'|'match';
  let view=$state<SchoolView>('journey');
  let previous:SchoolView='journey';
  let matchButton=$state<HTMLButtonElement>();
  let practiceButton=$state<HTMLButtonElement>();
  let reading=$state<{pending:()=>boolean;mayLeave:()=>boolean}>();
  let task=$state(false),answers=$state(false),quizAnswers=$state(false);
  let generation=0,checking=false;
  const canStudy=$derived(schoolOpen(identity,receipt));
  const playing=$derived((view==='practice'||view==='match')&&!error&&!!controller&&!!identity&&canStudy);
  const price=$derived(typeof receipt?.monthly_price_cents==='number'&&Number.isSafeInteger(receipt.monthly_price_cents)&&
    receipt.monthly_price_cents>=100?new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(receipt.monthly_price_cents/100):null);
  const expireText=$derived(receipt?.expires_at&&canStudy?
    new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'long'}).format(new Date(receipt.expires_at)):null);

  function clear(){
    generation++;checking=false;
    controller?.dispose();controller=null;identity=null;receipt=null;
    task=false;answers=false;quizAnswers=false;
  }
  function forget(){
    clear();session='';view='journey';
    try{sessionStorage.removeItem(SESSION);}catch{ /* Memory session only. */ }
  }
  async function logout(){
    if(reading&&!reading.mayLeave())return;
    if((answers||quizAnswers)&&!confirmDiscardSchoolAnswers())return;
    const token=session;
    forget();busy=true;error='';
    try{
      const api=createApiClient({baseUrl:location.origin});
      const result=await api.POST('/api/playerx/auth/logout',{credentials:'omit',headers:{Authorization:'Bearer '+token},
        signal:AbortSignal.timeout(10000),redirect:'error'});
      if(!result.response.ok||!result.data?.revoked)throw Error();
    }catch{error='Έγινε έξοδος στη συσκευή. Η ανάκληση στον διακομιστή δεν επιβεβαιώθηκε.';}
    finally{busy=false;}
  }
  async function validate(quiet=false){
    if(!validSession(session)||checking)return;
    const token=session;
    if(!quiet){clear();busy=true;error='';}
    const current=generation;
    checking=true;
    const active=()=>current===generation&&token===session;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'omit' as const,headers:{Authorization:'Bearer '+token},redirect:'error' as const,
      signal:AbortSignal.timeout(15000)};
    try{
      if(!controller){
        const engine=createMobileAuthController({
          baseUrl:location.origin,schoolOnly:me=>{if(active())identity=member(me);},
          storage:{readToken:()=>token,write:()=>{},clear:()=>{}},
          fetch:async(input,init)=>{
            const url=new URL(input instanceof Request?input.url:input.toString(),location.origin);
            if(!active()||url.origin!==location.origin||!(url.pathname==='/api/playerx/auth/me'||url.pathname.startsWith('/api/mobile/hub/')))
              throw Error('Invalid learning request');
            const result=await fetch(input,{...init,credentials:'omit',redirect:'error'});
            if(active()&&(result.status===401||url.pathname==='/api/playerx/auth/me'&&result.status===403)){forget();busy=false;error='Η σύνδεσή σου έληξε.';}
            return result;
          }
        });
        controller=engine;
        await engine.bootstrap();
        if(!active())return;
        if(!identity||engine.getState().status!=='authenticated')throw Error();
      }else{
        const result=await api.GET('/api/playerx/auth/me',options);
        if(!active())return;
        const fresh=member(result.data);
        if(!fresh||fresh.identity_id!==identity?.identity_id||fresh.role!==identity.role){
          if([401,403].includes(result.response.status)){forget();busy=false;error='Η σύνδεσή σου έληξε.';return;}
          throw Error();
        }
        identity=fresh;
      }
      if(identity?.role==='fan'){
        const result=await api.GET('/api/playerx/subscription',options);
        if(!active())return;
        if([401,403].includes(result.response.status)){forget();busy=false;error='Η σύνδεσή σου έληξε.';return;}
        if(!result.response.ok||!result.data||result.data.currency!=='EUR'||!Array.isArray(result.data.methods))throw Error();
        receipt=result.data;
      }
    }catch{
      if(active()){
        clear();busy=false;
        error='Δεν επιβεβαιώθηκε η πρόσβαση στη σχολή. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά.';
      }
    }finally{if(active()){busy=false;checking=false;}}
  }
  function login(token:string){
    try{sessionStorage.setItem(SESSION,token);}catch{ /* Tab memory only. */ }
    session=token;void validate();
  }
  function choose(next:typeof view){
    if(view===next||task)return;
    if(reading&&!reading.mayLeave())return;
    if(quizAnswers&&!confirmDiscardSchoolAnswers())return;
    if(next==='practice'||next==='match')previous=view;
    view=next;
  }
  async function exitPractice(){
    const restoringMatch=view==='match';
    choose(previous);
    await tick();
    if(restoringMatch)matchButton?.focus();else practiceButton?.focus();
  }
  beforeNavigate(event=>{
    opening=false;
    if(reading?.pending())protectSchoolAnswers(event,()=>reading?.mayLeave()??true);
    if(answers)protectSchoolAnswers(event,confirmDiscardSchoolAnswers);
  });
  onMount(()=>{
    let token:string|null=null;
    try{token=sessionStorage.getItem(SESSION);}catch{ /* Storage disabled. */ }
    opening=!!data.origins && claimIntro(window,validSession(token));
    if(data.origins&&validSession(token))login(token);else busy=false;
    const check=()=>{if(document.visibilityState==='visible'&&session&&!busy)void validate(true);};
    const hide=()=>{if(session){clear();busy=true;}};
    const resume=()=>{if(session)void validate();};
    const expire=setInterval(()=>{
      if(identity&&(!(Date.parse(identity.expires_at)>Date.now())||
         receipt?.status==='active'&&!schoolOpen(identity,receipt))){
        clear();void validate();
      }
    },1000);
    const refresh=setInterval(check,60000);
    window.addEventListener('pagehide',hide);
    window.addEventListener('pageshow',resume);
    document.addEventListener('visibilitychange',check);
    return()=>{
      clear();clearInterval(expire);clearInterval(refresh);
      document.removeEventListener('visibilitychange',check);
      window.removeEventListener('pagehide',hide);
      window.removeEventListener('pageshow',resume);
    };
  });
</script>

<svelte:head>
  <title>PlayerX · Σχολή Ποδοσφαίρου</title>
  <meta name="robots" content="noindex, nofollow"/>
  <meta name="referrer" content="no-referrer"/>
</svelte:head>

<div class="lf-mobile-theme playerx playerx-surface">
  {#if !data.origins}
    <main class="state"><h1><PlayerXBrand/></h1><p>Η σχολή δεν είναι διαθέσιμη ακόμη.</p></main>
  {:else if opening}
    <PlayerXIntro onfinish={()=>opening=false}/>
  {:else if busy}
    <main class="state"><PlayerXBrand/><p role="status">Έλεγχος πρόσβασης…</p></main>
  {:else if !session}
    {#if error}<p class="notice" role="alert">{error}</p>{/if}
    <PlayerXSignIn club={data.origins.club} onLogin={login}/>
  {:else}
    {#if !playing}
      <header>
        <PlayerXBrand variant="header"/>
        {#if identity?.role==='player'}<small>ΛΕΥΤΕΡΙΑ FC · Δωρεάν πρόσβαση</small>
        {:else if expireText}<small>Συνδρομή έως {expireText}</small>{/if}
        {#if identity?.school_code && /^PX-[A-F0-9]{12}$/.test(identity.school_code)}
          <small>Κωδικός μαθητή <bdi>{identity.school_code}</bdi></small>
        {/if}
        <button onclick={logout}>Έξοδος</button>
      </header>
    {/if}
    <main class="school" class:playing>
      {#if !error&&identity?.role==='fan'&&receipt&&/^PX-[A-F0-9]{12}$/.test(identity.school_code)}
        <div hidden={playing}>
          {#key session}
            <MembershipCenter {session} {receipt} code={identity.school_code} bind:handling
              onRefresh={()=>void validate(true)} onExpired={()=>{forget();busy=false;error='Η σύνδεσή σου έληξε.';}}/>
          {/key}
        </div>
      {/if}
      {#if error}
        <p role="alert">{error}</p><button onclick={()=>void validate()}>Δοκιμή ξανά</button>
      {:else if controller&&identity&&canStudy}
        {@const engine=controller}
        {#if !task&&!playing}
          <nav aria-label="Σχολή PlayerX">
            <button aria-pressed={view==='journey'} onclick={()=>choose('journey')}>Η διαδρομή μου</button>
            <button aria-pressed={view==='reading'} onclick={()=>choose('reading')}>Διάβασε το παιχνίδι</button>
            <button aria-pressed={view==='unity'} onclick={()=>choose('unity')}>Άσκηση Unity</button>
            <button aria-pressed={view==='practice'} onclick={()=>choose('practice')} bind:this={practiceButton} data-testid="playerx-practice-open">Ελεύθερο παιχνίδι</button>
            <button aria-pressed={view==='match'} onclick={()=>choose('match')} bind:this={matchButton} data-testid="playerx-match-open">Αγώνας 3D</button>
            {#if identity.role==='player'}
              <button aria-pressed={view==='classroom'} onclick={()=>choose('classroom')}>Η τάξη μου</button>
              <button aria-pressed={view==='first'} onclick={()=>choose('first')}>Πρώτη ομάδα</button>
            {:else}
              <button aria-pressed={view==='lessons'} onclick={()=>choose('lessons')}>Μαθήματα</button>
            {/if}
          </nav>
        {/if}
        {#snippet classroom(owner:'lefteria_fc'|'lefteria_fc_academy')}
          {#key owner}
            <div class="columns">
              <div>
                <MobilePersonalLearningJourney controller={engine} viewerRole="player" fixedOrganization={owner}/>
                <MobilePlayerWeeklyQuiz controller={engine} fixedOrganization={owner} onAnswers={pending=>quizAnswers=pending}/>
              </div>
              <MobilePlayerClassrooms controller={engine} fixedOrganization={owner}/>
            </div>
          {/key}
        {/snippet}
        {#if view==='practice'}
          {#key session}<PracticePitch onExit={exitPractice}/>{/key}
        {:else if view==='match'}
          {#key session}<MatchPitch onExit={exitPractice}/>{/key}
        {:else if view==='unity'}
          {#key session}<StudioAssignment {session} onExpired={()=>void validate()}/>{/key}
        {:else if view==='reading'}
          {#key session}
            <ReadingSchool bind:this={reading} {session} onExpired={()=>void validate()}/>
          {/key}
        {:else if identity.role==='player'&&view==='first'}
          {@render classroom('lefteria_fc')}
        {:else if identity.role==='player'&&data.agePathway}
          <MobileAcademyAgePathwayGate controller={engine} scopeCurrent={()=>identity?.role==='player'&&view!=='first'&&canStudy}
            onOpen={()=>choose('journey')}>
            {#snippet youth(youthLesson)}
              {#if view==='classroom'}{@render classroom('lefteria_fc_academy')}
              {:else}<MobileTrainingHub controller={engine} role="player" schoolOnly {youthLesson} onTaskActive={(open,pending)=>{task=open;answers=pending;}}/>{/if}
            {/snippet}
          </MobileAcademyAgePathwayGate>
        {:else if identity.role==='player'&&view==='classroom'}
          {@render classroom('lefteria_fc_academy')}
        {:else if identity.role==='fan'&&view==='lessons'}
          <ExternalLessons {session} onExpired={()=>void validate()}/>
        {:else}
          <MobileTrainingHub controller={engine} role={identity.role} schoolOnly onTaskActive={(open,pending)=>{task=open;answers=pending;}}/>
        {/if}
      {:else if !handling||receipt?.status!=='none'}
        <article class="app-surface">
          <h1>Συνδρομή PlayerX</h1>
          {#if receipt?.status==='parent_only'}<p>Η συνδρομή γονέα δεν καλύπτει τα μαθήματα παίκτη.</p>
          {:else if receipt?.status==='age_review_required'}<p>Η γραμματεία πρέπει πρώτα να επιβεβαιώσει την ηλικία σου.</p>
          {:else if receipt?.status==='pending'}<p>Η πληρωμή σου αναμένει επιβεβαίωση. Δεν χρειάζεται δεύτερη συναλλαγή.</p>
          {:else if receipt?.status==='past_due'}<p>Η συνδρομή σου έχει λήξει.</p>
          {:else if price}<p>Πρόγραμμα παίκτη · <b>{price} για 30 ημέρες</b></p>
          {:else}<p>Δεν υπάρχει ενεργή συνδρομή μαθητή.</p>{/if}
          {#if receipt?.status!=='pending'}
            <p>Επικοινώνησε με τη γραμματεία για έλεγχο της συνδρομής σου.</p>
            {#if receipt?.methods.includes('payabl_sandbox')}<p>Η πληρωμή με κάρτα είναι διαθέσιμη μόνο για δοκιμές.</p>{/if}
          {/if}
          {#if !identity?.school_code}<button onclick={()=>void validate()}>Ανανέωση κατάστασης</button>{/if}
        </article>
      {/if}
    </main>
  {/if}
</div>

<style>
  .playerx{min-height:100dvh;font-size:1rem}
  header,nav{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
  header{padding:4px clamp(16px,4vw,60px);background:var(--lf-bg);border-bottom:1px solid var(--lf-line)}
  .state h1{margin:0}
  b{color:var(--lf-accent)}small{font-size:.875rem;color:var(--lf-muted)}
  header button{margin-inline-start:auto}
  .school{padding:clamp(16px,4vw,60px);max-width:1600px;margin:auto}
  .school.playing{padding:0;max-width:none}
  .columns{display:grid;grid-template-columns:1.35fr 1fr;gap:24px}.columns>div{min-width:0}
  .state{display:grid;place-content:center;min-height:100dvh;text-align:center;padding:24px}
  .notice{text-align:center;background:var(--lf-accent-wash);color:var(--lf-text);margin:0;padding:16px}
  nav{margin-bottom:20px;gap:6px}
  button{font:600 1rem var(--lf-body);background:var(--lf-surface);color:var(--lf-text);padding:10px 16px;min-height:46px;cursor:pointer;border:1px solid var(--lf-line)}
  button[aria-pressed=true]{color:var(--lf-on-accent);background:var(--lf-accent)}
  article{max-width:640px;margin:auto;line-height:1.6}article h1{font:800 2rem var(--lf-heading)}
  @media(max-width:767px){.columns{grid-template-columns:1fr}header{row-gap:0}small{order:3;flex-basis:100%;margin-bottom:8px}nav button{font-size:.875rem;padding:8px;flex:1}}
</style>
