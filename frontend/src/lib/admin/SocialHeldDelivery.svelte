<script lang="ts">
  import RecordActions from '../public/RecordActions.svelte';
 import {getContext,onDestroy} from 'svelte';
 import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
 type Owner='lefteria_fc'|'lefteria_fc_academy';
 type DeliveryStatus='held'|'cancelled'|'provider_scheduled'|'rejected'|'reconciliation_required';
 type Job={id:string;connection_id:string;connection_revision:number;provider:string;caption:string;planned_at:string;state:'held'|'cancelled';current:boolean;delivery_status:DeliveryStatus;provider_post_id:string|null;attempted_at:string|null;outcome_at:string|null};
 const deliveryLabels:Record<DeliveryStatus,string>={held:'Σε αναμονή',cancelled:'Ακυρωμένο',provider_scheduled:'Αποδεκτός προγραμματισμός · όχι επιβεβαιωμένη δημοσίευση',rejected:'Η αποστολή απορρίφθηκε',reconciliation_required:'Απαιτείται επαλήθευση · χωρίς επανάληψη'};
 type Ledger={organization_id:Owner;plan_id:string;plan_revision:number;dispatch_enabled:false;approval_status:'unapproved'|'approved'|'stale';attempted:boolean;jobs:Job[]};
 let {owner,planId,revision,archived,canWrite}:{owner:Owner;planId:string;revision:number;archived:boolean;canWrite:boolean}=$props();
 const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
 const canApprove=$derived(canWrite&&($auth.session?.user.role==='super_admin'||$auth.session?.user.role==='manager'));
 let chosen=$state(1),expanded=$state(false),loading=$state(false),error=$state(''),ledger=$state<Ledger|null>(null);
 let sequence=0;
 onDestroy(()=>{sequence++;});
 $effect(()=>{const actor=$auth.session?.user.id;void actor;sequence++;ledger=null;expanded=false;loading=false;error='';});
 const uuid=(v:unknown)=>typeof v==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v);
 const optionalDate=(v:unknown)=>v===null||(typeof v==='string'&&Number.isFinite(Date.parse(v)));
 function valid(raw:unknown,scope:Owner,plan:string,rev:number):raw is Ledger{
  if(!raw||typeof raw!=='object')return false;
  const x=raw as Ledger;
  return x.organization_id===scope&&x.plan_id===plan&&x.plan_revision===rev&&x.dispatch_enabled===false&&typeof x.attempted==='boolean'&&['unapproved','approved','stale'].includes(x.approval_status)&&
    Array.isArray(x.jobs)&&x.jobs.length<=12&&x.jobs.every(j=>j&&uuid(j.id)&&uuid(j.connection_id)&&
      Number.isInteger(j.connection_revision)&&j.connection_revision>0&&typeof j.provider==='string'&&
      typeof j.caption==='string'&&j.caption.length>0&&j.caption.length<=5000&&
      typeof j.planned_at==='string'&&Number.isFinite(Date.parse(j.planned_at))&&
      (j.state==='held'||j.state==='cancelled')&&typeof j.current==='boolean'&&
      Object.hasOwn(deliveryLabels,j.delivery_status)&&optionalDate(j.attempted_at)&&optionalDate(j.outcome_at)&&
      ((j.delivery_status==='held'||j.delivery_status==='cancelled')?j.attempted_at===null&&j.outcome_at===null:j.attempted_at!==null)&&
      (j.delivery_status==='provider_scheduled'?typeof j.provider_post_id==='string'&&/^[0-9]{1,32}_[0-9]{1,32}$/.test(j.provider_post_id)&&j.outcome_at!==null:j.provider_post_id===null))&&
    x.attempted===x.jobs.some(j=>j.attempted_at!==null)&&
    new Set(x.jobs.map(j=>j.connection_id)).size===x.jobs.length;
 }
 async function request(action:'read'|'prepare'|'cancel'|'approve',rev:number){
  const actor=$auth.session?.user.id,scope=owner,plan=planId;
  if(!actor||loading||!Number.isInteger(rev)||rev<1||rev>revision||
    (action!=='read'&&!canWrite)||((action==='prepare'||action==='approve')&&(archived||rev!==revision))||
    (action==='approve'&&!canApprove))return;
  if(action==='approve'&&!window.confirm('Εγκρίνετε το περιεχόμενο αυτής της έκδοσης; Δεν θα αποσταλεί ακόμη.'))return;
  if((action==='approve'||action==='cancel')&&(!ledger||ledger.attempted))return;
  if(action==='cancel'&&!window.confirm('Να ακυρωθούν οι εγγραφές αναμονής; Δεν έχει γίνει αποστολή σε πλατφόρμα.'))return;
  const ticket=++sequence;loading=true;error='';ledger=null;
  try{
   const query=new URLSearchParams({organization_id:scope});
   if(action==='read'){query.set('plan_id',plan);query.set('plan_revision',String(rev));}
   const response=await fetch('/api/admin/marketing/social-delivery?'+query,action==='read'?
    {credentials:'same-origin',cache:'no-store'}:
    {method:'POST',credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
     body:JSON.stringify({plan_id:plan,plan_revision:rev,action})});
   if(ticket!==sequence||owner!==scope||planId!==plan||$auth.session?.user.id!==actor)return;
   if(response.status===401){auth.invalidateSession();return;}
   if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
   if(response.status===409)throw Error('Η έκδοση ή ο λογαριασμός άλλαξε. Ελέγξτε τις προηγούμενες εκδόσεις.');
   if(!response.ok)throw Error('Η ενέργεια δεν επιβεβαιώθηκε.');
   const raw:unknown=await response.json();
   if(!valid(raw,scope,plan,rev)||(action==='prepare'&&!raw.jobs.length)||
      (action==='approve'&&raw.approval_status!=='approved')||
      (action==='cancel'&&(!raw.jobs.length||raw.jobs.some(j=>j.state!=='cancelled'))))throw Error('Η απάντηση δεν επαληθεύτηκε.');
   if(ticket===sequence&&owner===scope&&planId===plan&&$auth.session?.user.id===actor)ledger=raw;
  }catch(e){if(ticket===sequence)error=e instanceof Error?e.message:'Αποτυχία.';}
  finally{if(ticket===sequence)loading=false;}
 }
 function toggle(){if(loading)return;expanded=!expanded;ledger=null;error='';if(expanded){chosen=revision;void request('read',chosen);}}
