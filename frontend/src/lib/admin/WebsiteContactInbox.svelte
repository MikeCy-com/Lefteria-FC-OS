<script lang="ts">
  import ExpandableText from '../ui/ExpandableText.svelte';
  import {getContext,onMount,tick,untrack} from 'svelte';
  import AdminListControls from './AdminListControls.svelte';
  import AdminFilterBar from './AdminFilterBar.svelte';
  import {orderRecords,clearOnLeave,type ListOrder} from './records-table.ts';
  import {browser} from '$app/env';
  import {page} from '$app/state';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {adminOrganizationsFor} from './admin-organization.ts';
  import RecordActions from '../public/RecordActions.svelte';
  import {contactSubjects as subjects,contactInboxPath,contactPageSize,inboxReview,inboxOwner,
    readContactTimeline,InboxAccessError,type ContactMessage as Message,type ContactOffsets} from './admin-inbox.ts';
  import {useAdminInbox} from './admin-inbox.svelte.ts';

  const notifications=useAdminInbox();
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const owners=$derived($auth.status==='authenticated'&&$auth.session?.user.role==='super_admin'
    ?adminOrganizationsFor($auth.session.user):[]);
  const review=$derived(inboxReview(page.url.search,'contact'));
  const scopes=$derived(owners.filter(owner=>review&&(review.owner===null||review.owner===owner)));
  const identity=$derived(JSON.stringify([$auth.session?.user.id,owners,page.url.search]));
  const initial=$derived<ContactOffsets>(review?.owner?{[review.owner]:review.offset}:{});
  let navigation=$state.raw<{key:string;history:ContactOffsets[]}>();
  const history=$derived(navigation?.key===identity?navigation.history:[initial]);
  const offsets=$derived(history[history.length-1]);
  type Timeline=Awaited<ReturnType<typeof readContactTimeline>>;
  let result=$state.raw<{key:string;page:Timeline}>();
  const data=$derived(result?.key===identity?result.page:null);
  const orders:ListOrder<Message>[]=[
    {label:'Παλαιότερα πρώτα',by:m=>Date.parse(m.received_at)},
    {label:'Αποστολέας · Α–Ω',by:m=>m.sender_name},
    {label:'Θέμα · Α–Ω',by:m=>subjects[m.subject]}
  ];
  type View='all'|'active'|'archived';
  let view=$state<View>('all'),query=$state(''),order=$state(-1);
  const items=$derived(data?.items??[]);
  const archived=$derived(items.filter(m=>m.archived).length);
  const modes=$derived([{id:'all',label:'Όλα',count:items.length},
    {id:'active',label:'Ενεργά',count:items.length-archived},
    {id:'archived',label:'Αρχείο',count:archived}] as const);
  const shown=$derived(orderRecords(items.filter(m=>view==='all'||m.archived===(view==='archived')),orders[order],query,
    m=>[m.sender_name,m.sender_email,subjects[m.subject],m.message,inboxOwner(m.organization_id)].join(' ')));
  function reset(){view='all';query='';order=-1;}
  let target=$state('');
  function followLink(){
    reset();
    target=location.hash.slice(1);
  }
  onMount(()=>{
    const cleanup=clearOnLeave(reset);
    window.addEventListener('hashchange',followLink);
    return ()=>{cleanup();window.removeEventListener('hashchange',followLink);};
  });
  $effect(()=>{void page.url.hash;void identity;followLink();});
  $effect(()=>{
    const id=target;
    if(loading||!id||!shown.some(m=>'message-'+m.id===id))return;
    void tick().then(()=>{
      if(id!==target||location.hash!=='#'+id)return;
      const article=document.getElementById(id);
      if(article){article.focus();target='';}
    });
  });
  let refresh=$state(0),loading=$state(false),busy=$state(false),error=$state('');
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'short',timeStyle:'short'});
  class ContactUpdateError extends Error {}

  function selectRecipient(value:string){
    if(busy)return;
    if(value==='')void goto(contactInboxPath);
    else if(owners.some(owner=>owner===value))void goto(contactInboxPath+'?organization_id='+value);
  }
  function previous(){
    if(busy||loading)return;
    if(history.length>1)navigation={key:identity,history:history.slice(0,-1)};
    else if(review?.owner)navigation={key:identity,history:[{[review.owner]:Math.max(0,(offsets[review.owner]??0)-contactPageSize)}]};
  }
  $effect(()=>{
    // Identity includes the actor, granted owners and selected recipient.
    // A session refresh with identical grants must not repeat a denied read.
    const key=identity,recipients=untrack(()=>scopes),start=offsets;
    void refresh;
    result=undefined;error='';loading=false;
    if(!browser||!recipients.length||!untrack(()=>$auth.session?.user.id))return;
    const controller=new AbortController();
    const current=()=>!controller.signal.aborted&&key===identity;
    loading=true;
    void readContactTimeline(recipients,start,controller.signal,()=>auth.bootstrap()).then(page=>{
      if(current())result={key,page};
    }).catch(cause=>{
      if(!current())return;
      if(cause instanceof InboxAccessError&&cause.status===401){auth.invalidateSession();return;}
      error=cause instanceof InboxAccessError?'Η πρόσβαση δεν επιτρέπεται.':'Τα μηνύματα δεν επαληθεύτηκαν.';
    }).finally(()=>{if(current())loading=false;});
    return ()=>controller.abort();
  });

  async function archive(row:Message){
    const scope=row.organization_id,key=identity;
    if(busy||loading||!$auth.session?.user.id||!scopes.includes(scope)||
      !data?.items.some(item=>item.id===row.id&&item.organization_id===scope&&item.archived===row.archived))return;
    busy=true;error='';
    try{
      const response=await fetch('/api/admin/website/contact-inbox?organization_id='+encodeURIComponent(scope),{
        method:'POST',credentials:'same-origin',cache:'no-store',redirect:'error',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({id:row.id,expected_archived:row.archived,archived:!row.archived})});
      if(key!==identity)return;
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){
        result=undefined;notifications.reset();void auth.bootstrap();
        throw new ContactUpdateError('Η πρόσβαση δεν επιτρέπεται.');
      }
      if(response.status===409)throw new ContactUpdateError('Το μήνυμα άλλαξε. Ανανεώστε τη λίστα.');
      if(!response.ok)throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      const confirmed:unknown=await response.json();
      if(key!==identity)return;
      if(!confirmed||typeof confirmed!=='object'||(confirmed as {updated?:unknown}).updated!==true)
        throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      notifications.reset();
      refresh++;
    }catch(cause){
      if(key===identity)error=cause instanceof ContactUpdateError?cause.message:'Η αλλαγή δεν επιβεβαιώθηκε.';
    }finally{busy=false;}
  }
