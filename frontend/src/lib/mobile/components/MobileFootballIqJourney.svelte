<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {PassingRun,PassingHold,PassingSubmission} from '../football-iq.ts';
  import MobileFootballIqPitch from './MobileFootballIqPitch.svelte';
  import {samePractice,type OptionalPassingPractice} from '../football-iq-recommendation.ts';
  let {controller,assignmentId,unitVersionId,recommendedPractice=null,onClose}:{
    controller:MobileAuthController;assignmentId:string;unitVersionId:string;recommendedPractice?:OptionalPassingPractice|null;onClose:()=>void;
  }=$props();
  let run=$state<PassingRun|null>(null),hold=$state<PassingHold|null>(null);
  let busy=$state(true),unavailable=$state(false),failed=$state(false);
  let session:ReturnType<MobileAuthController['passingGameSession']>=null;
  let alive=false,epoch=0,requestId='',checking=false;
  const messages:Record<PassingHold,string>={
    locked:'Η άσκηση δεν έχει ξεκλειδώσει ακόμη.',
    no_approved_scenario:'Δεν υπάρχει ακόμη εγκεκριμένη άσκηση για την ενότητά σου.',
    run_in_progress:'Υπάρχει ήδη ενεργή προσπάθεια. Μια νέα προσπάθεια μπορεί να ανοίξει όταν λήξει η προηγούμενη.',
    practice_limit:'Έχεις ολοκληρώσει τις διαθέσιμες προσπάθειες για τώρα.'
  };
  function hidden():boolean{return document.visibilityState==='hidden';}
  function invalidate(){epoch++;run=null;hold=null;busy=false;failed=false;unavailable=false;checking=false;}
  function close(){invalidate();onClose();}
  async function start(){
    if(!alive||!session?.isCurrent()||hidden())return;
    const id=++epoch;
    busy=true;run=null;hold=null;failed=false;unavailable=false;
    // A network retry reuses this single request ID, not a new game attempt.
    if(!requestId)requestId=crypto.randomUUID();
    try{
      if(recommendedPractice){
        const fresh=await session.recommendation();
        if(!alive||id!==epoch||hidden()||!session.isCurrent())return;
        if(!samePractice(recommendedPractice,fresh)){unavailable=true;return;}
      }
      const data=await session.game({operation:'start',assignment_id:assignmentId,unit_version_id:unitVersionId,request_id:requestId});
      if(!alive||id!==epoch||hidden()||!session.isCurrent())return;
      if(data===null){unavailable=true;return;}
      if(data.status==='issued'){
        if(recommendedPractice&&data.scenario_version_id!==recommendedPractice.scenario_version_id){unavailable=true;return;}
        run=data;
      }
      else hold=data.status;
    }catch{if(alive&&id===epoch)failed=true;}
    finally{if(alive&&id===epoch)busy=false;}
  }
  async function revalidate(){
    const current=run,capability=session;
    if(!alive||checking||!current||!capability||hidden())return;
    if(!capability.isCurrent()||Date.now()>=Date.parse(current.expires_at)){close();return;}
    const id=epoch;checking=true;
    try{
      const data=await capability.game({operation:'read',assignment_id:assignmentId,unit_version_id:unitVersionId,run_id:current.run_id});
      if(!alive||id!==epoch||hidden())return;
      if(!capability.isCurrent()||data?.status!=='issued'||data.fingerprint!==current.fingerprint||
         data.scenario_version_id!==current.scenario_version_id||data.issued_at!==current.issued_at||
         data.expires_at!==current.expires_at||JSON.stringify(data.definition)!==JSON.stringify(current.definition)){
        invalidate();unavailable=true;
      }
    }catch{if(alive&&id===epoch){invalidate();unavailable=true;}}
    finally{if(alive&&id===epoch)checking=false;}
  }
  async function submit(request:PassingSubmission){
    const current=run,capability=session,id=epoch;
    if(!alive||hidden()||!current||!capability?.isCurrent()||request.assignment_id!==assignmentId||
      request.unit_version_id!==unitVersionId||request.run_id!==current.run_id)throw new Error('Football IQ session changed.');
    const data=await capability.submit(request);
    if(!alive||id!==epoch||hidden()||!capability.isCurrent())throw new Error('Football IQ session changed.');
    return data;
  }
  function visibility(){if(hidden())close();}
  onMount(()=>{
    alive=true;session=controller.passingGameSession();
    if(session)void start();else{busy=false;unavailable=true;}
    const unsubscribe=controller.subscribe(()=>{if(alive&&session&&!session.isCurrent())close();});
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('focus',revalidate);
    const interval=window.setInterval(()=>void revalidate(),30000);
    return()=>{alive=false;invalidate();session=null;unsubscribe();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('focus',revalidate);window.clearInterval(interval);};
  });
</script>
{#if run}
  {#key run.run_id}
    <MobileFootballIqPitch {run} {assignmentId} {unitVersionId} {submit} onClose={close}/>
  {/key}
{:else}
  <section class="game-state" aria-busy={busy} data-testid="training-football-iq">
    <h3>Football IQ</h3>
    <p class="stage">Άσκηση πάσας</p>
    {#if busy}<p role="status">Έλεγχος εγκεκριμένης άσκησης…</p>
    {:else if hold}<p role="status">{messages[hold]}</p>
    {:else if unavailable}<p role="status">Η άσκηση δεν είναι διαθέσιμη για την τρέχουσα συνεδρία.</p>
    {:else if failed}
      <p role="alert">Δεν επιβεβαιώθηκε η έναρξη της άσκησης.</p>
      <button type="button" onclick={()=>void start()}>Επανάληψη ελέγχου</button>
    {/if}
    <button type="button" onclick={close}>Επιστροφή στο μάθημα</button>
  </section>
{/if}
<style>
  .game-state{border:1px solid var(--lf-line);border-left:3px solid var(--lf-accent);background:var(--lf-bg);padding:16px;min-width:0;overflow-wrap:anywhere}
  h3{margin:0;font:700 24px/1.2 var(--lf-heading)}
  .stage{margin:0;color:var(--lf-accent);font:700 16px/1.4 var(--lf-heading)}
  p{font-size:15px;line-height:1.45}
  button{font:700 16px/1.2 var(--lf-heading);min-height:44px;min-width:44px;max-width:100%;padding:8px;border:1px solid var(--lf-brand-edge);background:var(--lf-elevated);color:inherit;cursor:pointer;touch-action:manipulation}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  button{margin:4px 4px 0 0}
  [role=alert]+button{background:var(--lf-accent);color:var(--lf-on-accent)}
</style>
