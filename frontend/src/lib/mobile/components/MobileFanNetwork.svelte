<script lang="ts">
  import RecordActions from '../../public/RecordActions.svelte';
  import {onMount} from 'svelte';
  import {goto} from '$app/navigation';
  import {confirmFollowChange} from '../fan-action-guards.ts';
  import type {MobileAuthController} from '../controller.ts';
  import {networkViews,networkId,type NetworkView,type NetworkMember,type NetworkOwner,type NetworkAction,type NetworkMessage} from '../fan-community-network.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller,params}:{controller:MobileAuthController;params:Pick<URLSearchParams,'get'>}=$props();
  const sections={discover:'Αναζήτηση',requests:'Αιτήματα',sent:'Απεσταλμένα',following:'Ακολουθώ',followers:'Με ακολουθούν',blocked:'Αποκλεισμοί',muted:'Σίγαση'} as const;
  const labels={private:'Ιδιωτικό προφίλ',requested:'Σε έλεγχο από τον σύλλογο',listed:'Εγκεκριμένο προφίλ',changed:'Το προφίλ άλλαξε',declined:'Το αίτημα δεν εγκρίθηκε',suspended:'Το προφίλ έχει ανασταλεί'} as const;
  const selected=$derived(params.get('view')??'discover');
  const view=$derived(networkViews.find(item=>item===selected)??'discover');
  const member=$derived(params.get('member')), settings=$derived(selected==='settings'),thread=$derived(selected==='thread');
  const titleId=$props.id();
  let query=$state(''),draft=$state(''),status=$state(''),error=$state(''),loading=$state(true),busy=$state(false);
  let owner=$state<NetworkOwner|null>(null),rows=$state<NetworkMember[]>([]),next=$state<number|null>(null);
  let messages=$state<NetworkMessage[]>([]),older=$state<number|null>(null);
  let discoverable=$state(false),follows=$state(false),dm=$state(false),withdraw=$state(false);
  let alive=false,messageId='',lastBody='';
  function href(tab:string,id?:string|null,search?:string){
    const q=new URLSearchParams({tab:'home',channel:'members',view:tab});
    if(id)q.set('member',id);if(search)q.set('q',search);return '/app?'+q;
  }
  function applyOwner(value:NetworkOwner){
    owner=value;discoverable=value.discoverable;follows=value.allow_follows;dm=value.allow_messages;
  }
  function failure(cause:unknown){
    if(cause&&typeof cause==='object'&&'status' in cause){
      if(cause.status===401||cause.status===403||cause.status===404){rows=[];messages=[];draft='';return 'Η πρόσβαση δεν είναι διαθέσιμη.';}
      if(cause.status===429)return 'Έφτασες το όριο. Δοκίμασε αργότερα.';
      if(cause.status===409)return 'Η κατάσταση άλλαξε. Ανανέωσε τη σελίδα.';
    }
    return 'Η ενέργεια δεν ολοκληρώθηκε. Δοκίμασε ξανά.';
  }
  async function load(offset=0){
    loading=true;error='';
    try{
      const latest=await controller.getFanNetworkOwner();if(!alive)return;applyOwner(latest);
      if(settings||(!latest.listed && view!=='blocked' && view!=='muted'))return;
      if(thread){
        if(!networkId(member))throw new Error('member');
        const result=await controller.findFanMembers('member','',member);
        if(!alive)return;rows=result.items;
        if(!rows[0]?.can_message){messages=[];return;}
        const mail=await controller.fetchFanMail(member);
        if(alive){messages=mail.items;older=mail.next_before;}
      }else{
        const result=await controller.findFanMembers(view,params.get('q')??'',view==='member'?member:null,offset);
        if(alive){rows=offset?[...rows,...result.items.filter(n=>!rows.some(r=>r.member_id===n.member_id))]:result.items;next=result.next_offset;}
      }
    }catch(cause){if(alive)error=failure(cause);}finally{if(alive)loading=false;}
  }
  async function act(fn:()=>Promise<void>){
    if(busy)return;busy=true;status='';error='';
    try{await fn();}catch(cause){if(alive)error=failure(cause);}finally{if(alive)busy=false;}
  }
  function preferences(action:'submit'|'withdraw'|'preferences'){
    if(!owner)return;const version=owner.revision;
    void act(async()=>{const result=await controller.updateFanNetwork(action,version,discoverable,follows,dm);
      if(alive){applyOwner(result);withdraw=false;status='Οι αλλαγές αποθηκεύτηκαν.';}});
  }
  function relationship(row:NetworkMember,action:NetworkAction){
    if(action==='unfollow'&&!confirmFollowChange(row.relationship))return;
    if(action==='decline'&&!window.confirm('Να απορριφθεί το αίτημα από @'+row.handle+';'))return;
    if(busy||loading)return;
    if(action==='block'&&!window.confirm('Να αποκλειστεί ο λογαριασμός @'+row.handle+';'))return;
    if(action==='remove_follower'&&!window.confirm('Να αφαιρεθεί ο λογαριασμός @'+row.handle+' από τους ακολούθους σου;'))return;
    void act(async()=>{await controller.changeFanRelationship(row.member_id,action);
      if(alive){await load();if(alive)status='Η αλλαγή αποθηκεύτηκε.';}});
  }
  function send(event:SubmitEvent){
    event.preventDefault();if(!networkId(member)||!draft.trim())return;
    const recipient=member,body=draft.trim();
    if(body!==lastBody||!messageId){messageId=crypto.randomUUID();lastBody=body;}
    void act(async()=>{const result=await controller.sendFanMail(recipient,messageId,body);
      if(alive){messages=result.items;older=result.next_before;draft='';lastBody='';messageId='';status='Το μήνυμα στάλθηκε.';}});
  }
  function previous(){
    if(!networkId(member)||!older)return;const recipient=member,prior=older;
    void act(async()=>{const result=await controller.fetchFanMail(recipient,prior);
      if(alive){messages=[...result.items,...messages];older=result.next_before;}});
  }
  onMount(()=>{alive=true;query=params.get('q')??'';void load();return()=>{alive=false;};});
