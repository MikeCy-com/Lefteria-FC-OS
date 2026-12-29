<script lang="ts">
 import {getContext,untrack} from 'svelte';
 import {browser} from '$app/env';
 import {goto} from '$app/navigation';
 import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
 import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
 import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
 import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
 import SocialContentCalendar from '../../../lib/admin/SocialContentCalendar.svelte';
 import IconAction from '../../../lib/public/IconAction.svelte';
 import {campaignTypes,campaignChannels,validCampaignFields,validCampaign,validCampaignPage,campaignBudgetCents,sameCampaignFields,type Campaign,type CampaignFields,type CampaignOwner,type CampaignPage,type CampaignChannel} from '../../../lib/admin/campaign-plans.ts';

 const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
 const owners=$derived($auth.status==='authenticated'&&$auth.session&&hasAdminPermission($auth.session.user.permissions,'marketing:read')?
  $auth.session.user.organizations.filter((o):o is typeof o & {id:CampaignOwner}=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'):[]);
 let owner=$state<CampaignOwner|null>(null);
 const canWrite=$derived(!!owner&&owners.some(o=>o.id===owner)&&!!$auth.session&&hasAdminPermission($auth.session.user.permissions,'marketing:write'));
 const labels={recruitment:'Εγγραφές',camp:'Camp',trials:'Δοκιμαστικά',event:'Εκδήλωση',promo:'Προώθηση',other:'Άλλο'};
 const channels={website:'Ιστοσελίδα',social:'Κοινωνικά δίκτυα',email:'Email',sms:'SMS',print:'Έντυπα',other:'Άλλο'};
 const today=()=>new Intl.DateTimeFormat('sv-SE',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date());
 function blank():CampaignFields{return {title:'',objective:'',campaign_type:'recruitment',start_date:today(),end_date:today(),budget_cents:0,target_audience:'',channels:['website'],notes:'',archived:false};}
 let data=$state<CampaignPage|null>(null),offset=$state(0),reload=$state(0),loading=$state(false),busy=$state(false);
 let problem=$state(''),saveProblem=$state(''),notice=$state('');
 let selected=$state<Campaign|null>(null),editing=$state(false),draft=$state<CampaignFields>(blank()),budget=$state('0.00'),newId=$state('');
 const limit=25;
 let lastActor:string|null=null;
 const formatMoney=(cents:number)=>new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(cents/100);
 const payload=$derived({...draft,budget_cents:campaignBudgetCents(budget)??-1});
 const dirty=$derived(editing&&(!selected||!sameCampaignFields(payload,selected)));
 function resetEditor(){editing=false;selected=null;newId='';draft=blank();budget='0.00';saveProblem='';}
 function leaveEditor(){if(busy)return false;if(dirty&&!window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές;'))return false;resetEditor();return true;}
 function open(row:Campaign|null){
  if(!canWrite||!owner||busy||!leaveEditor())return;
  selected=row;draft=row?{title:row.title,objective:row.objective,campaign_type:row.campaign_type,start_date:row.start_date,end_date:row.end_date,budget_cents:row.budget_cents,target_audience:row.target_audience,channels:[...row.channels],notes:row.notes,archived:row.archived}:blank();
  budget=(draft.budget_cents/100).toFixed(2);newId=row?.id??crypto.randomUUID();editing=true;notice='';
 }
 function switchOwner(next:string){
  if(!owners.some(o=>o.id===next)||!leaveEditor())return;
  owner=next as CampaignOwner;offset=0;notice='';
 }
 function switchPage(next:number){if(!leaveEditor())return;offset=next;}
 function toggleChannel(channel:CampaignChannel){
  if(busy)return;
  draft.channels=draft.channels.includes(channel)?draft.channels.filter(c=>c!==channel):campaignChannels.filter(c=>c===channel||draft.channels.includes(c));
 }
 $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
 $effect(()=>{
  const actor=$auth.session?.user.id,available=owners.map(o=>o.id);
  if((actor??null)!==lastActor){lastActor=actor??null;offset=0;resetEditor();notice='';}
  if(!owner||!available.includes(owner)){owner=available[0]??null;offset=0;resetEditor();notice='';}
  if(!canWrite)resetEditor();
 });
 $effect(()=>{
  const scope=owner,actor=$auth.session?.user.id,pageOffset=offset,allowed=owners.some(o=>o.id===scope);void reload;
  data=null;problem='';loading=false;
  if(!browser||!scope||!actor||!allowed)return;
  const abort=new AbortController();loading=true;
  untrack(()=>void(async()=>{
   try{
    const query=new URLSearchParams({organization_id:scope,offset:String(pageOffset),limit:String(limit)});
    const response=await fetch('/api/admin/marketing/campaign-plans?'+query,{credentials:'same-origin',cache:'no-store',signal:abort.signal,headers:{Accept:'application/json'}});
    if(abort.signal.aborted||owner!==scope||$auth.session?.user.id!==actor)return;
    if(response.status===401){auth.invalidateSession();return;}
    if(response.status===403){void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');}
    if(!response.ok)throw Error('Τα σχέδια καμπάνιας δεν είναι διαθέσιμα.');
    const raw:unknown=await response.json();
    if(!validCampaignPage(raw,scope,pageOffset,limit))throw Error('Τα στοιχεία δεν επαληθεύτηκαν.');
    if(!abort.signal.aborted&&owner===scope&&$auth.session?.user.id===actor&&owners.some(o=>o.id===scope))data=raw;
   }catch(e){if(!abort.signal.aborted)problem=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
   finally{if(!abort.signal.aborted)loading=false;}
  })());
  return()=>abort.abort();
 });
 async function save(){
  const scope=owner,actor=$auth.session?.user.id,id=newId,expected=selected?.revision??0;
  if(!scope||!actor||!canWrite||!editing||busy||!validCampaignFields(payload)||(!expected&&payload.archived))return;
  const sent={...payload,channels:[...payload.channels]};
  busy=true;saveProblem='';notice='';
  try{
   const response=await fetch('/api/admin/marketing/campaign-plans?organization_id='+encodeURIComponent(scope),{
    method:'POST',credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify({id,expected_revision:expected,...sent})});
   if(owner!==scope||$auth.session?.user.id!==actor||!canWrite)return;
   if(response.status===401){auth.invalidateSession();return;}
   if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
   if(response.status===409)throw Error('Το σχέδιο άλλαξε ή δεν είναι διαθέσιμο. Αντιγράψτε τις αλλαγές σας πριν την ανανέωση.');
   if(!response.ok)throw Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
   const raw:unknown=await response.json();
   if(!validCampaign(raw,scope)||raw.id!==id||raw.revision!==expected+1||!sameCampaignFields(raw,sent))throw Error('Η απάντηση δεν συμφωνεί με το σχέδιο.');
   if(owner!==scope||$auth.session?.user.id!==actor||!canWrite)return;
   resetEditor();offset=0;notice='Το σχέδιο καμπάνιας αποθηκεύτηκε.';reload++;
  }catch(e){if(owner===scope&&$auth.session?.user.id===actor)saveProblem=e instanceof Error?e.message:'Αποτυχία αποθήκευσης.';}
  finally{busy=false;}
 }
</script>
<svelte:head><title>Σχέδια καμπάνιας | Λευτεριά FC</title><meta name="robots" content="noindex,nofollow"/></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
 <AdminFrame user={$auth.session.user} active="campaigns" busy={$auth.busy} onLogout={()=>void auth.logout()}>
  <section class="campaign-workspace" data-testid="admin-campaign-workspace">
   <header class="campaign-toolbar admin-page-heading"><h1>Σχεδιασμός καμπάνιας</h1>{#if canWrite}<button type="button" class="admin-primary" disabled={busy||loading} onclick={()=>open(null)}>+ Νέα καμπάνια</button>{/if}</header>
   {#if !owner||!owners.length}<p role="alert">Δεν έχετε πρόσβαση σε καμπάνιες.</p>
   {:else}
    <div class="campaign-toolbar admin-panel">
     <label>Οργανισμός<select value={owner} disabled={busy} onchange={event=>{switchOwner(event.currentTarget.value);event.currentTarget.value=owner??'';}}>{#each owners as o (o.id)}<option value={o.id}>{o.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>{/each}</select></label>
     <button type="button" class="admin-secondary" disabled={loading||busy} onclick={()=>{if(leaveEditor())reload++;}}>Ανανέωση</button>
     <span>Μόνο σχεδιασμός · χωρίς αποστολές ή χρεώσεις</span>
    </div>
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if editing&&canWrite}
     <form class="admin-panel campaign-form" data-testid="admin-campaign-editor" onsubmit={event=>{event.preventDefault();void save();}}>
      <h2>{selected?'Επεξεργασία καμπάνιας':'Νέα καμπάνια'}</h2>
      <fieldset disabled={busy}>
       <label>Τίτλος<input required maxlength="160" bind:value={draft.title}/></label>
       <label>Τύπος<select bind:value={draft.campaign_type}>{#each campaignTypes as type (type)}<option value={type}>{labels[type]}</option>{/each}</select></label>
       <label>Έναρξη<input required type="date" min="2000-01-01" max="2100-12-31" bind:value={draft.start_date}/></label>
       <label>Λήξη<input required type="date" min={draft.start_date} max="2100-12-31" bind:value={draft.end_date}/></label>
       <label>Προϋπολογισμός (€)<input required inputmode="decimal" bind:value={budget}/></label>
       <label>Κοινό (γενική περιγραφή)<input maxlength="240" bind:value={draft.target_audience}/></label>
       <label class="campaign-wide">Στόχος<textarea maxlength="1000" rows="3" bind:value={draft.objective}></textarea></label>
       <div class="campaign-wide"><p>Προγραμματισμένα κανάλια</p><div class="campaign-channels">{#each campaignChannels as channel (channel)}<label><input type="checkbox" checked={draft.channels.includes(channel)} onchange={()=>toggleChannel(channel)}/>{channels[channel]}</label>{/each}</div></div>
       <label class="campaign-wide">Σημειώσεις<textarea maxlength="2000" rows="3" bind:value={draft.notes}></textarea></label>
       {#if selected}<label class="campaign-wide campaign-archive"><input type="checkbox" bind:checked={draft.archived}/>Αρχειοθέτηση</label>{/if}
      </fieldset>
      {#if saveProblem}<p role="alert">{saveProblem}</p>{/if}
      <div class="campaign-toolbar"><button type="submit" class="admin-primary" disabled={busy||!validCampaignFields(payload)||!dirty}>Αποθήκευση</button><button type="button" class="admin-secondary" disabled={busy} onclick={()=>leaveEditor()}>Ακύρωση</button></div>
     </form>
    {/if}
    {#if loading}<p role="status">Φόρτωση σχεδίων…</p>
    {:else if problem}<section class="admin-panel" role="alert">{problem}</section>
    {:else if data}
     <section class="admin-panel">
      <h2>{data.total} σχέδια καμπάνιας</h2>
      {#if !data.items.length}<p>Δεν υπάρχουν σχέδια σε αυτή τη σελίδα.</p>{/if}
      <div class="campaign-list">
       {#each data.items as row (row.id)}
        <article class="campaign-row" data-testid="admin-campaign-row"><div><strong>{row.title}</strong><p>{labels[row.campaign_type]} · {row.archived?'Αρχειοθετημένη':'Σχέδιο'} · {row.start_date} – {row.end_date}</p><p>{row.objective||'—'}</p><p>{row.target_audience||'—'} · {row.channels.map(c=>channels[c]).join(' · ')}</p></div><div><strong>{formatMoney(row.budget_cents)}</strong>{#if canWrite}<IconAction action="edit" label="Επεξεργασία" aria-label={'Επεξεργασία καμπάνιας '+row.title} type="button" class="admin-secondary" disabled={busy} onclick={()=>open(row)}/>{/if}</div></article>
       {/each}
      </div>
      <nav class="admin-pager campaign-toolbar" aria-label="Σελίδες καμπανιών"><span>{data.items.length?offset+1:0}–{Math.min(offset+limit,data.total)} / {data.total}</span><button type="button" class="admin-secondary" disabled={busy||offset===0} onclick={()=>switchPage(Math.max(0,offset-limit))}>Προηγούμενη</button><button type="button" class="admin-secondary" disabled={busy||offset+limit>=data.total||offset+limit>20000} onclick={()=>switchPage(offset+limit)}>Επόμενη</button></nav>
     </section>
    {/if}
    {#if owner}
      {#key owner+':'+$auth.session.user.id}
        <SocialContentCalendar {owner} {canWrite}/>
      {/key}
    {/if}
   {/if}
  </section>
 </AdminFrame>
{:else}<AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>{/if}
<style>
 .campaign-workspace{display:grid;gap:14px;min-width:0}.campaign-toolbar{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}.campaign-toolbar h1,.campaign-workspace h2{margin:0}.campaign-workspace label{display:grid;gap:6px;min-width:0;font-weight:650}.campaign-workspace :is(input:not([type=checkbox]),select,textarea){background:var(--admin-surface);border:1px solid var(--admin-line);color:inherit;min-height:44px;width:100%;box-sizing:border-box;padding:9px;border-radius:6px}.campaign-form{display:grid;gap:14px}.campaign-form fieldset{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:14px;border:none;padding:0;margin:0;min-width:0}.campaign-wide{grid-column:1/-1}.campaign-channels{display:flex;flex-wrap:wrap;gap:12px}.campaign-channels label,.campaign-form label.campaign-archive{display:flex;align-items:center;gap:6px}.campaign-row{display:flex;gap:14px;flex-wrap:wrap;justify-content:space-between;border-bottom:1px solid var(--admin-line);padding:14px 0;overflow-wrap:anywhere}.campaign-row>div:first-child{flex:1 1 240px;min-width:0}.campaign-row>div:last-child{display:grid;gap:8px;align-content:start}.campaign-row p{margin:6px 0;color:var(--admin-muted)}.campaign-list{margin-bottom:16px}@media(max-width:600px){.campaign-form fieldset{grid-template-columns:1fr}}
</style>
