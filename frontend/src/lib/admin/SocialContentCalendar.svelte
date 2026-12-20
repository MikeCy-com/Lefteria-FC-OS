<script lang="ts">
 import {getContext} from 'svelte';
 import {browser} from '$app/env';
 import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
 import {cyprusLocal,cyprusInstant} from './social-plan-time.ts';
 import SocialHeldDelivery from './SocialHeldDelivery.svelte';
 import IconAction from '../public/IconAction.svelte';
 import RecordActions from '../public/RecordActions.svelte';
 type Owner='lefteria_fc'|'lefteria_fc_academy';
 type Account={id:string;provider:string;display_name:string;revision:number;authorized:boolean};
 type Target={connection_id:string;connection_revision:number;caption:string};
 type PlanTarget=Target&{provider:string;display_name:string;connection_current:boolean};
 type Plan={id:string;organization_id:Owner;revision:number;title:string;planned_at:string;archived:boolean;updated_at:string;targets:PlanTarget[]};
 type Page={organization_id:Owner;items:Plan[];accounts:Account[];total:number};
 let {owner,canWrite}:{owner:Owner;canWrite:boolean}=$props();
 const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
 const date=(days:number)=>cyprusLocal(new Date(Date.now()+days*86400000)).slice(0,10);
 let from=$state(date(0)),to=$state(date(31));
 let appliedFrom=$state(date(0)),appliedTo=$state(date(31)),reload=$state(0);
 let data=$state<Page|null>(null),loading=$state(false),busy=$state(false),error=$state(''),notice=$state('');
 let editing=$state(false),selected=$state<Plan|null>(null),id=$state(''),title=$state(''),when=$state(''),targets=$state<Target[]>([]);
 const uuid=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v);
 const provider=(v:unknown)=>typeof v==='string'&&['facebook','instagram','google_business','tiktok','youtube','linkedin','x'].includes(v);
 const rev=(v:unknown)=>typeof v==='number'&&Number.isInteger(v)&&v>0&&v<=2147483647;
 const label=(v:unknown)=>typeof v==='string'&&v.length>0&&v.length<=200;
 const timestamp=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v));
 function validPlan(raw:unknown,scope:Owner):raw is Plan{
  if(!raw||typeof raw!=='object')return false;
  const x=raw as Plan;
  return uuid(x.id)&&x.organization_id===scope&&rev(x.revision)&&label(x.title)&&timestamp(x.planned_at)&&timestamp(x.updated_at)&&typeof x.archived==='boolean'&&
   Array.isArray(x.targets)&&x.targets.length>=1&&x.targets.length<=12&&new Set(x.targets.map(t=>t.connection_id)).size===x.targets.length&&
   x.targets.every(t=>t&&uuid(t.connection_id)&&rev(t.connection_revision)&&provider(t.provider)&&label(t.display_name)&&typeof t.connection_current==='boolean'&&typeof t.caption==='string'&&t.caption.length>0&&t.caption.length<=5000);
 }
 function validPage(raw:unknown,scope:Owner,begin:string,end:string):raw is Page{
  if(!raw||typeof raw!=='object')return false;
  const x=raw as Page;
  return x.organization_id===scope&&Number.isInteger(x.total)&&x.total>=0&&x.total<=500&&Array.isArray(x.items)&&x.items.length===x.total&&
   x.items.every(p=>validPlan(p,scope)&&Date.parse(p.planned_at)>=Date.parse(begin)&&Date.parse(p.planned_at)<Date.parse(end))&&
   new Set(x.items.map(p=>p.id)).size===x.items.length&&Array.isArray(x.accounts)&&
   x.accounts.every(a=>a&&uuid(a.id)&&provider(a.provider)&&label(a.display_name)&&rev(a.revision)&&typeof a.authorized==='boolean')&&new Set(x.accounts.map(a=>a.id)).size===x.accounts.length;
 }
 const currentAccounts=$derived(data?.accounts.filter(a=>a.authorized)??[]);
 const instant=$derived(cyprusInstant(when));
 const ready=$derived(canWrite&&editing&&!!instant&&title.trim()===title&&title.length>0&&title.length<=160&&targets.length>=1&&targets.length<=12&&
    targets.every(t=>t.caption.trim().length>0&&t.caption.length<=5000&&currentAccounts.some(a=>a.id===t.connection_id&&a.revision===t.connection_revision)));
 function clear(){editing=false;selected=null;targets=[];title='';when='';id='';}
 function leave(){if(busy)return false;if(editing&&!window.confirm('Να κλείσει η επεξεργασία χωρίς αποθήκευση;'))return false;clear();return true;}
 function open(plan:Plan|null){
  if(!canWrite||!leave())return;
  selected=plan;id=plan?.id??crypto.randomUUID();title=plan?.title??'';when=cyprusLocal(plan?new Date(plan.planned_at):new Date(Date.now()+3600000));
  targets=plan?.targets.map(t=>({connection_id:t.connection_id,connection_revision:t.connection_revision,caption:t.caption}))??[];
  editing=true;notice='';error='';
 }
 function toggle(account:Account){
  if(busy||!canWrite)return;
  const prior=targets.find(t=>t.connection_id===account.id);
  if(prior)targets=targets.filter(t=>t.connection_id!==account.id);
  else if(targets.length<12)targets=[...targets,{connection_id:account.id,connection_revision:account.revision,caption:targets[0]?.caption??''}];
 }
 function rebind(target:Target){
  const account=currentAccounts.find(a=>a.id===target.connection_id);
  if(!account||busy||!canWrite)return;
  if(window.confirm('Επιβεβαιώστε τη νέα εξουσιοδότηση του συγκεκριμένου λογαριασμού.'))
    targets=targets.map(t=>t.connection_id===target.connection_id?{...t,connection_revision:account.revision}:t);
 }
 function apply(){
  if(!leave())return;
  const a=cyprusInstant(from+'T00:00'),b=cyprusInstant(to+'T00:00');
  if(!a||!b||Date.parse(b)<=Date.parse(a)||Date.parse(b)-Date.parse(a)>93*86400000){error='Επιλέξτε διάστημα έως 93 ημέρες.';return;}
  appliedFrom=from;appliedTo=to;reload++;
 }
 $effect(()=>{
  const scope=owner,actor=$auth.session?.user.id,begin=cyprusInstant(appliedFrom+'T00:00'),end=cyprusInstant(appliedTo+'T00:00');void reload;
  data=null;loading=false;error='';
  if(!browser||!actor||!begin||!end)return;
  const abort=new AbortController();loading=true;
  void(async()=>{
   try{
    const query=new URLSearchParams({organization_id:scope,from:begin,to:end});
    const response=await fetch('/api/admin/marketing/social-plans?'+query,{credentials:'same-origin',cache:'no-store',signal:abort.signal});
    if(abort.signal.aborted)return;
    if(response.status===401){auth.invalidateSession();return;}
    if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
    if(!response.ok)throw Error('Το ημερολόγιο δεν είναι διαθέσιμο.');
    const raw:unknown=await response.json();
    if(!validPage(raw,scope,begin,end))throw Error('Τα στοιχεία δεν επαληθεύτηκαν.');
    if(!abort.signal.aborted&&owner===scope&&$auth.session?.user.id===actor)data=raw;
   }catch(e){if(!abort.signal.aborted)error=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
   finally{if(!abort.signal.aborted)loading=false;}
  })();
  return()=>abort.abort();
 });
 async function save(archive:Plan|null=null){
  const scope=owner,actor=$auth.session?.user.id,expected=archive?.revision??selected?.revision??0,key=archive?.id??id;
  if(!canWrite||busy||!actor||(!archive&&!ready)||(!archive&&!instant))return;
  if(archive&&!window.confirm('Να αρχειοθετηθεί το σχέδιο;'))return;
  const submitted={id:key,expected_revision:expected,title:archive?.title??title,planned_at:archive?new Date(archive.planned_at).toISOString():instant,
    targets:(archive?.targets??targets).map(t=>({connection_id:t.connection_id,connection_revision:t.connection_revision,caption:t.caption})),archived:!!archive};
  busy=true;error='';notice='';
  try{
   const response=await fetch('/api/admin/marketing/social-plans?organization_id='+encodeURIComponent(scope),{
    method:'POST',credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(submitted)});
   if(owner!==scope||$auth.session?.user.id!==actor||!canWrite)return;
   if(response.status===401){auth.invalidateSession();return;}
   if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
   if(response.status===409)throw Error('Το σχέδιο ή η σύνδεση λογαριασμού άλλαξε. Ανανεώστε πριν προσπαθήσετε ξανά.');
   if(!response.ok)throw Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
   const raw:unknown=await response.json();
   if(!validPlan(raw,scope)||raw.id!==key||raw.revision!==expected+1||raw.archived!==submitted.archived||
      raw.title!==submitted.title||Date.parse(raw.planned_at)!==Date.parse(submitted.planned_at??'')||
      raw.targets.length!==submitted.targets.length||!submitted.targets.every(t=>raw.targets.some(r=>r.connection_id===t.connection_id&&r.connection_revision===t.connection_revision&&r.caption===t.caption)))
     throw Error('Η απάντηση δεν συμφωνεί με το σχέδιο.');
   if(owner!==scope||$auth.session?.user.id!==actor||!canWrite)return;
   clear();notice='Το σχέδιο αποθηκεύτηκε. Δεν έχει αποσταλεί σε πλατφόρμα.';reload++;
  }catch(e){if(owner===scope&&$auth.session?.user.id===actor)error=e instanceof Error?e.message:'Αποτυχία.';}
  finally{busy=false;}
 }
</script>
<section class="admin-panel social-calendar" data-testid="admin-social-content-calendar">
 <header class="toolbar"><div><h2>Ημερολόγιο Social Media</h2><p>Σχέδια δημοσιεύσεων · ώρα Κύπρου · χωρίς αυτόματη αποστολή ακόμη</p></div>{#if canWrite}<button type="button" class="admin-primary" disabled={busy||loading||!currentAccounts.length} onclick={()=>open(null)}>+ Νέα δημοσίευση</button>{/if}</header>
 <div class="toolbar"><label>Από<input type="date" bind:value={from}/></label><label>Έως (αποκλειστικά)<input type="date" bind:value={to}/></label><button type="button" class="admin-secondary" disabled={busy||loading} onclick={apply}>Προβολή / Ανανέωση</button></div>
 {#if error}<p role="alert">{error}</p>{/if}
 {#if notice}<p role="status">{notice}</p>{/if}
 {#if loading}<p role="status">Φόρτωση…</p>
 {:else if data}
  {#if !currentAccounts.length}<p>Δεν υπάρχουν εξουσιοδοτημένοι λογαριασμοί για αυτόν τον οργανισμό. {#if $auth.session?.user.role==='super_admin'}<a href="/admin/settings/social?organization_id={owner}">Σύνδεση στις Ρυθμίσεις</a>{/if}</p>{/if}
  {#if editing&&canWrite}
   <form onsubmit={event=>{event.preventDefault();void save();}} class="editor">
    <fieldset disabled={busy}>
     <label>Εσωτερικός τίτλος<input required maxlength="160" bind:value={title}/></label>
     <label>Προγραμματισμένη ώρα (Κύπρος)<input type="datetime-local" required bind:value={when}/></label>
     {#if when&&!instant}<p role="alert">Μη έγκυρη ή αμφίσημη τοπική ώρα. Επιλέξτε διαφορετική ώρα.</p>{/if}
     <div class="account-grid">{#each currentAccounts as account (account.id)}<label><input type="checkbox" checked={targets.some(t=>t.connection_id===account.id)} onchange={()=>toggle(account)}/>{account.provider} · {account.display_name}</label>{/each}</div>
     {#each targets as target (target.connection_id)}
      {@const account=data.accounts.find(a=>a.id===target.connection_id)}
      <div class="target"><strong>{account?.display_name??'Μη διαθέσιμος λογαριασμός'}</strong>
       {#if !currentAccounts.some(a=>a.id===target.connection_id&&a.revision===target.connection_revision)}
        <p>Η σύνδεση έχει αλλάξει. Δεν θα αποθηκευτεί χωρίς επιβεβαίωση.</p>
        <button type="button" class="admin-secondary" onclick={()=>rebind(target)} disabled={!account?.authorized}>Επιβεβαίωση νέας σύνδεσης</button>
       {/if}
       <label>Κείμενο δημοσίευσης<textarea rows="4" required maxlength="5000" bind:value={target.caption}></textarea></label>
       <button type="button" class="admin-secondary" onclick={()=>targets=targets.filter(t=>t.connection_id!==target.connection_id)}>Αφαίρεση λογαριασμού</button>
      </div>
     {/each}
    </fieldset>
    <div class="toolbar"><button type="submit" class="admin-primary" disabled={busy||!ready}>Αποθήκευση σχεδίου</button><button type="button" class="admin-secondary" disabled={busy} onclick={leave}>Ακύρωση</button></div>
   </form>
  {/if}
  {#each data.items as plan (plan.id)}
   <article class="plan-row"><header><strong>{plan.title}</strong><span>{cyprusLocal(new Date(plan.planned_at)).replace('T',' ')} · {plan.archived?'Αρχειοθετημένο':'Σχέδιο'}</span></header>
    {#each plan.targets as target (target.connection_id)}<div class="target"><strong>{target.provider} · {target.display_name}</strong>{#if !target.connection_current}<p>Απαιτείται επανεπιβεβαίωση σύνδεσης.</p>{/if}<p class="caption">{target.caption}</p></div>{/each}
    {#key owner+':'+plan.id+':'+plan.revision}
     <SocialHeldDelivery {owner} planId={plan.id} revision={plan.revision} archived={plan.archived} canWrite={canWrite&&!busy&&!editing}/>
    {/key}
    {#if canWrite}
      {#snippet archivePlan()}
        {#if !plan.archived}<button type="button" class="admin-secondary" disabled={busy||editing} onclick={()=>void save(plan)}>Αρχειοθέτηση</button>{/if}
      {/snippet}
      <RecordActions label={'Ενέργειες: '+plan.title} context={[$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions.join(','),owner,plan.id,plan.revision,canWrite].join(':')} disabled={busy} more={plan.archived?undefined:archivePlan}>
        {#snippet primary()}
          <IconAction action="edit" label={plan.archived?'Επαναφορά / Επεξεργασία':'Επεξεργασία'} aria-label={(plan.archived?'Επαναφορά / Επεξεργασία ':'Επεξεργασία ')+plan.title} type="button" class="admin-secondary" disabled={busy} onclick={()=>open(plan)}/>
        {/snippet}
      </RecordActions>
    {/if}
   </article>
  {:else}<p>Δεν υπάρχουν σχέδια στο επιλεγμένο διάστημα.</p>{/each}
 {/if}
</section>
<style>
 .social-calendar{display:grid;gap:14px;min-width:0}.social-calendar h2,.social-calendar p{margin:0}.toolbar{display:flex;align-items:center;justify-content:space-between;gap:10px;flex-wrap:wrap}.social-calendar label{display:grid;gap:6px;min-width:0}.social-calendar :is(input:not([type=checkbox]),textarea){background:var(--admin-surface);border:1px solid var(--admin-line);color:inherit;min-height:44px;padding:8px;border-radius:6px;box-sizing:border-box;max-width:100%}.editor,.editor fieldset{display:grid;gap:12px;min-width:0}.editor fieldset{border:0;padding:0;margin:0}.account-grid{display:flex;flex-wrap:wrap;gap:10px}.account-grid label{display:flex;align-items:center;gap:5px}.target{border:1px solid var(--admin-line);padding:10px;border-radius:6px;display:grid;gap:8px;overflow-wrap:anywhere}.target button{justify-self:start}.caption{white-space:pre-wrap}.plan-row{display:grid;gap:10px;padding:14px 0;border-top:1px solid var(--admin-line)}.plan-row header{display:flex;justify-content:space-between;gap:8px;flex-wrap:wrap}.plan-row span{color:var(--admin-muted)}
</style>