</script>

{#if owners.length}
  <section class="admin-panel contact-inbox" aria-label="Εισερχόμενα ιστοσελίδας" data-testid="website-contact-inbox">
    <div class="inbox-tools">
      {#if owners.length>1}
        <label>Παραλήπτης
          <select value={scopes.length?review?.owner??'':'invalid'} disabled={busy}
            onchange={event=>selectRecipient(event.currentTarget.value)}>
            {#if !scopes.length}<option value="invalid" disabled>Επιλέξτε παραλήπτη</option>{/if}
            <option value="">Όλοι</option>
            {#each owners as org (org)}<option value={org}>{inboxOwner(org)}</option>{/each}
          </select>
        </label>
      {/if}
      {#if scopes.length}
        <button type="button" class="admin-secondary" disabled={loading||busy} onclick={()=>refresh++}>Ανανέωση</button>
      {/if}
    </div>
    {#if !scopes.length}
      <p role="alert">Ο σύνδεσμος δεν είναι διαθέσιμος. <a href={contactInboxPath}>Όλα τα μηνύματα</a></p>
    {/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if loading}<p role="status">Φόρτωση μηνυμάτων…</p>
    {:else if data}
      {#each data.failed as failed (failed.owner)}
        <p role="alert">{inboxOwner(failed.owner)} · {failed.denied?'Χωρίς πρόσβαση.':'Τα μηνύματα δεν είναι διαθέσιμα.'}</p>
      {/each}
      {#if data.failed.length<scopes.length}
        <p class="admin-muted">{data.failed.length?'Διαθέσιμα':'Σύνολο'} · {data.total} {data.total===1?'μήνυμα':'μηνύματα'} μαζί με τα αρχειοθετημένα</p>
        {#if items.length}
          <AdminFilterBar label="Μηνύματα στη σελίδα" items={modes} selected={view} disabled={busy} onSelect={v=>view=v}/>
          <AdminListControls label="Φίλτρα μηνυμάτων" searchLabel="Αναζήτηση στη σελίδα"
            bind:query bind:order {orders} {reset} disabled={busy} filtered={view!=='all'}/>
          <p role="status">Στη σελίδα · {shown.length} από {items.length}</p>
        {/if}
        {#each shown as row (row.id)}
          <article id={'message-'+row.id} tabindex="-1">
            <header>
              <strong>{subjects[row.subject]} · {row.sender_name}</strong>
              <span>{inboxOwner(row.organization_id)} · {row.archived?'Αρχειοθετημένο':'Ενεργό'} · {date.format(new Date(row.received_at))}</span>
            </header>
            <p class="sender">{row.sender_email}</p><p class="message"><ExpandableText text={row.message} context={row.sender_name}/></p>
            <RecordActions label={'Ενέργειες μηνύματος: '+subjects[row.subject]+' · '+row.sender_name}
              context={[identity,row.organization_id,row.id,row.archived].join(':')} disabled={busy}>
              {#snippet more()}
                <button type="button" class="admin-secondary" data-danger={!row.archived||undefined} disabled={busy}
                  onclick={()=>{if(row.archived||window.confirm('Να μεταφερθεί το μήνυμα στο αρχείο; Μπορείτε να το επαναφέρετε αργότερα.'))void archive(row);}}>
                  {row.archived?'Επαναφορά':'Αρχειοθέτηση'}
                </button>
              {/snippet}
            </RecordActions>
          </article>
        {:else}
          <p>{items.length?'Δεν βρέθηκαν μηνύματα σε αυτή τη σελίδα. Δοκίμασε άλλα φίλτρα.':'Δεν υπάρχουν διαθέσιμα μηνύματα στη σελίδα.'}</p>
        {/each}
        {#if data.more&&data.failed.length}
          <p class="admin-muted">Για να δεις παλαιότερα μηνύματα, επίλεξε τον διαθέσιμο παραλήπτη ή δοκίμασε ανανέωση.</p>
        {/if}
        {#if data.capped&&!data.more}<p>Έφτασες στο όριο του ιστορικού.</p>{/if}
        {#if data.more||history.length>1||review?.offset}
          <div class="inbox-tools">
            <button type="button" class="admin-secondary" disabled={busy||history.length===1&&(!review?.owner||!offsets[review.owner])}
              onclick={previous}>Προηγούμενη</button>
            <button type="button" class="admin-secondary" disabled={busy||!data.more||!!data.failed.length}
              onclick={()=>{if(data)navigation={key:identity,history:[...history,data.next]};}}>Επόμενη</button>
          </div>
        {/if}
      {/if}
    {/if}
  </section>
{/if}
<style>
  .contact-inbox { display:grid; gap:14px; min-width:0; }
  .contact-inbox article:target { border-inline-start:3px solid var(--admin-accent); padding-inline-start:12px; scroll-margin-block-start:90px; }
  .contact-inbox p { margin:0; }
  .inbox-tools,article header { display:flex; align-items:end; gap:8px 12px; flex-wrap:wrap; }
  .inbox-tools label { display:grid; gap:5px; }
  .contact-inbox article { display:grid; grid-template-columns:minmax(0,1fr) auto; gap:6px 12px; padding:14px 0 2px; border-top:1px solid var(--admin-line); overflow-wrap:anywhere; min-width:0; }
  article header,article .sender { grid-column:1; }
  article .message { grid-column:1/-1; }
  article :global(.lf-record-actions) { grid-column:2; grid-row:1/3; align-self:start; }
  article header { justify-content:space-between; }
  article header span,.sender { color:var(--admin-muted); font-size:.875rem; }
  .message { white-space:pre-wrap; }
</style>