</script>
<div class="delivery" data-testid="social-held-delivery">
 <button type="button" class="admin-secondary" onclick={toggle} disabled={loading} aria-expanded={expanded}>Εγγραφές αποστολής</button>
 {#if expanded}
  <p>Μόνο προετοιμασία · Η αυτόματη αποστολή είναι απενεργοποιημένη.</p>
  <div class="actions">
   <label>Έκδοση <input type="number" min="1" max={revision} step="1" bind:value={chosen} disabled={loading} onchange={()=>{ledger=null;error='';}}/></label>
   <button type="button" class="admin-secondary" disabled={loading||!Number.isInteger(chosen)||chosen<1||chosen>revision} onclick={()=>void request('read',chosen)}>Προβολή</button>
   {#if canWrite&&!archived&&chosen===revision}<button type="button" class="admin-primary" disabled={loading||!ledger||ledger.plan_revision!==chosen||ledger.jobs.length>0} onclick={()=>void request('prepare',chosen)}>Προετοιμασία</button>{/if}
   {#if canApprove&&!archived&&chosen===revision&&ledger?.plan_revision===chosen&&!ledger.attempted&&ledger.approval_status==='unapproved'&&ledger.jobs.length>0&&ledger.jobs.every(j=>j.current&&j.state==='held')}
    <button type="button" class="admin-primary" disabled={loading} onclick={()=>void request('approve',chosen)}>Έγκριση περιεχομένου</button>
   {/if}
   {#if canWrite&&ledger?.plan_revision===chosen&&!ledger.attempted&&ledger.jobs.some(j=>j.state==='held')}
    <RecordActions label={'Ενέργειες αποστολής · έκδοση '+chosen} context={JSON.stringify([$auth.session?.user.id,owner,planId,revision,chosen,canWrite,archived])}>
     {#snippet more()}
      <button type="button" data-danger disabled={loading} onclick={()=>void request('cancel',chosen)}>Ακύρωση αναμονής</button>
     {/snippet}
    </RecordActions>
   {/if}
  </div>
  {#if loading}<p role="status">Φόρτωση…</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if ledger?.plan_revision===chosen}
   <p role="status">{ledger.approval_status==='approved'?'Εγκεκριμένο περιεχόμενο':ledger.approval_status==='stale'?'Η προηγούμενη έγκριση δεν ισχύει':'Χωρίς έγκριση'}</p>
   {#if ledger.attempted}<p>Η αλλαγή ή ακύρωση απαιτεί επαλήθευση της πλατφόρμας.</p>{/if}
   {#each ledger.jobs as job (job.id)}
    <div class="job"><strong>{job.provider} · {deliveryLabels[job.delivery_status]}</strong>{#if !job.current}<span>Παρωχημένη έκδοση ή σύνδεση</span>{/if}{#if job.provider_post_id}<small>Αναφορά πλατφόρμας: {job.provider_post_id}</small>{/if}{#if job.attempted_at}<small>Απόπειρα: {new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'}).format(new Date(job.attempted_at))}</small>{/if}<p>{job.caption}</p></div>
   {:else}<p>Δεν υπάρχουν εγγραφές για την έκδοση.</p>{/each}
  {/if}
 {/if}
</div>
<style>
 .delivery{display:grid;gap:8px;min-width:0}.delivery>button{justify-self:start}.actions{display:flex;gap:8px;align-items:end;flex-wrap:wrap}.actions label{display:grid;gap:4px}.actions input{width:90px;min-height:40px;background:var(--admin-surface);color:inherit;border:1px solid var(--admin-line);border-radius:5px;padding:5px}.job{display:grid;gap:4px;border:1px solid var(--admin-line);padding:8px;overflow-wrap:anywhere}.delivery p{margin:0;white-space:pre-wrap}
</style>
