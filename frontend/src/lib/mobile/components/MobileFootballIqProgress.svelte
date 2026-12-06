<script lang="ts">
  import {onMount} from 'svelte';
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
      <h3>Πρόοδος ανά έκδοση άσκησης</h3>
      <p class="note">Οι διαφορετικές εκδόσεις δεν συγκρίνονται μεταξύ τους. Οι αριθμοί αφορούν μόνο το ψηφιακό παιχνίδι.</p>
      {#each visibleSamples as sample,index (sample.scenario_version_id)}
        <article class="sample" data-testid="football-iq-progress-sample">
          <h4>Έκδοση άσκησης {page*pageSize+index+1}</h4>
          <p>{sample.completed_runs} προσπάθειες · {sample.opportunities} ευκαιρίες πάσας · {sample.received} ολοκληρωμένες</p>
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
      {#if pageCount>1}<div class="pages"><button type="button" disabled={page===0} onclick={()=>page--}>Προηγούμενη</button>
        <span>{page+1} / {pageCount}</span><button type="button" disabled={page+1===pageCount} onclick={()=>page++}>Επόμενη</button></div>{/if}
    {/if}
    <p class="note">Δεν είναι βαθμολογία πραγματικού αγώνα, αξιολόγηση από προπονητή ή κριτήριο επιλογής ομάδας.</p>
  {/if}
  {#if !busy}<button type="button" onclick={()=>void refresh()}>Ανανέωση προόδου</button>{/if}
</section>
<style>
  .progress{min-width:0;margin:16px 0;border-top:1px solid var(--lf-brand-edge);padding-top:16px}
  header{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:flex-start;gap:8px}h2,h3,h4{margin:8px 0}p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}
  .kicker{color:var(--lf-accent);letter-spacing:.08em;font-size:11px;font-weight:700}
  .summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,125px),1fr));gap:8px}
  .summary div,.sample{min-width:0;padding:12px;border:1px solid var(--lf-brand-edge);border-radius:10px}
  .summary span,.summary strong{display:block}.summary span,.note{font-size:12px;color:#c5c5c5}.summary strong{font-size:26px;margin-top:8px}
  .sample{margin:10px 0}.notice{font-weight:600;color:#f0d08a}.metric{margin:12px 0}.metric strong{float:right}
  meter{display:block;width:100%;height:14px;accent-color:var(--lf-accent)}.pages{display:flex;flex-wrap:wrap;gap:8px;align-items:center}
  button{font:inherit;min-height:44px;max-width:100%;padding:10px 14px;border:1px solid #777;border-radius:8px;background:var(--lf-elevated);color:inherit;cursor:pointer}
  button:disabled{opacity:.5;cursor:default}
</style>
