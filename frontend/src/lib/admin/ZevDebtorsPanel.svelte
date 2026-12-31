<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {debtorReport,validDebtorMonth,type DebtorReport} from './zev-debtors.ts';

  let {auth,embedded=false,initialMonth,autoLoad=false,onVerifiedMonth,onDenied}:{auth:AdminAuthController;embedded?:boolean;initialMonth?:string;autoLoad?:boolean;onVerifiedMonth?:(month:string)=>void;onDenied?:()=>void}=$props();
  const instance=$props.id();
  const heading=$derived(embedded?instance+'-debtors':'zev-debtors-title');
  let month=$state(''),report=$state.raw<DebtorReport|null>(null),busy=$state(false),error=$state('');
  let active:AbortController|undefined;
  const euros=new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'});
  const dates=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const money=(cents:number)=>euros.format(cents/100);
  function clear(){
    active?.abort();active=undefined;report=null;busy=false;error='';
  }
  async function load(offset=0){
    if(busy||!validDebtorMonth(month))return;
    const requestedMonth=month;
    const controller=new AbortController();active=controller;report=null;busy=true;error='';
    const live=()=>active===controller&&!controller.signal.aborted&&month===requestedMonth&&!document.hidden;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const result=await api.GET('/api/admin/zev/actions/debtors',{
        credentials:'same-origin',cache:'no-store',redirect:'error',
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(15000)]),
        params:{query:{month:requestedMonth,offset}}
      });
      if(!live())return;
      if(result.response.status===401||result.response.status===403){
        clear();error='Η πρόσβαση στα οικονομικά χρειάζεται επαλήθευση.';
        if(result.response.status===401)auth.invalidateSession();else void auth.bootstrap();
        onDenied?.();
        return;
      }
      const next=result.response.ok?debtorReport(result.data,requestedMonth,offset):null;
      if(!next)throw Error();
      report=next;onVerifiedMonth?.(requestedMonth);
    }catch{if(live())error='Δεν επιβεβαιώθηκε η αναλυτική αναφορά. Δοκίμασε ξανά.';}
    finally{if(active===controller){active=undefined;busy=false;}}
  }
  onMount(()=>{
    const parts=new Intl.DateTimeFormat('en-CA',{year:'numeric',month:'2-digit',timeZone:'Asia/Nicosia'}).formatToParts(new Date());
    month=embedded?(initialMonth&&validDebtorMonth(initialMonth)?initialMonth:''):
      (parts.find(p=>p.type==='year')?.value??'')+'-'+(parts.find(p=>p.type==='month')?.value??'');
    if(autoLoad&&validDebtorMonth(month)&&!document.hidden)void load();
    const hidden=()=>{if(document.hidden)clear();};
    document.addEventListener('visibilitychange',hidden);
    return()=>{document.removeEventListener('visibilitychange',hidden);clear();};
  });
</script>
<section class="admin-panel debtors" aria-labelledby={heading} aria-busy={busy} data-testid="zev-debtors-panel">
  <header class="heading"><div><p class="eyebrow">ZEV FINANCE</p><h2 id={heading}>Αναλυτικές οφειλές διδάκτρων</h2>
    <p>Ιδιωτική αναφορά ανά παίκτη από τις πραγματικές χρεώσεις της Ακαδημίας. Δεν αποθηκεύεται στη μνήμη AI.</p></div></header>
  <form class="filters" onsubmit={event=>{event.preventDefault();void load();}}>
    <label>Μήνας<input type="month" min="2020-01" max="2100-12" bind:value={month} onchange={clear} disabled={busy} required/></label>
    <button class="admin-primary" type="submit" disabled={busy||!validDebtorMonth(month)}>Προβολή οφειλών</button>
    {#if report||busy}<button class="admin-secondary" type="button" onclick={clear}>Απόκρυψη στοιχείων</button>{/if}
  </form>
  {#if busy}<p role="status">Ανάγνωση της οικονομικής καρτέλας…</p>{/if}
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if report}
    <p>Μήνας {report.month.slice(0,7)} · Παρατήρηση {dates.format(new Date(report.observed_at))}</p>
    <dl class="metrics">
      <div><dt>Ανοικτές χρεώσεις ({report.open_count})</dt><dd>{money(report.open_cents)}</dd></div>
      <div><dt>Προς έλεγχο ({report.review_count})</dt><dd>{money(report.review_cents)}</dd></div>
    </dl>
    <p>Τα ποσά προς έλεγχο δεν αποτελούν επιβεβαιωμένες οφειλές. Δεν περιλαμβάνονται εξοφλημένες, ακυρωμένες ή λοιπές χρεώσεις. Οι ανοικτές χρεώσεις μπορεί να μην έχουν ακόμη λήξει.</p>
    {#if report.rows.length}
      <div class="scroll"><table>
        <caption>Χρεώσεις {report.offset+1}–{report.offset+report.rows.length} από {report.total}</caption>
        <thead><tr><th scope="col">Παίκτης</th><th scope="col">Ημερομηνία πληρωμής</th><th scope="col">Ποσό</th><th scope="col">Κατάσταση</th></tr></thead>
        <tbody>{#each report.rows as row (row.fee_id)}
          <tr><td>{row.player_name}</td><td>{row.due_date}</td><td>{money(row.amount_cents)}</td>
            <td>{row.status==='issued'?'Ανοικτή':'Προς έλεγχο'}</td></tr>
        {/each}</tbody>
      </table></div>
    {:else}<p>Δεν υπάρχουν εγγραφές σε αυτή τη σελίδα.</p>{/if}
    <div class="filters">
      {#if report.offset>0}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>void load(Math.max(0,(report?.offset??0)-100))}>Προηγούμενη</button>{/if}
      {#if report.next_offset!==null}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>void load(report?.next_offset??0)}>Επόμενη</button>{/if}
      {#if report.next_offset===null&&report.offset+report.rows.length<report.total}<p>Το όριο σελιδοποίησης καλύφθηκε. Χρησιμοποίησε την οικονομική διαχείριση για τις υπόλοιπες εγγραφές.</p>{/if}
      <a href="/admin/finance?organization_id=lefteria_fc_academy#academy-fees">Οικονομική διαχείριση</a>
    </div>
    <p>Κάθε σελίδα είναι νέα ανάγνωση του ledger. Τα στοιχεία κρύβονται όταν απομακρυνθείς από τη σελίδα ή αλλάξεις καρτέλα.</p>
  {/if}
</section>
<style>
  .debtors{display:grid;gap:12px;min-width:0}.heading,.filters{display:flex;align-items:end;gap:12px;flex-wrap:wrap}
  .eyebrow{font-size:.7rem;letter-spacing:.13em;color:var(--admin-gold);font-weight:650}
  h2,p,dl{margin:0}h2{font:650 1.15rem/1.35 var(--admin-type)}p,dt{font-size:.875rem;line-height:1.55;color:var(--admin-muted)}
  label{display:grid;gap:5px;font-weight:600;font-size:.85rem}input{min-height:44px}
  .metrics{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}
  .metrics>div{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:12px;min-width:0}
  dd{margin:4px 0 0;font-weight:650;overflow-wrap:anywhere}
  .scroll{overflow-x:auto;max-width:100%}table{width:100%;border-collapse:collapse;font-size:.85rem;text-align:start}
  caption{text-align:start;color:var(--admin-muted);padding:8px 0}th,td{text-align:start;padding:10px;border-bottom:1px solid var(--admin-line)}
  @media(max-width:420px){.metrics{grid-template-columns:minmax(0,1fr)}}
</style>
