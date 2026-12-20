<script lang="ts">
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import IconAction from '../../../lib/public/IconAction.svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';

  type Reel = {id:string;title:string;caption:string;media_url:string;revision:number;published_at:string|null;published_matches_draft:boolean|null};
  type Comment = {id:string;parent_id:string|null;body:string;state:'pending'|'approved';created_at:string};
  type Page<T> = {items:T[];next_offset:number|null};
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const user=$derived($auth.status==='authenticated'?$auth.session?.user:null);
  const owners=$derived(user&&hasAdminPermission(user.permissions,'news:read')?user.organizations.filter(o=>['lefteria_fc','lefteria_fc_academy'].includes(o.id)):[]);
  const canEdit=$derived(!!user&&hasAdminPermission(user.permissions,'news:write'));
  const canPublish=$derived(canEdit&&(user?.role==='super_admin'||user?.role==='manager'));
  let chosen=$state(''),offset=$state(0),refresh=$state(0);
  const owner=$derived(owners.some(o=>o.id===chosen)?chosen:owners[0]?.id??'');
  let rows=$state<Reel[]>([]),next=$state<number|null>(null),loading=$state(false),busy=$state(false),error=$state(''),status=$state('');
  let editing=$state<{id:string;revision:number;title:string;caption:string;media_url:string}|null>(null);
  let reviewing=$state<Reel|null>(null),comments=$state<Comment[]>([]),commentOffset=$state(0),commentNext=$state<number|null>(null),commentsLoading=$state(false);
  const base='/api/admin/fan-reels';
  const href=(path:string,start=0)=>base+path+'?'+new URLSearchParams({organization_id:owner,offset:String(start)});

  async function request<T>(url:string,options:RequestInit={}):Promise<T>{
    const res=await fetch(url,{credentials:'same-origin',cache:'no-store',...options});
    if(res.status===401){auth.invalidateSession();throw Error('Η συνεδρία έληξε.');}
    if(res.status===403)throw Error('Η πρόσβασή σας σε αυτόν τον οργανισμό άλλαξε.');
    if(res.status===409)throw Error('Το Reel άλλαξε. Φορτώστε ξανά την τελευταία έκδοση.');
    if(res.status===422)throw Error('Ελέγξτε τον τίτλο, τη λεζάντα και τον σύνδεσμο του βίντεο.');
    if(!res.ok)throw Error('Αδυναμία επικοινωνίας με την υπηρεσία.');
    return res.json();
  }
  function failure(reason:unknown){return reason instanceof Error?reason.message:'Η ενέργεια δεν ολοκληρώθηκε.';}
  $effect(()=>{
    void user?.id;void owner;
    editing=null;reviewing=null;offset=0;commentOffset=0;status='';
  });
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  $effect(()=>{
    const organization=owner,actor=user?.id,start=offset,revision=refresh;void revision;
    rows=[];next=null;error='';
    if(!browser||!actor||!organization){loading=false;return;}
    const cancel=new AbortController();loading=true;
    request<Page<Reel>>(href('',start),{signal:cancel.signal}).then(page=>{
      if(!cancel.signal.aborted){rows=page.items;next=page.next_offset;}
    }).catch(reason=>{if(!cancel.signal.aborted)error=failure(reason);})
      .finally(()=>{if(!cancel.signal.aborted)loading=false;});
    return ()=>cancel.abort();
  });
  $effect(()=>{
    const reel=reviewing,organization=owner,actor=user?.id,start=commentOffset,revision=refresh;void revision;
    comments=[];commentNext=null;
    if(!browser||!actor||!organization||!reel||!canPublish){commentsLoading=false;return;}
    const cancel=new AbortController();commentsLoading=true;
    request<Page<Comment>>(href('/'+reel.id+'/comments',start),{signal:cancel.signal}).then(page=>{
      if(!cancel.signal.aborted){comments=page.items;commentNext=page.next_offset;}
    }).catch(reason=>{if(!cancel.signal.aborted)error=failure(reason);})
      .finally(()=>{if(!cancel.signal.aborted)commentsLoading=false;});
    return ()=>cancel.abort();
  });
  async function save(path:string,method:'POST'|'PUT',body:unknown,message:string){
    if(busy||!owner||!user)return false;
    const organization=owner,actor=user.id;busy=true;error='';status='';
    try{
      const result=await request<{updated:boolean}>(href(path),{method,headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)});
      if(owner!==organization||user?.id!==actor)return false;
      if(result.updated!==true)throw Error('Η υπηρεσία δεν επιβεβαίωσε την αλλαγή.');
      status=message;refresh++;return true;
    }catch(reason){if(owner===organization&&user?.id===actor)error=failure(reason);return false;}
    finally{busy=false;}
  }
  function switchOwner(value:string){chosen=value;offset=0;editing=null;reviewing=null;status='';}
  function edit(reel?:Reel){
    editing=reel?{id:reel.id,revision:reel.revision,title:reel.title,caption:reel.caption,media_url:reel.media_url}:
      {id:crypto.randomUUID(),revision:0,title:'',caption:'',media_url:''};
    reviewing=null;status='';
  }
  async function storeDraft(event:SubmitEvent){
    event.preventDefault();if(!editing||!canEdit)return;
    const draft=editing;
    if(await save('/'+draft.id,'PUT',{expected_version:draft.revision,title:draft.title.trim(),caption:draft.caption.trim(),media_url:draft.media_url.trim()},'Το πρόχειρο αποθηκεύτηκε.'))editing=null;
  }
  function publication(reel:Reel,publish:boolean){
    if(canPublish)void save('/'+reel.id+'/publication','POST',{expected_version:reel.revision,publish},publish?'Το Reel δημοσιεύτηκε.':'Το Reel αποσύρθηκε από την εφαρμογή.');
  }
