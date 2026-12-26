<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {passingActivity,type PassingHistory} from '../football-iq-history.ts';
  let {controller,onClose}:{controller:MobileAuthController;onClose:()=>void}=$props();
  let history=$state<PassingHistory|null>(null),busy=$state(true),unavailable=$state(false),failed=$state(false);
  let page=$state(0);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['passingGameSession']>=null;
  const totals=$derived(history?passingActivity(history):null);
  const pageSize=5;
  const pageCount=$derived(Math.max(1,Math.ceil((history?.samples.length??0)/pageSize)));
  const visibleSamples=$derived(history?.samples.slice(page*pageSize,(page+1)*pageSize)??[]);
  let samplesHeading:HTMLHeadingElement|undefined=$state();
  async function changePage(next:number){
    if(!history||busy||next<0||next>=pageCount)return;
    page=next;
    await tick();
    if(alive&&!hidden()&&session?.isCurrent())samplesHeading?.focus();
  }
  function hidden():boolean{return document.visibilityState==='hidden';}
  function invalidate(){epoch++;history=null;busy=false;unavailable=false;failed=false;}
  function close(){invalidate();onClose();}
  async function refresh(){
    if(!alive||hidden())return;
    invalidate();const id=epoch,capability=session;
    if(!capability?.isCurrent()){unavailable=true;return;}
    busy=true;
    try{
      const data=await capability.history();
      if(!alive||id!==epoch||hidden()||!capability.isCurrent())return;
      if(data===null){unavailable=true;return;}
      history=data;page=Math.min(page,Math.max(0,Math.ceil(data.samples.length/pageSize)-1));
    }catch{if(alive&&id===epoch)failed=true;}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function focus(){if(!busy&&!hidden())void refresh();}
  function visibility(){if(hidden())close();}
  onMount(()=>{
    alive=true;session=controller.passingGameSession();void refresh();
    const unsubscribe=controller.subscribe(()=>{if(alive&&session&&!session.isCurrent())close();});
    document.addEventListener('visibilitychange',visibility);window.addEventListener('focus',focus);
    const interval=window.setInterval(focus,30000);
    return()=>{alive=false;invalidate();session=null;unsubscribe();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('focus',focus);window.clearInterval(interval);};
  });
</script>
<section class="progress" data-testid="football-iq-progress" aria-busy={busy}>
  <header><div><p class="kicker">FOOTBALL IQ · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ</p><h2>Η πρόοδός μου</h2></div>
    <button type="button" onclick={close}>Πίσω στο Training Hub</button></header>
  {#if busy}<p role="status">Επαλήθευση προσωπικής προόδου…</p>
  {:else if unavailable}<p role="status">Η προσωπική πρόοδος δεν είναι διαθέσιμη για την τρέχουσα συνεδρία.</p>
  {:else if failed}<p role="alert">Δεν επιβεβαιώθηκαν τα στοιχεία προόδου. Δοκίμασε ξανά.</p>
  {:else if history&&totals}
    <p>Τελευταίες {history.window_days} ημέρες · Έως {history.sample_limit} πρόσφατες ολοκληρωμένες προσπάθειες</p>
    <div class="summary" data-testid="football-iq-progress-summary">
      <div><span>Προσπάθειες</span><strong>{totals.attempts}</strong></div>
      <div><span>Ευκαιρίες πάσας</span><strong>{totals.opportunities}</strong></div>
      <div><span>Ολοκληρωμένες πάσες</span><strong>{totals.received}</strong></div>
    </div>
    {#if !history.samples.length}<p>Δεν έχεις ακόμη επιβεβαιωμένες προσπάθειες. Παίξε μια εγκεκριμένη άσκηση για να ξεκινήσεις.</p>
    {:else}
      <h3 tabindex="-1" bind:this={samplesHeading}>Πρόοδος ανά έκδοση άσκησης
        <span>{page*pageSize+1}–{page*pageSize+visibleSamples.length} από {history.samples.length}</span>
      </h3>
      <p class="note">Οι διαφορετικές εκδόσεις δεν συγκρίνονται μεταξύ τους. Οι αριθμοί αφορούν μόνο το ψηφιακό παιχνίδι.</p>
      <div class="samples">
      {#each visibleSamples as sample,index (sample.scenario_version_id)}
        <article class="sample" data-testid="football-iq-progress-sample">
          <h4>Έκδοση άσκησης {page*pageSize+index+1}</h4>
          <p>{sample.completed_runs} {sample.completed_runs===1?'προσπάθεια':'προσπάθειες'} ·
            {sample.opportunities} {sample.opportunities===1?'ευκαιρία πάσας':'ευκαιρίες πάσας'} ·
            {sample.received} {sample.received===1?'ολοκληρωμένη':'ολοκληρωμένες'}</p>
          {#if sample.evidence_status==='sufficient'&&sample.decision_percent!==null&&sample.execution_percent!==null}
            <div class="metric"><label>Αποφάσεις πάσας <strong>{sample.decision_percent}%</strong>
              <meter min="0" max="100" value={sample.decision_percent}>{sample.decision_percent}%</meter></label></div>
            <div class="metric"><label>Εκτέλεση πάσας <strong>{sample.execution_percent}%</strong>
              <meter min="0" max="100" value={sample.execution_percent}>{sample.execution_percent}%</meter></label></div>
          {:else}
            <p class="notice" data-testid="football-iq-progress-insufficient">Χρειάζονται περισσότερες ευκαιρίες για σύνοψη.</p>
            <p class="note">Τουλάχιστον 5 ευκαιρίες πάσας σε 2 ολοκληρωμένες προσπάθειες της ίδιας έκδοσης.</p>
          {/if}
        </article>
      {/each}
      </div>
      {#if pageCount>1}<nav class="pages" aria-label="Σελίδες εκδόσεων άσκησης"><button type="button" disabled={page===0} onclick={()=>void changePage(page-1)}>Προηγούμενη</button>
        <span>{page+1} / {pageCount}</span><button type="button" disabled={page+1===pageCount} onclick={()=>void changePage(page+1)}>Επόμενη</button></nav>{/if}
    {/if}
    <p class="note">Δεν είναι βαθμολογία πραγματικού αγώνα, αξιολόγηση από προπονητή ή κριτήριο επιλογής ομάδας.</p>
  {/if}
  {#if !busy}<button type="button" onclick={()=>void refresh()}>Ανανέωση προόδου</button>{/if}
</section>
<style>
  .progress{min-width:0;margin:16px 0;padding-top:16px;border-top:1px solid var(--lf-line);overflow-wrap:anywhere;container-type:inline-size}
  header,h3,.pages{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:8px}
  h2,h3,h4{margin:0;font:700 22px/1.2 var(--lf-heading)}
  h2{font-size:26px}h3{margin-top:20px;scroll-margin-block:96px}h4{font-size:18px}
  p{font-size:15px;line-height:1.45;margin:10px 0}
  .kicker{color:var(--lf-accent);letter-spacing:.06em;font:700 13px/1.4 var(--lf-heading);margin:0}
  .summary{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));border-block:1px solid var(--lf-line);background:var(--lf-bg)}
  .summary div{display:flex;flex-direction:column-reverse;justify-content:end;gap:6px;min-width:0;padding:14px}
  .summary div+div{border-left:1px solid var(--lf-line)}
  .summary span,.note,h3 span{font:400 14px/1.4 var(--lf-body);color:var(--lf-muted)}
  .summary strong{font:700 32px/1 var(--lf-heading);color:var(--lf-accent)}
  .samples{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr));gap:10px}
  .sample{min-width:0;padding:14px;border:1px solid var(--lf-line);background:var(--lf-bg)}
  .notice,.metric strong{color:var(--lf-accent);font-weight:700}
  .metric label{font-size:15px;display:grid;grid-template-columns:1fr auto;align-items:center;gap:4px 10px}
  .metric+.metric{margin-top:12px}
  meter{display:block;grid-column:1/-1;width:100%;height:14px;accent-color:var(--lf-accent)}
  meter::-webkit-meter-bar{background:var(--lf-elevated);border:0;border-radius:0}
  meter::-webkit-meter-optimum-value{background:var(--lf-accent)}
  meter::-moz-meter-bar{background:var(--lf-accent)}
  .pages{margin-block:14px;font-variant-numeric:tabular-nums}
  button{font:700 16px/1.2 var(--lf-heading);min-height:44px;min-width:44px;max-width:100%;padding:8px;border:1px solid var(--lf-brand-edge);background:var(--lf-elevated);color:inherit;cursor:pointer;touch-action:manipulation}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  h3:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  @container(max-width:390px){
    .summary{grid-template-columns:1fr}
    .summary div{flex-direction:row;align-items:center;justify-content:space-between;padding:8px 12px}
    .summary div+div{border-left:0;border-top:1px solid var(--lf-line)}
    .summary strong{font-size:24px}
  }
</style>
