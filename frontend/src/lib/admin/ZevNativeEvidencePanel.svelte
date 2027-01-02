<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {nativeEvidenceBoard,nativeEvidenceDisplayStatus,nativeEvidenceStatusLabels,nativeEvidenceTime,
    type NativeEvidenceBoard,type NativeEvidenceClock} from './zev-native-evidence.ts';

  let {auth}:{auth:AdminAuthController}=$props();
  let board=$state.raw<NativeEvidenceBoard|null>(null),clock=$state.raw<NativeEvidenceClock|null>(null);
  let moment=$state.raw<NativeEvidenceClock>({wall_time:0,monotonic_time:0});
  let busy=$state(false),error=$state('');
  let active:AbortController|undefined,cutoff:ReturnType<typeof setTimeout>|undefined;
  let mounted=false,sessionGeneration:number|null=null;
  const currentSession=()=>mounted&&auth.isSessionCurrent(sessionGeneration);
  const formatter=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'medium',timeZone:'Asia/Nicosia'});
  const format=(value:string)=>formatter.format(new Date(value));
  const rows=$derived((board?.reports??[]).map(row=>({...row,display_status:board&&clock?
    nativeEvidenceDisplayStatus(row,board.read_at,clock,moment):'unconfirmed' as const})));
  const fresh=$derived(rows.filter(row=>row.display_status==='fresh').length);

  function stop(message=''){
    active?.abort();active=undefined;clearTimeout(cutoff);cutoff=undefined;
    busy=false;board=null;clock=null;error=message;
  }
  function scheduleCutoff(){
    clearTimeout(cutoff);cutoff=undefined;
    if(!board||!clock||!currentSession()||document.hidden)return;
    const effective=nativeEvidenceTime(board.read_at,clock,moment);
    if(effective===null)return;
    const deadlines=board.reports.filter(row=>nativeEvidenceDisplayStatus(row,board!.read_at,clock!,moment)==='fresh')
      .map(row=>Math.min(Date.parse(row.report.valid_until),Date.parse(board!.read_at)+60000));
    if(deadlines.length)cutoff=setTimeout(updateTime,Math.max(1,Math.min(...deadlines)-effective));
  }
  function updateTime(){
    if(!currentSession()||document.hidden){stop();return;}
    // Keep the highest observed wall time until another authenticated read.
    // A backwards wall-clock change cannot revive a previous success state.
    moment={wall_time:Math.max(moment.wall_time,Date.now()),monotonic_time:performance.now()};
    scheduleCutoff();
  }
  async function refresh(){
    if(!currentSession()||document.hidden||busy)return;
    const controller=new AbortController(),started={wall_time:Date.now(),monotonic_time:performance.now()};
    active=controller;busy=true;error='';
    const live=()=>currentSession()&&!document.hidden&&active===controller&&!controller.signal.aborted;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const result=await api.GET('/api/admin/zev/native-evidence',{credentials:'same-origin',cache:'no-store',redirect:'error',
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(12000)])});
      if(!live())return;
      if(result.response.status===401||result.response.status===403){
        stop('Η πρόσβαση χρειάζεται επαλήθευση.');
        if(result.response.status===401)auth.invalidateSession();else void auth.bootstrap();
        return;
      }
      const next=result.response.status===200?nativeEvidenceBoard(result.data):null;
      if(!next)throw Error('native_evidence_unconfirmed');
      board=next;clock=started;
      moment={wall_time:Math.max(started.wall_time,Date.now()),monotonic_time:performance.now()};
      scheduleCutoff();
    }catch{
      if(live())stop('Δεν επιβεβαιώθηκαν τα υπογεγραμμένα αποδεικτικά. Δοκίμασε ξανά.');
    }finally{
      if(currentSession()&&active===controller){active=undefined;busy=false;}
    }
  }
  onMount(()=>{
    sessionGeneration=auth.captureSessionGeneration();mounted=true;
    const unsubscribe=auth.subscribe(()=>{if(!auth.isSessionCurrent(sessionGeneration))stop();});
    const visibility=()=>{if(document.hidden)stop();else void refresh();};
    const resume=()=>{if(!document.hidden)void refresh();};
    const hide=()=>stop();
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',hide);window.addEventListener('pageshow',resume);
    const timer=setInterval(updateTime,1000);
    void refresh();
    return()=>{
      mounted=false;unsubscribe();clearInterval(timer);
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);window.removeEventListener('pageshow',resume);stop();
    };
  });