</script>

<svelte:head><title>Επίσημα Reels | Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="news" busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <section class="reel-editor" aria-labelledby="official-reel-heading" data-testid="admin-official-reels">
      <header><p class="admin-eyebrow">ΕΦΑΡΜΟΓΗ ΦΙΛΑΘΛΩΝ</p><h1 id="official-reel-heading">Επίσημα Reels</h1></header>
      {#if !owner}<p role="alert">Απαιτείται πρόσβαση στο περιεχόμενο του συλλόγου.</p>
      {:else}
        <div class="actions"><label>Οργανισμός <select value={owner} disabled={busy} onchange={e=>switchOwner(e.currentTarget.value)}>
          {#each owners as org}<option value={org.id}>{org.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>{/each}
        </select></label>
        {#if canEdit}<button class="admin-primary" onclick={()=>edit()} disabled={busy}>Νέο Reel</button>{/if}</div>
        {#if error}<p role="alert">{error}</p><button onclick={()=>refresh++}>Ανανέωση</button>{/if}
        {#if status}<p role="status">{status}</p>{/if}
        {#if editing}
          <form class="admin-panel" onsubmit={storeDraft}>
            <h2>{editing.revision?'Επεξεργασία προχείρου':'Νέο πρόχειρο'}</h2>
            <label>Τίτλος<input bind:value={editing.title} required maxlength="120"/></label>
            <label>Λεζάντα<textarea bind:value={editing.caption} maxlength="1000" rows="3"></textarea></label>
            <label>Σύνδεσμος βίντεο<input type="url" bind:value={editing.media_url} required maxlength="2048" aria-describedby="reel-media-help"/></label>
            <small id="reel-media-help">Βίντεο MP4 ή WebM του συλλόγου, YouTube, Instagram Reel, TikTok ή Facebook Reel.</small>
            <div class="actions"><button class="admin-primary" disabled={busy}>Αποθήκευση προχείρου</button>
              <button type="button" disabled={busy} onclick={()=>editing=null}>Ακύρωση</button></div>
          </form>
        {/if}
        {#if loading}<p role="status">Φόρτωση…</p>{:else if !rows.length}<p>Δεν υπάρχουν Reels για αυτόν τον οργανισμό.</p>
        {:else}{#each rows as row (row.id)}
          <article class="admin-panel"><h2>{row.title}</h2>
            <p>{row.published_at?(row.published_matches_draft?'Δημοσιευμένο':'Δημοσιευμένο · Υπάρχει νέο πρόχειρο'):'Πρόχειρο'}</p>
            {#if row.caption}<p>{row.caption}</p>{/if}
            {#snippet reelMore()}
              {#if canPublish}
                {#if !row.published_matches_draft}<button class="admin-primary" disabled={busy} onclick={()=>publication(row,true)}>Δημοσίευση</button>{/if}
                {#if row.published_at}<button disabled={busy} onclick={()=>publication(row,false)}>Απόσυρση</button>{/if}
                <button disabled={busy} onclick={()=>{reviewing=row;editing=null;commentOffset=0;}}>Έλεγχος σχολίων</button>
              {/if}
            {/snippet}
            <RecordActions label={'Ενέργειες: '+row.title} context={[user?.id,user?.role,user?.permissions.join(','),owner,row.id,row.revision,canEdit,canPublish].join(':')} disabled={busy} more={canPublish?reelMore:undefined}>
              {#snippet primary()}
                <IconAction action="view" label="Προεπισκόπηση βίντεο" aria-label={'Προεπισκόπηση βίντεο '+row.title} href={row.media_url} target="_blank" rel="noopener noreferrer"/>
                {#if canEdit}<IconAction action="edit" label="Επεξεργασία" aria-label={'Επεξεργασία Reel '+row.title} disabled={busy} onclick={()=>edit(row)}/>{/if}
              {/snippet}
            </RecordActions>
            {#if reviewing?.id===row.id}
              <section aria-label="Έλεγχος σχολίων"><h3>Σχόλια</h3>
                {#if commentsLoading}<p role="status">Φόρτωση…</p>{:else if !comments.length}<p>Δεν υπάρχουν σχόλια.</p>
                {:else}{#each comments as comment (comment.id)}<div class="comment">
                  <small>{comment.state==='pending'?'Υπό έλεγχο':'Εγκεκριμένο'}{comment.parent_id?' · Απάντηση':''}</small><p>{comment.body}</p>
                  <RecordActions label={'Ενέργειες σχολίου: '+comment.body.slice(0,60)} context={[user?.id,user?.role,user?.permissions.join(','),owner,row.id,comment.id,comment.state,canPublish].join(':')} disabled={busy}>
                    {#snippet more()}
                      {#if comment.state==='pending'}<button disabled={busy} onclick={()=>void save('/'+row.id+'/comments/'+comment.id,'POST',{approve:true},'Το σχόλιο εγκρίθηκε.')}>Έγκριση</button>{/if}
                      <button disabled={busy} onclick={()=>void save('/'+row.id+'/comments/'+comment.id,'POST',{approve:false},'Το σχόλιο αφαιρέθηκε.')}>Αφαίρεση</button>
                    {/snippet}
                  </RecordActions>
                </div>{/each}{/if}
                <div class="actions">{#if commentOffset>0}<button onclick={()=>commentOffset=Math.max(0,commentOffset-50)}>Προηγούμενα σχόλια</button>{/if}
                {#if commentNext!==null}<button onclick={()=>commentOffset=commentNext??0}>Επόμενα σχόλια</button>{/if}
                <button onclick={()=>reviewing=null}>Κλείσιμο</button></div>
              </section>
            {/if}
          </article>
        {/each}{/if}
        <nav class="actions" aria-label="Σελίδες Reels">{#if offset>0}<button onclick={()=>offset=Math.max(0,offset-20)}>Προηγούμενη σελίδα</button>{/if}
        {#if next!==null}<button onclick={()=>offset=next??0}>Επόμενη σελίδα</button>{/if}</nav>
      {/if}
    </section>
  </AdminFrame>
{:else}<AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>{/if}
<style>
  .reel-editor {display:grid;gap:18px;max-width:960px;overflow-wrap:anywhere}
  h1,h2,h3,p {margin:0}
  .admin-panel,.comment {display:grid;gap:12px;padding:18px}
  .actions {display:flex;gap:10px;align-items:end;flex-wrap:wrap}
  label {display:grid;gap:5px}
  input,textarea,select,button {font:inherit;color:var(--admin-text);background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:5px;padding:9px}
  button {cursor:pointer;min-height:44px} .admin-primary{background:var(--admin-accent);color:#16130d}
  .comment {border-top:1px solid var(--admin-line)}
  section{display:grid;gap:10px}textarea{resize:vertical}
</style>
