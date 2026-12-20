<script lang="ts">
 import {getContext} from 'svelte';
 import {browser} from '$app/env';
 import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
 import RecordActions from '../public/RecordActions.svelte';
 type Owner='lefteria_fc'|'lefteria_fc_academy';
 type Message={id:string;organization_id:Owner;sender_name:string;sender_email:string;subject:string;message:string;received_at:string;archived:boolean};
 type Inbox={organization_id:Owner;offset:number;limit:number;total:number;items:Message[]};
 const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
 const owners=$derived($auth.status==='authenticated'&&$auth.session?.user.role==='super_admin'?
  $auth.session.user.organizations.filter(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'):[]);
 let owner=$state<Owner|null>(null),offset=$state(0),refresh=$state(0),data=$state<Inbox|null>(null),loading=$state(false),busy=$state(false),error=$state('');
 const limit=25;
 function valid(value:unknown,scope:Owner,skip:number):value is Inbox{
  if(!value||typeof value!=='object')return false;
  const x=value as Inbox;
  return x.organization_id===scope&&x.offset===skip&&x.limit===limit&&Number.isSafeInteger(x.total)&&x.total>=0&&Array.isArray(x.items)&&
    x.items.length===Math.min(limit,Math.max(0,x.total-skip))&&x.items.every(row=>row&&row.organization_id===scope&&
    typeof row.id==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(row.id)&&
    typeof row.sender_name==='string'&&row.sender_name.length<=120&&typeof row.sender_email==='string'&&row.sender_email.length<=254&&
    ['general','academy','tickets','partnership','other'].includes(row.subject)&&typeof row.message==='string'&&row.message.length<=2000&&
    typeof row.received_at==='string'&&Number.isFinite(Date.parse(row.received_at))&&typeof row.archived==='boolean')&&new Set(x.items.map(row=>row.id)).size===x.items.length;
 }
 $effect(()=>{if(!owners.some(o=>o.id===owner)){owner=(owners[0]?.id as Owner|undefined)??null;offset=0;}});
 $effect(()=>{
  const scope=owner,actor=$auth.session?.user.id,skip=offset;void refresh;
  data=null;error='';loading=false;
  if(!browser||!scope||!actor||!owners.some(o=>o.id===scope))return;
  const abort=new AbortController();loading=true;
  void(async()=>{
   try{
    const query=new URLSearchParams({organization_id:scope,offset:String(skip),limit:String(limit)});
    const response=await fetch('/api/admin/website/contact-inbox?'+query,{credentials:'same-origin',cache:'no-store',signal:abort.signal});
    if(abort.signal.aborted)return;
    if(response.status===401){auth.invalidateSession();return;}
    if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
    if(!response.ok)throw Error('Τα μηνύματα δεν είναι διαθέσιμα.');
    const raw:unknown=await response.json();
    if(!valid(raw,scope,skip))throw Error('Τα στοιχεία δεν επαληθεύτηκαν.');
    if(!abort.signal.aborted&&owner===scope&&$auth.session?.user.id===actor&&owners.some(o=>o.id===scope))data=raw;
   }catch(e){if(!abort.signal.aborted)error=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
   finally{if(!abort.signal.aborted)loading=false;}
  })();
  return()=>abort.abort();
 });
 async function archive(row:Message){
  const scope=owner,actor=$auth.session?.user.id;
  if(!scope||!actor||busy||row.organization_id!==scope||!owners.some(o=>o.id===scope)||!data?.items.some(x=>x.id===row.id))return;
  busy=true;error='';
  try{
   const response=await fetch('/api/admin/website/contact-inbox?organization_id='+encodeURIComponent(scope),{
    method:'POST',credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
    body:JSON.stringify({id:row.id,expected_archived:row.archived,archived:!row.archived})});
   if(owner!==scope||$auth.session?.user.id!==actor)return;
   if(response.status===401){auth.invalidateSession();return;}
   if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
   if(!response.ok)throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
   const result:unknown=await response.json();
   if(!result||typeof result!=='object'||(result as {updated?:unknown}).updated!==true)throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
   refresh++;
  }catch(e){if(owner===scope&&$auth.session?.user.id===actor)error=e instanceof Error?e.message:'Αποτυχία.';}
  finally{busy=false;}
 }
 const subjects:Record<string,string>={general:'Γενική ερώτηση',academy:'Εγγραφή Ακαδημίας',tickets:'Εισιτήρια',partnership:'Συνεργασία / Χορηγία',other:'Άλλο'};
</script>
{#if owners.length}
 <section class="admin-panel contact-inbox" data-testid="website-contact-inbox">
  <header><h2>Μηνύματα ιστοσελίδας</h2><p>Ιδιωτικά αιτήματα επικοινωνίας · ξεχωριστά από τις συνομιλίες μελών.</p></header>
  <div class="inbox-tools"><label>Οργανισμός<select value={owner??''} disabled={busy} onchange={event=>{const next=event.currentTarget.value;if(owners.some(o=>o.id===next)){owner=next as Owner;offset=0;}}}>{#each owners as org (org.id)}<option value={org.id}>{org.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>{/each}</select></label><button class="admin-secondary" disabled={loading||busy} onclick={()=>refresh++}>Ανανέωση</button></div>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if loading}<p role="status">Φόρτωση…</p>
  {:else if data}
   <p>{data.total} μηνύματα</p>
   {#each data.items as row (row.id)}
    <article><header><strong>{subjects[row.subject]} · {row.sender_name}</strong><span>{row.archived?'Αρχειοθετημένο':'Ενεργό'} · {new Date(row.received_at).toLocaleString('el-CY',{timeZone:'Asia/Nicosia'})}</span></header>
     <p class="sender">{row.sender_email}</p><p class="message">{row.message}</p>
     <RecordActions label={'Ενέργειες μηνύματος: '+subjects[row.subject]+' · '+row.sender_name} context={[$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions.join(','),owner,row.id,row.archived].join(':')} disabled={busy}>
       {#snippet more()}
         <button class="admin-secondary" disabled={busy} onclick={()=>void archive(row)}>{row.archived?'Επαναφορά':'Αρχειοθέτηση'}</button>
       {/snippet}
     </RecordActions>
    </article>
   {:else}<p>Δεν υπάρχουν μηνύματα στη σελίδα.</p>{/each}
   <div class="inbox-tools"><button class="admin-secondary" disabled={offset===0||busy} onclick={()=>offset=Math.max(0,offset-limit)}>Προηγούμενη</button><button class="admin-secondary" disabled={offset+limit>=data.total||offset+limit>20000||busy} onclick={()=>offset+=limit}>Επόμενη</button></div>
  {/if}
 </section>
{/if}
<style>
 .contact-inbox{display:grid;gap:14px;margin-top:18px;min-width:0}.contact-inbox h2,.contact-inbox p{margin:0}.inbox-tools{display:flex;align-items:end;gap:12px;flex-wrap:wrap}.inbox-tools label{display:grid;gap:5px}.inbox-tools select{background:var(--admin-surface);color:inherit;padding:9px;min-height:44px;border:1px solid var(--admin-line)}.contact-inbox article{display:grid;gap:10px;padding:14px 0;border-top:1px solid var(--admin-line);overflow-wrap:anywhere;min-width:0}.contact-inbox article header{display:flex;justify-content:space-between;gap:8px;flex-wrap:wrap}.contact-inbox article header span,.sender{color:var(--admin-muted);font-size:13px}.message{white-space:pre-wrap}.contact-inbox article button{justify-self:start}
</style>
