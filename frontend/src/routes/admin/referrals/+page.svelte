<script lang="ts">
 import {getContext,untrack} from 'svelte';
 import {browser} from '$app/env';
 import {goto} from '$app/navigation';
 import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
 import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
 import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
 import AdminCrmWorkspaceNav from '../../../lib/admin/AdminCrmWorkspaceNav.svelte';
 import {canReadAcademyReferrals,validReferralReport,referralSummary,referralStatuses,type ReferralStatus,type ReferralReport} from '../../../lib/admin/academy-referral-report.ts';
 const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
 const permitted=$derived($auth.status==='authenticated'&&!!$auth.session&&canReadAcademyReferrals($auth.session.user.role,$auth.session.user.permissions,$auth.session.user.organizations.map(o=>o.id)));
 const labels:Record<ReferralStatus,string>={new:'Νέες',contacted:'Έγινε επικοινωνία',trial_booked:'Δοκιμαστική προπόνηση',registered:'Εγγεγραμμένοι',lost:'Χωρίς συνέχεια'};
 let report=$state<ReferralReport|null>(null),loading=$state(false),error=$state(''),refresh=$state(0),search=$state(''),offset=$state(0);
 const summary=$derived(report?referralSummary(report):null);
 let order=$state('count'),searchBox=$state<HTMLInputElement>();
 const query=$derived(search.trim().toLocaleLowerCase('el-CY'));
 const filtered=$derived((report?.counts_by_partner_slug??[])
  .filter(row=>!query||(row.partner_slug??'Χωρίς κωδικό').toLocaleLowerCase('el-CY').includes(query))
  .sort((a,b)=>(order==='count'?b.count-a.count:0)||(a.partner_slug??'').localeCompare(b.partner_slug??'','el-CY',{numeric:true})));
 const rows=$derived(filtered.slice(offset,offset+25));
 $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
 $effect(()=>{
  const actor=$auth.session?.user.id,allowed=permitted;void refresh;
  report=null;error='';loading=false;offset=0;
  if(!browser||!actor||!allowed)return;
  const abort=new AbortController();loading=true;
  untrack(()=>void(async()=>{
   try{
    const response=await fetch('/api/admin/crm/academy/leads/referrals/report?organization_id=lefteria_fc_academy',{credentials:'same-origin',cache:'no-store',signal:abort.signal,headers:{Accept:'application/json'}});
    if(abort.signal.aborted||$auth.session?.user.id!==actor||!permitted)return;
    if(response.status===401){auth.invalidateSession();return;}
    if(response.status===403){void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');}
    if(!response.ok)throw Error('Η αναφορά δεν είναι διαθέσιμη.');
    const raw:unknown=await response.json();
    if(!validReferralReport(raw))throw Error('Τα σύνολα της αναφοράς δεν επαληθεύτηκαν.');
    if(!abort.signal.aborted&&$auth.session?.user.id===actor&&permitted)report=raw;
   }catch(e){if(!abort.signal.aborted)error=e instanceof Error?e.message:'Αποτυχία φόρτωσης αναφοράς.';}
   finally{if(!abort.signal.aborted)loading=false;}
  })());
  return()=>abort.abort();
 });
</script>
<svelte:head><title>Συστάσεις συνεργατών | Λευτεριά FC OS</title><meta name="robots" content="noindex,nofollow"/></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
 <AdminFrame user={$auth.session.user} active="referrals" busy={$auth.busy} onLogout={()=>void auth.logout()}>
  <section class="admin-route-workspace referral-workspace" data-testid="admin-referral-workspace">
   <header class="admin-workspace-intro"><h1>Συστάσεις συνεργατών</h1>{#if permitted}<button type="button" class="admin-secondary" disabled={loading} onclick={()=>refresh++}>Ανανέωση</button>{/if}</header>
   {#if !permitted}<p role="alert">Δεν έχετε πρόσβαση στις συστάσεις της Ακαδημίας.</p>
   {:else}
    <AdminCrmWorkspaceNav user={$auth.session.user} active="referrals"/>
    {#if loading}<p role="status">Φόρτωση επαληθευμένων στοιχείων…</p>
    {:else if error}<div class="admin-panel" role="alert"><p>{error}</p><button class="admin-secondary" type="button" onclick={()=>refresh++}>Δοκιμή ξανά</button></div>
    {:else if report&&summary}
     <div class="referral-metrics" data-testid="admin-referral-metrics">
      <article class="admin-panel"><span>Σύνολο συστάσεων</span><strong>{report.total}</strong></article>
      <article class="admin-panel"><span>Εγγεγραμμένοι</span><strong>{summary.byStatus.registered}</strong></article>
      <article class="admin-panel"><span>Ποσοστό εγγραφής</span><strong>{summary.conversion===null?'—':summary.conversion.toLocaleString('el-CY',{maximumFractionDigits:1})+'%'}</strong></article>
      <article class="admin-panel"><span>Νέες συστάσεις</span><strong>{summary.byStatus.new}</strong></article>
     </div>
     <div class="report-details">
     <section class="admin-panel"><h2>Συστάσεις ανά κατάσταση</h2><div class="referral-statuses">
      {#each referralStatuses as status (status)}
       <div><span>{labels[status]}</span><strong>{summary.byStatus[status]}</strong>
        <span class="status-track" aria-hidden="true"><span style:width={report.total?100*summary.byStatus[status]/report.total+'%':'0%'}></span></span>
       </div>
      {/each}
     </div></section>
     <section class="admin-panel">
      <h2>Συνεργάτες</h2>
      <header class="referral-list-head">
       <label>Αναζήτηση κωδικού συνεργάτη<input type="search" maxlength="64" bind:this={searchBox} bind:value={search} oninput={()=>offset=0}/></label>
       <label>Ταξινόμηση
        <select bind:value={order} onchange={()=>offset=0}>
         <option value="count">Περισσότερες συστάσεις</option><option value="code">Κωδικός Α–Ω</option>
        </select>
       </label>
       {#if search}<button class="admin-secondary" type="button" onclick={()=>{search='';offset=0;searchBox?.focus()}}>Καθαρισμός</button>{/if}
      </header>
      <p class="admin-muted" role="status">{filtered.length} από {report.counts_by_partner_slug.length} καταχωρίσεις · Η αναζήτηση αφορά μόνο τη λίστα συνεργατών.</p>
      {#if !rows.length}<p>{report.total?'Δεν βρέθηκε αντίστοιχος κωδικός.':'Δεν υπάρχουν ακόμη συστάσεις συνεργατών.'}</p>
      {:else}<div class="referral-list" data-testid="admin-referral-partners">
       {#each rows as row (row.partner_slug)}<div><span>{row.partner_slug??'Χωρίς κωδικό'}</span><strong>{row.count}</strong></div>{/each}
      </div>{/if}
      {#if filtered.length>25}
       <nav class="referral-paging" aria-label="Σελίδες συνεργατών">
        <span>{offset+1}–{Math.min(offset+25,filtered.length)} / {filtered.length}</span>
        <button type="button" class="admin-secondary" disabled={offset===0} onclick={()=>{offset=Math.max(0,offset-25);searchBox?.focus()}}>Προηγούμενη</button>
        <button type="button" class="admin-secondary" disabled={offset+25>=filtered.length} onclick={()=>{offset+=25;searchBox?.focus()}}>Επόμενη</button>
       </nav>
      {/if}
     </section>
     </div>
     <details class="admin-page-help"><summary>Πώς υπολογίζεται η αναφορά</summary><p>Περιλαμβάνει μόνο αιτήματα Ακαδημίας με πηγή παραπομπή συνεργάτη. Το ποσοστό εγγραφής αφορά την καταχωρισμένη κατάσταση των αιτημάτων, όχι οικονομικές εισπράξεις. Δεν εκδίδονται ανταμοιβές από αυτή την αναφορά.</p></details>
    {/if}
   {/if}
  </section>
 </AdminFrame>
{:else}<AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>{/if}
<style>
 .referral-workspace{display:grid;gap:14px;min-width:0}.referral-workspace header,.referral-paging{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}.referral-workspace h1,.referral-workspace h2{margin:0}.referral-metrics{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr));gap:10px}.referral-metrics article{display:grid;gap:10px;padding:14px}.referral-metrics strong{font-size:clamp(24px,3vw,34px);color:var(--admin-accent)}.referral-statuses,.referral-list{display:grid;gap:0;margin-top:12px}.referral-statuses>div,.referral-list>div{display:flex;justify-content:space-between;align-items:center;gap:12px;padding:12px 0;border-bottom:1px solid var(--admin-line);overflow-wrap:anywhere;min-width:0}.referral-list-head label{display:grid;gap:6px;max-width:100%}.referral-list-head input{min-height:44px;width:100%;box-sizing:border-box;color:inherit;background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:6px;padding:8px}.referral-paging{margin-top:12px}
 .referral-workspace .referral-metrics>.admin-panel,.referral-workspace .report-details>.admin-panel{margin:0;min-width:0}
 .referral-workspace .referral-metrics>.admin-panel:first-child{border-top:3px solid var(--admin-accent)}
 .report-details{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.55fr);align-items:start;gap:14px}
 .referral-statuses>div{flex-wrap:wrap;gap:6px;border:0}
 .status-track{flex:0 0 100%;height:5px;background:var(--admin-line)}
 .status-track span{height:100%;display:block;background:var(--admin-gold)}
 .referral-workspace .referral-list-head{align-items:end;margin:16px 0}
 .referral-list-head label{flex:1 1 176px;min-width:0}
 .report-details .admin-muted{font-size:.875rem}
 .referral-workspace .referral-metrics strong{font-family:var(--admin-display)}
 @media(max-width:910px){
   .report-details{grid-template-columns:minmax(0,1fr)}
   .referral-metrics{grid-template-columns:repeat(2,minmax(0,1fr))}
   .referral-metrics article{padding:10px;overflow-wrap:anywhere;align-content:space-between}
 }
</style>
