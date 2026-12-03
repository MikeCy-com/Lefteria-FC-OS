<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {matchesPractice,samePractice,type OptionalPassingPractice} from '../football-iq-recommendation.ts';
  let {controller,assignmentId,unitVersionId,onPractice}:{
    controller:MobileAuthController;assignmentId:string;unitVersionId:string;onPractice:(r:OptionalPassingPractice)=>void;
  }=$props();
  let practice=$state<OptionalPassingPractice|null>(null),busy=$state(false),notice=$state(false);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['passingGameSession']>=null;
  function hidden():boolean{return document.visibilityState==='hidden';}
  function clear(){epoch++;practice=null;busy=false;notice=false;}
  async function check(open=false){
    const previous=practice,capability=session;
    if(!alive||hidden()||!capability?.isCurrent())return;
    if(open&&!previous)return;
    clear();const id=epoch;busy=true;
    try{
      const data=await capability.recommendation();
      if(!alive||id!==epoch||hidden()||!capability.isCurrent())return;
      if(!matchesPractice(data,assignmentId,unitVersionId)){notice=open;return;}
      if(open&&previous){
        if(!samePractice(previous,data)){practice=data;notice=true;return;}
        onPractice(data);return;
      }
      practice=data;
    }catch{if(alive&&id===epoch)notice=open;}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function focus(){if(!busy&&!hidden())void check();}
  function visibility(){if(hidden())clear();else void check();}
  onMount(()=>{
    alive=true;session=controller.passingGameSession();void check();
    const unsubscribe=controller.subscribe(()=>{if(alive&&session&&!session.isCurrent())clear();});
    window.addEventListener('focus',focus);document.addEventListener('visibilitychange',visibility);
    const interval=window.setInterval(focus,30000);
    return()=>{alive=false;clear();session=null;unsubscribe();window.removeEventListener('focus',focus);
      document.removeEventListener('visibilitychange',visibility);window.clearInterval(interval);};
  });
</script>
{#if practice||notice}
  <section class="recommendation" data-testid="football-iq-recommendation" aria-busy={busy}>
    {#if practice}
      <p class="kicker">FOOTBALL IQ · ΠΡΟΣΩΠΙΚΗ ΕΞΑΣΚΗΣΗ</p>
      <h3>{practice.focus==='passing_decisions'?'Δοκίμασε διαφορετικές επιλογές πάσας':'Εξασκήσου στην αποφυγή ανακοπών'}</h3>
      <p>{practice.focus==='passing_decisions'?'Σήκωσε το βλέμμα, δες τις ελεύθερες γραμμές πάσας και επίλεξε πότε θα πασάρεις.':'Δες πώς κινούνται οι αντίπαλοι και αναζήτησε χώρο πριν την πάσα.'}</p>
      <p class="note">Προαιρετική εξάσκηση με βάση τις πρόσφατες προσπάθειες στο παιχνίδι. Δεν αλλάζει τη βαθμολογία ή τη σειρά μαθημάτων σου.</p>
      <button type="button" disabled={busy} data-testid="football-iq-recommended-start" onclick={()=>void check(true)}>Άνοιγμα προτεινόμενης άσκησης</button>
    {/if}
    {#if notice}<p role="status">Η πρόταση άλλαξε ή δεν είναι διαθέσιμη. Μπορείς να συνεχίσεις το μάθημά σου.</p>{/if}
  </section>
{/if}
<style>
  .recommendation{padding:14px;border:1px solid #e4bd67;border-radius:12px;margin:12px 0;min-width:0;background:#25251e}
  .kicker{color:#e4bd67;font-size:11px;font-weight:700;letter-spacing:.08em}h3{margin:8px 0;font-size:18px}
  p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}.note{font-size:12px;color:#c5c5c5}
  button{font:inherit;font-weight:700;min-height:44px;max-width:100%;padding:10px 14px;border:1px solid #e4bd67;border-radius:8px;background:#e4bd67;color:#171717;cursor:pointer}
  button:disabled{opacity:.5;cursor:default}
</style>
