<script lang="ts">
  import {getContext,tick} from 'svelte';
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
  let search=$state(''),stage=$state('all'),savedDraft=$state('');
  let titleInput=$state<HTMLInputElement>(),searchInput=$state<HTMLInputElement>();
  const stages={draft:'Πρόχειρο',published:'Δημοσιευμένο',changed:'Δημοσιευμένο · Υπάρχει νέο πρόχειρο'};
  const stageOf=(row:Reel):keyof typeof stages=>!row.published_at?'draft':row.published_matches_draft?'published':'changed';
  const plain=(value:string)=>value.normalize('NFD').replace(/\p{M}/gu,'').toLocaleUpperCase('el').trim();
  const query=$derived(plain(search));
  const visible=$derived(rows.filter(row=>(stage==='all'||stageOf(row)===stage)&&(!query||plain(row.title+' '+row.caption).includes(query))));
  const dirty=$derived(!!editing&&JSON.stringify(editing)!==savedDraft);
  const mayReplace=()=>!busy&&(!dirty||window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές του Reel;'));
  function resetView(){
    stage='all';search='';reviewing=null;commentOffset=0;
  }
  function changePage(page:number){
    resetView();offset=page;
  }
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
    editing=null;savedDraft='';resetView();offset=0;status='';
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
  function switchOwner(select:HTMLSelectElement){
    if(!mayReplace()){select.value=owner;return;}
    chosen=select.value;offset=0;editing=null;reviewing=null;status='';
  }
  async function edit(reel?:Reel){
    if(editing&&editing.id===reel?.id){titleInput?.focus();return;}
    if(!mayReplace())return;
    editing=reel?{id:reel.id,revision:reel.revision,title:reel.title,caption:reel.caption,media_url:reel.media_url}:
      {id:crypto.randomUUID(),revision:0,title:'',caption:'',media_url:''};
    savedDraft=JSON.stringify(editing);
    reviewing=null;status='';
    await tick();
    titleInput?.focus();
    titleInput?.scrollIntoView({block:'center'});
  }
  async function review(row:Reel){
    if(!mayReplace())return;
    reviewing=row;editing=null;savedDraft='';commentOffset=0;
    await tick();
    const heading=document.getElementById('review-comments');
    heading?.focus({preventScroll:true});
    heading?.scrollIntoView({block:'start'});
  }
  async function storeDraft(event:SubmitEvent){
    event.preventDefault();if(!editing||!canEdit)return;
    const draft=editing;
    if(await save('/'+draft.id,'PUT',{expected_version:draft.revision,title:draft.title.trim(),caption:draft.caption.trim(),media_url:draft.media_url.trim()},'Το πρόχειρο αποθηκεύτηκε.')){
      editing=null;savedDraft='';
    }
  }
  function publication(reel:Reel,publish:boolean){
    if(!canPublish||busy)return;
    if(!publish&&!window.confirm('Να αποσυρθεί το Reel «'+reel.title+'» από την εφαρμογή;'))return;
    void save('/'+reel.id+'/publication','POST',{expected_version:reel.revision,publish},publish?'Το Reel δημοσιεύτηκε.':'Το Reel αποσύρθηκε από την εφαρμογή.');
  }
</script>

<svelte:head><title>Επίσημα Reels | Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="news" busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <section class="reel-editor" aria-labelledby="official-reel-heading" data-testid="admin-official-reels">
      <header class="admin-workspace-intro"><h1 class="admin-repeat-title" id="official-reel-heading">Επίσημα Reels</h1></header>
      {#if !owner}<p role="alert">Απαιτείται πρόσβαση στο περιεχόμενο του συλλόγου.</p>
      {:else}
        <div class="actions reel-tools"><label>Οργανισμός <select value={owner} disabled={busy} onchange={e=>switchOwner(e.currentTarget)}>
          {#each owners as org}<option value={org.id}>{org.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>{/each}
        </select></label>
        <label>Αναζήτηση στη σελίδα
          <input type="search" bind:this={searchInput} bind:value={search} maxlength="120" placeholder="Τίτλος ή λεζάντα" oninput={()=>reviewing=null}/>
        </label>
        <label>Κατάσταση
          <select bind:value={stage} onchange={()=>reviewing=null}>
            <option value="all">Όλα τα Reels</option>
            <option value="draft">Πρόχειρα</option>
            <option value="published">Δημοσιευμένα</option>
            <option value="changed">Δημοσιευμένα με αλλαγές</option>
          </select>
        </label>
        {#if canEdit}<button type="button" class="admin-primary" onclick={()=>edit()} disabled={busy}>Νέο Reel</button>{/if}</div>
        {#if error}<p role="alert">{error}</p><button onclick={()=>refresh++}>Ανανέωση</button>{/if}
        {#if status}<p role="status">{status}</p>{/if}
        {#if editing}
          <form class="admin-panel" onsubmit={storeDraft} aria-busy={busy}>
            <h2>{editing.revision?'Επεξεργασία προχείρου':'Νέο πρόχειρο'}</h2>
            <label>Τίτλος<input bind:this={titleInput} bind:value={editing.title} disabled={busy} required maxlength="120"/></label>
            <label>Λεζάντα<textarea bind:value={editing.caption} disabled={busy} maxlength="1000" rows="3"></textarea></label>
            <label>Σύνδεσμος βίντεο<input type="url" bind:value={editing.media_url} disabled={busy} required maxlength="2048" aria-describedby="reel-media-help"/></label>
            <small id="reel-media-help">Βίντεο MP4 ή WebM του συλλόγου, YouTube, Instagram Reel, TikTok ή Facebook Reel.</small>
            <div class="actions"><button class="admin-primary" disabled={busy}>Αποθήκευση προχείρου</button>
              <button type="button" disabled={busy} onclick={()=>{if(mayReplace()){editing=null;savedDraft='';}}}>Ακύρωση</button>
              {#if dirty}<small>Μη αποθηκευμένες αλλαγές.{#if canPublish} Η δημοσίευση αφορά το αποθηκευμένο πρόχειρο.{/if}</small>{/if}
            </div>
          </form>
        {/if}
        {#if loading}<p role="status">Φόρτωση…</p>
        {:else if rows.length}
          <div class="actions reel-count">
            <p role="status">{visible.length} από {rows.length} · Σελίδα {Math.floor(offset/20)+1}</p>
            {#if search||stage!=='all'}<button type="button" onclick={()=>{resetView();searchInput?.focus()}}>Καθαρισμός</button>{/if}
          </div>
          {#if !visible.length}<p>Δεν βρέθηκαν Reels με αυτά τα φίλτρα σε αυτή τη σελίδα.</p>{/if}
          <div class="reel-grid">
          {#each visible as row (row.id)}
          <article class="admin-panel" class:expanded={reviewing?.id===row.id}>
            <p class="stage" class:changed={stageOf(row)==='changed'}>{stages[stageOf(row)]}</p>
            <h2>{row.title}</h2>
            {#if row.caption}<p>{row.caption}</p>{/if}
            <RecordActions label={'Ενέργειες: '+row.title} context={[user?.id,user?.role,user?.permissions.join(','),owner,row.id,row.revision,canEdit,canPublish,reviewing?.id].join(':')} disabled={busy}>
              {#snippet primary()}
                {#if canPublish&&!row.published_matches_draft}<button type="button" class="admin-primary" disabled={busy} onclick={()=>publication(row,true)}>Δημοσίευση</button>{/if}
                <IconAction action="view" label="Προεπισκόπηση βίντεο" aria-label={'Προεπισκόπηση βίντεο '+row.title} href={row.media_url} target="_blank" rel="noopener noreferrer"/>
              {/snippet}
              {#snippet more()}
                {#if canEdit}
                  <button type="button" disabled={busy} onclick={()=>edit(row)}>{editing?.id===row.id?'Επιστροφή στο πρόχειρο':'Επεξεργασία'}</button>
                {/if}
                {#if canPublish}
                  <button type="button" disabled={busy} aria-expanded={reviewing?.id===row.id} onclick={()=>review(row)}>Έλεγχος σχολίων</button>
                  {#if row.published_at}<button type="button" data-danger disabled={busy} onclick={()=>publication(row,false)}>Απόσυρση</button>{/if}
                {/if}
              {/snippet}
            </RecordActions>
            {#if canPublish&&reviewing?.id===row.id}
              <section aria-label="Έλεγχος σχολίων"><h3 tabindex="-1" id="review-comments">Σχόλια · {row.title}</h3>
                {#if commentsLoading}<p role="status">Φόρτωση…</p>{:else if !comments.length&&!error}<p>Δεν υπάρχουν σχόλια.</p>
                {:else}{#each comments as comment (comment.id)}<div class="comment">
                  <small>{comment.state==='pending'?'Υπό έλεγχο':'Εγκεκριμένο'}{comment.parent_id?' · Απάντηση':''}</small><p>{comment.body}</p>
                  <RecordActions label={'Ενέργειες σχολίου: '+comment.body.slice(0,60)} context={[user?.id,user?.role,user?.permissions.join(','),owner,row.id,comment.id,comment.state,canPublish].join(':')} disabled={busy}>
                    {#snippet primary()}
                      {#if comment.state==='pending'}<button type="button" class="admin-primary" disabled={busy} onclick={()=>void save('/'+row.id+'/comments/'+comment.id,'POST',{approve:true},'Το σχόλιο εγκρίθηκε.')}>Έγκριση</button>{/if}
                    {/snippet}
                    {#snippet more()}
                      <button type="button" data-danger disabled={busy} onclick={()=>{if(canPublish&&window.confirm('Να αφαιρεθεί το σχόλιο από το Reel «'+row.title+'»;'))void save('/'+row.id+'/comments/'+comment.id,'POST',{approve:false},'Το σχόλιο αφαιρέθηκε.');}}>Αφαίρεση</button>
                    {/snippet}
                  </RecordActions>
                </div>{/each}{/if}
                <div class="actions">{#if commentOffset>0}<button onclick={()=>commentOffset=Math.max(0,commentOffset-50)}>Προηγούμενα σχόλια</button>{/if}
                {#if commentNext!==null}<button onclick={()=>commentOffset=commentNext??0}>Επόμενα σχόλια</button>{/if}
                <button onclick={()=>reviewing=null}>Κλείσιμο</button></div>
              </section>
            {/if}
          </article>
          {/each}
          </div>
        {:else if !error}<p>Δεν υπάρχουν Reels σε αυτή τη σελίδα του οργανισμού.</p>{/if}
        <nav class="admin-pager actions" aria-label="Σελίδες Reels">{#if offset>0}<button disabled={busy} onclick={()=>changePage(Math.max(0,offset-20))}>Προηγούμενη σελίδα</button>{/if}
        {#if next!==null}<button disabled={busy} onclick={()=>changePage(next??0)}>Επόμενη σελίδα</button>{/if}</nav>
      {/if}
    </section>
  </AdminFrame>
{:else}<AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>{/if}
<style>
  .reel-editor {display:grid;grid-template-columns:minmax(0,1fr);gap:14px;overflow-wrap:anywhere}
  .reel-editor .reel-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,400px),1fr));gap:14px}
  .reel-editor .reel-grid article.admin-panel{margin:0;min-width:0;display:flex;flex-direction:column;align-items:start}
  article.expanded{grid-column:1/-1}
  article .actions{margin-top:auto;align-items:center;width:100%}
  .stage{color:var(--admin-accent);font-weight:650;font-size:.875rem;border-left:3px solid currentColor;padding-left:8px}
  .stage.changed{background:var(--admin-tint);padding:4px 8px}
  .reel-tools label{flex:1 1 175px;min-width:0}
  .reel-tools label:nth-child(2){flex-grow:2}
  .reel-count{color:var(--admin-muted);font-size:.875rem;align-items:center}
  .reel-count button{margin-left:auto}
  #review-comments{scroll-margin-top:calc(var(--admin-header-height) + 18px)}
  article section{width:100%;margin-top:8px}
  h1,h2,h3,p {margin:0}
  .admin-panel,.comment {display:grid;gap:12px;padding:18px}
  .actions {display:flex;gap:10px;align-items:end;flex-wrap:wrap}
  label {display:grid;gap:5px}
  input,textarea,select,button {font:inherit;color:var(--admin-text);background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:5px;padding:9px}
  button {cursor:pointer;min-height:44px} .admin-primary{background:var(--admin-accent);color:var(--admin-ink);font-weight:650}
  .comment {border-top:1px solid var(--admin-line)}
  section{display:grid;gap:10px}textarea{resize:vertical}
  @media(max-width:600px){
    .reel-tools{display:grid;grid-template-columns:minmax(0,1fr) auto}
    .reel-tools label:first-child,.reel-tools label:nth-child(2),.reel-tools label:last-child{grid-column:1/-1}
    article .actions button{flex:1 1 auto}
  }
</style>