</script>

<section class="network" data-testid="fan-network" aria-labelledby={titleId}>
  <a class="back" href={thread?href('member',member):settings||view==='member'?href('discover'):'/app?tab=home'}><MobileIcon name="back" size={18}/>{thread?'Προφίλ':settings||view==='member'?'Κερκίδα':'Ροή συλλόγου'}</a>
  <header><h1 id={titleId}>{settings?'Ορατότητα & επικοινωνία':thread?'Προσωπικά μηνύματα':view==='member'?'Προφίλ φιλάθλου':'Κερκίδα'}</h1>
    {#if !settings}<a href={href('settings')}>Ρυθμίσεις προφίλ</a>{/if}</header>
  {#if error}<p role="alert">{error}</p><button disabled={busy||loading} onclick={()=>void load()}>Ανανέωση</button>{/if}
  {#if status}<p role="status">{status}</p>{/if}
  {#if loading&&!owner}<p role="status">Φόρτωση…</p>
  {:else if settings&&owner}
    <p class="state">{labels[owner.state]}</p>
    {#if !owner.has_profile}<a href="/app?tab=profile">Δημιουργία προφίλ φιλάθλου</a>
    {:else}
      {#if owner.can_request||owner.listed}
        <form onsubmit={event=>{event.preventDefault();preferences(owner?.listed?'preferences':'submit');}}>
          <label><input type="checkbox" bind:checked={discoverable} disabled={busy}/>Εμφάνιση στην αναζήτηση φιλάθλων</label>
          <label><input type="checkbox" bind:checked={follows} disabled={busy}/>Δέχομαι αιτήματα ακολούθησης</label>
          <label><input type="checkbox" bind:checked={dm} disabled={busy}/>Μηνύματα από μέλη που ακολουθούμε ο ένας τον άλλο</label>
          {#if !owner.listed}<p>Ο σύλλογος ελέγχει το όνομα χρήστη, το όνομα εμφάνισης, το βιογραφικό και την ενηλικίωση πριν εμφανιστεί το προφίλ σε άλλα μέλη.</p>{/if}
          <button class="primary" type="submit" disabled={busy||owner.state==='requested'}>{owner.listed?'Αποθήκευση':'Αίτημα ελέγχου'}</button>
        </form>
      {:else if owner.state!=='suspended'}<p>Ο κατάλογος προορίζεται για μέλη με επιβεβαιωμένη ενηλικίωση.</p>{/if}
      {#if owner.reference&&owner.state==='requested'}<p class="reference">Αριθμός ελέγχου <code>{owner.reference}</code></p>{/if}
      {#if owner.state==='listed'||owner.state==='requested'||owner.state==='changed'}
        {#if withdraw}<p>Να αποσυρθεί το προφίλ και να αφαιρεθούν οι συνδέσεις ακολούθησης;</p>
          <div class="actions"><button disabled={busy} onclick={()=>preferences('withdraw')}>Επιβεβαίωση απόσυρσης</button><button onclick={()=>withdraw=false}>Ακύρωση</button></div>
        {:else}<button disabled={busy} onclick={()=>withdraw=true}>Απόσυρση προφίλ</button>{/if}
      {/if}
    {/if}
  {:else if owner&&!owner.listed&&view!=='blocked'&&view!=='muted'}
    <p>{labels[owner.state]}</p><a class="primary" href={href('settings')}>Διαχείριση ορατότητας</a>
  {:else if thread}
    {#if rows[0]?.can_message}
      <h2>{rows[0].display_name} <small>@{rows[0].handle}</small></h2>
      {#if older}<button disabled={busy} onclick={previous}>Προηγούμενα μηνύματα</button>{/if}
      <ol class="messages">{#each messages as message (message.number)}<li class:outgoing={message.outgoing}>
        <strong>{message.outgoing?'Εγώ':rows[0].display_name}</strong><p>{message.body}</p>
        <time datetime={message.created_at}>{new Date(message.created_at).toLocaleString('el-CY',{timeZone:'Asia/Nicosia'})}</time></li>{/each}</ol>
      <form onsubmit={send}><label for={titleId+'-text'}>Μήνυμα</label><textarea id={titleId+'-text'} bind:value={draft} required maxlength="1000" rows="3"></textarea>
        <button class="primary" disabled={busy||!draft.trim()}>Αποστολή</button></form>
    {:else if !loading&&!error}<p>Η συνομιλία δεν είναι διαθέσιμη.</p>{/if}
  {:else if owner}
    {#if view!=='member'}<nav aria-label="Κατάλογος φιλάθλων">{#each Object.entries(sections) as [key,label]}
      <a href={href(key)} aria-current={key===view?'page':undefined}>{label}</a>{/each}</nav>{/if}
    {#if view==='discover'}<form class="search" onsubmit={event=>{event.preventDefault();void goto(href('discover',null,query.trim()));}}>
      <input bind:value={query} type="search" maxlength="64" aria-label="Όνομα ή όνομα χρήστη"/><button>Αναζήτηση</button></form>{/if}
    {#each rows as row (row.member_id)}
      <article>
        {#if view==='blocked'||view==='muted'}<h2>@{row.handle}</h2><RecordActions label={'Σύνδεση: @'+row.handle} context={`${$controller.user?.id}:${$controller.user?.role}:${view}:${row.member_id}`} >{#snippet more()}<button type="button" disabled={busy} onclick={()=>relationship(row,view==='blocked'?'unblock':'unmute')}>{view==='blocked'?'Άρση αποκλεισμού':'Άρση σίγασης'}</button>{/snippet}</RecordActions>
        {:else}
          <h2><a href={href('member',row.member_id)}>{row.display_name}</a> <small>@{row.handle}</small></h2>
          {#if row.bio}<p>{row.bio}</p>{/if}
          <RecordActions label={'Σύνδεση: '+row.display_name} context={`${$controller.user?.id}:${$controller.user?.role}:${view}:${row.member_id}:${row.relationship}:${row.inbound}:${row.can_message}:${row.allows_follows}`}>
            {#snippet primary()}
              {#if row.inbound==='pending'}
                <button type="button" disabled={busy||loading} class="primary" onclick={()=>relationship(row,'accept')}>Αποδοχή</button>
              {/if}
              {#if row.can_message}<a class="primary" href={href('thread',row.member_id)}>Μήνυμα</a>{/if}
              {#if row.relationship!=='active'&&row.relationship!=='pending'&&row.allows_follows}
                <button type="button" disabled={busy||loading} onclick={()=>relationship(row,'follow')}>Αίτημα ακολούθησης</button>
              {/if}
            {/snippet}
            {#snippet more()}
              {#if row.inbound==='pending'}
                <button type="button" data-danger disabled={busy||loading} onclick={()=>relationship(row,'decline')}>Απόρριψη</button>
              {/if}
              {#if row.relationship==='active'||row.relationship==='pending'}
                <button type="button" data-danger disabled={busy||loading} onclick={()=>relationship(row,'unfollow')}>{row.relationship==='pending'?'Ακύρωση αιτήματος':'Διακοπή ακολούθησης'}</button>
              {/if}
              {#if view==='member'}
                <button type="button" disabled={busy||loading} onclick={()=>relationship(row,'mute')}>Σίγαση</button>
                {#if row.inbound==='active'}<button type="button" data-danger disabled={busy||loading} onclick={()=>relationship(row,'remove_follower')}>Αφαίρεση ακολούθου</button>{/if}
                <button type="button" data-danger disabled={busy||loading} onclick={()=>relationship(row,'block')}>Αποκλεισμός</button>
              {/if}
            {/snippet}
          </RecordActions>
        {/if}
      </article>
    {/each}
    {#if !loading&&!rows.length&&!error}<p>{view==='member'?'Το προφίλ δεν είναι διαθέσιμο.':'Δεν βρέθηκαν μέλη.'}</p>{/if}
    {#if next!==null}<button disabled={busy||loading} onclick={()=>next!==null&&void load(next)}>Εμφάνιση επόμενων μελών</button>{/if}
  {/if}
</section>
<style>
  .network { max-width:790px;margin:auto;color:var(--lf-text); }
  header,.actions,nav,.search { display:flex;align-items:center;gap:12px;flex-wrap:wrap; }
  header { justify-content:space-between;margin:16px 0 20px; }
  h1 { font:800 var(--lf-workspace-title)/1.2 var(--lf-heading);margin:0; }
  h2 { font:700 var(--lf-workspace-section)/1.2 var(--lf-heading); }
  h2 small,.reference,time { font:400 14px/1.4 var(--lf-body);color:var(--lf-muted); }
  .back,nav a,a.primary,header a { display:inline-flex;align-items:center;gap:5px;min-height:44px; }
  a { color:var(--lf-accent); }
  nav { flex-wrap:nowrap;overflow-x:auto;border-bottom:1px solid var(--lf-line); }
  nav a { flex:none;color:var(--lf-muted); }
  nav a[aria-current] { border-bottom:2px solid var(--lf-accent);color:var(--lf-text); }
  article,form { border-top:1px solid var(--lf-line);padding:16px 0; }
  form { display:grid;gap:10px; }
  label { display:flex;gap:10px;align-items:center;min-height:40px; }
  button,input[type=search],textarea,.primary { min-height:44px;max-width:100%;box-sizing:border-box;font:inherit; }
  button,textarea,input[type=search] { background:var(--lf-surface);color:var(--lf-text);border:1px solid var(--lf-brand-edge);padding:8px 12px; }
  button,.primary { cursor:pointer;border-radius:var(--lf-radius); }
  .primary { background:var(--lf-accent);color:var(--lf-on-accent);padding:8px 16px;font-weight:700; }
  p,code,h2 { overflow-wrap:anywhere; }
  .messages { list-style:none;padding:0;display:grid;gap:12px; }
  .messages li { max-width:82%;justify-self:start;padding:12px;border-left:2px solid var(--lf-line);background:var(--lf-surface); }
  .messages .outgoing { justify-self:end;border-left-color:var(--lf-accent); }
  .messages p { white-space:pre-wrap;margin:5px 0; }
</style>