</script>

<section class="admin-panel native-evidence" aria-labelledby="zev-native-evidence-title" aria-busy={busy} data-testid="zev-native-evidence">
  <header>
    <div><p class="eyebrow">ZEV ENGINEERING · SOURCE &amp; NATIVE EVIDENCE</p>
      <h2 id="zev-native-evidence-title">Πηγαίος κώδικας και native αρχείο</h2>
      <p>Υπογεγραμμένα αποδεικτικά για το συμβόλαιο ενός αρχείου Go και την προέλευση του μεταγλωττισμένου αρχείου του.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void refresh()}>Ανανέωση αποδεικτικών</button>
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  <p>Στιγμιότυπο τελευταίας ανάγνωσης. Ανανέωσε για νεότερα αποδεικτικά· οι χρόνοι ισχύος εξακολουθούν να ελέγχονται.</p>
  {#if !board}
    <p role="status">{busy?'Έλεγχος αποδεικτικών…':'Δεν υπάρχουν επιβεβαιωμένα αποδεικτικά στην τρέχουσα ανάγνωση.'}</p>
  {:else if !board.configured}
    <p role="status">Η επαλήθευση αποδεικτικών πηγαίου κώδικα και native αρχείου δεν έχει ενεργοποιηθεί.</p>
  {:else if !rows.length}
    <p role="status">Δεν έχουν καταγραφεί αποδεικτικά για τους δικούς σου κύκλους ανάπτυξης.</p>
  {:else}
    <div class="overview" aria-live="polite">
      <p><strong data-testid="zev-native-fresh-count">{fresh}</strong> πρόσφατες επιβεβαιώσεις · {rows.length} καταγεγραμμένες αναφορές</p>
      <p>Τελευταία ανάγνωση · Κύπρος: <time datetime={board.read_at}>{format(board.read_at)}</time></p>
    </div>
    {#each rows as row (row.report.report_id)}
      {@const report=row.report}
      <details class="evidence" data-report-id={report.report_id} data-evidence-status={row.display_status}>
        <summary>
          <span><strong class:current={row.display_status==='fresh'}>{nativeEvidenceStatusLabels[row.display_status]}</strong>
            <small>PR #{report.source_pull_number} · Διόρθωση #{report.draft_pull_number} · rev {report.revision}</small></span>
          <time datetime={report.observed_at}>{format(report.observed_at)}</time>
        </summary>
        <p class="status-note">
          {#if row.display_status==='fresh'}Η πρόσφατη ανάγνωση αντιστοιχεί στον τρέχοντα κύκλο της βάσης.
          {:else if row.display_status==='superseded'}Ο τρέχων κύκλος άλλαξε. Η αναφορά διατηρείται μόνο ως ιστορικό.
          {:else if row.display_status==='expired'}Η ισχύς της αναφοράς έληξε. Τα καταγεγραμμένα αποδεικτικά παραμένουν ιστορικά.
          {:else}Η τελευταία ανάγνωση δεν αρκεί για τρέχουσα επιβεβαίωση. Απαιτείται ανανέωση.{/if}
        </p>
        <div class="proofs">
          <section aria-label="Συμβόλαιο πηγαίου κώδικα">
            <h3>Συμβόλαιο πηγαίου κώδικα</h3>
            <p>Επαληθεύτηκε το συμβόλαιο του συγκεκριμένου αρχείου Go.</p>
            <code>{report.source_path}</code>
            <small>Συμβόλαιο: <code>{report.contract_path}</code></small>
            <small>Έλεγχος: <time datetime={report.source_checked_at}>{format(report.source_checked_at)}</time></small>
          </section>
          <section aria-label="Προέλευση native αρχείου">
            <h3>Προέλευση native αρχείου</h3>
            <p>Παρατηρήθηκε η μεταγλώττιση του ίδιου πηγαίου αρχείου και επαληθεύτηκε η προέλευση του αρχείου.</p>
            <code>{report.artifact_name} · {report.artifact_size.toLocaleString('el-CY')} bytes</code>
            <small>{report.compiler_version} · {report.target_os}/{report.target_arch} · GOAMD64 {report.goamd64}</small>
            <small>Μεταγλώττιση: <time datetime={report.native_built_at}>{format(report.native_built_at)}</time></small>
          </section>
        </div>
        <p class="repair-scope">Η διόρθωση του κύκλου αφορά <code>{report.repaired_path}</code>. Ο μαθηματικός έλεγχος αφορά μόνο το παραπάνω αρχείο Go.</p>
        <dl class="facts">
          <div><dt>Κύκλος</dt><dd><code>{report.cycle_id}</code></dd></div>
          <div><dt>Commit διορθωτικού PR</dt><dd><code>{report.candidate_commit_sha}</code></dd></div>
          <div><dt>SHA-256 native αρχείου</dt><dd><code>{report.artifact_sha256}</code></dd></div>
          <div><dt>SHA-256 πηγαίου αρχείου Go</dt><dd><code>{report.source_sha256}</code></dd></div>
          <div><dt>Παρατήρηση</dt><dd><time datetime={report.observed_at}>{format(report.observed_at)}</time></dd></div>
          <div><dt>Ανώτατη ισχύς αποδεικτικών</dt><dd><time datetime={report.valid_until}>{format(report.valid_until)}</time></dd></div>
        </dl>
        <p class="limitations">Δεν έχει επαληθευτεί η ορθότητα του compiler, η σημασιολογία του μεταγλωττισμένου κώδικα ή η διορθωμένη διαδρομή του κύκλου.</p>
      </details>
    {/each}
  {/if}
  <p class="boundary">Μόνο ανάγνωση. Η πρόσφατη επιβεβαίωση αφορά την τελευταία ανάγνωση της βάσης και λήγει το αργότερο σε 60 δευτερόλεπτα χωρίς νέα ανάγνωση. Δεν αποτελεί ζωντανή κατάσταση GitHub ή λειτουργίας και δεν εξουσιοδοτεί merge, deployment ή παραγωγή.</p>
</section>

<style>
  .native-evidence{display:grid;gap:12px;min-width:0}
  header,summary{display:flex;justify-content:space-between;align-items:flex-start;gap:10px;flex-wrap:wrap}
  h2{margin:4px 0;font:650 1.15rem/1.35 var(--admin-type)}
  h3{margin:0;font:600 .88rem/1.4 var(--admin-type)}
  p,dd,small,time{color:var(--admin-muted);font-size:.82rem;line-height:1.55;margin:0}
  .eyebrow{color:var(--admin-gold);font-size:.72rem;letter-spacing:.08em;font-weight:650}
  .overview{display:grid;gap:4px}.overview strong{color:var(--admin-text)}
  .evidence{border:1px solid var(--admin-line);border-radius:8px;padding:12px;min-width:0}
  summary{cursor:pointer}summary span{display:grid;gap:3px;min-width:0}summary time{font-size:.75rem}
  summary strong{font-size:.88rem}summary .current{color:var(--admin-success-ink)}
  summary:focus-visible{outline:2px solid var(--admin-gold);outline-offset:4px;border-radius:4px}
  .evidence[open] summary{margin-bottom:10px}.status-note{margin-bottom:10px}
  .proofs,.facts{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,230px),1fr));gap:10px;margin:0}
  .proofs section,.facts div{display:grid;align-content:start;gap:5px;min-width:0;padding:10px;border:1px solid var(--admin-line);border-radius:8px}
  .proofs small{display:block}.facts{margin-top:10px}.repair-scope{margin-top:10px}
  dt{font-size:.8rem;font-weight:600}dd{margin:0;min-width:0}code{overflow-wrap:anywhere;word-break:break-word;font-size:.75rem}
  .limitations{margin-top:10px}.boundary{border-top:1px solid var(--admin-line);padding-top:10px}
  @media(max-width:480px){header button{width:100%}.proofs,.facts{grid-template-columns:1fr}}
</style>
