<script lang="ts">
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../admin/controller.ts';
  import {canOperateFootVers} from './permissions';
  import {moderationRoute} from './footvers-routes';
  import AdminFanContentReview from '../admin/AdminFanContentReview.svelte';
  import AdminFanModerationPolicy from '../admin/AdminFanModerationPolicy.svelte';
  import FootVersBusinessVerification from './FootVersBusinessVerification.svelte';
  import IconAction from '../public/IconAction.svelte';
  import RecordActions from '../public/RecordActions.svelte';
  import {networkId} from '../mobile/fan-community-network.ts';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  let {footVers=false}:{footVers?:boolean}=$props();
  const endpoint='/api/admin/social/fan-profiles';
  const scoped=(path:string)=>moderationRoute(path,footVers);
  const tabs={requested:'Σε αναμονή',listed:'Εγκεκριμένα',declined:'Απορριφθέντα',suspended:'Σε αναστολή'} as const;
  type Filter=keyof typeof tabs;
  type Review={member_id:string;handle:string;display_name:string;bio:string;state:string;revision:number;current_version:boolean;age_eligible:boolean};
  let filter=$state<Filter>('requested'),offset=$state(0),refresh=$state(0);
  let rows=$state<Review[]>([]),next=$state<number|null>(null),loading=$state(false),moderating=$state(false),error=$state(''),status=$state('');
  let inspecting=$state(''),checking=$state(false);
  let opener:HTMLElement|undefined;
  const busy=$derived(moderating || checking);
  let policy=$state<{messaging_enabled:boolean;version:number}|null>(null),verified=$state<string[]>([]);
  const user=$derived($auth.status==='authenticated'?$auth.session?.user:null);
  const permitted=$derived(user && (footVers ? canOperateFootVers(user) : user.role==='super_admin'&&user.organizations.some(org=>org.id==='lefteria_fc')));
  const actor=$derived(permitted?user?.id:null);
  let search=$state('');
  let searchInput=$state<HTMLInputElement>();
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{M}/gu,'').toLocaleUpperCase('el').trim();
  const term=$derived(normalize(search));
  const visible=$derived(rows.filter(row=>!term||normalize(row.display_name+' @'+row.handle).includes(term)));
  function clearSearch(){
    search='';verified=[];inspecting='';searchInput?.focus();
  }
  function checked(row:unknown):row is Review {
    if(!row||typeof row!=='object')return false;
    const r=row as Record<string,unknown>;
    return networkId(r.member_id)&&typeof r.handle==='string'&&typeof r.display_name==='string'&&typeof r.bio==='string'&&
      typeof r.state==='string'&&typeof r.revision==='number'&&Number.isInteger(r.revision)&&typeof r.current_version==='boolean'&&typeof r.age_eligible==='boolean';
  }
  async function response(raw:Response){
    if(raw.status===401){auth.invalidateSession();throw new Error('Η συνεδρία έληξε.');}
    if(raw.status===403){void auth.bootstrap();throw new Error('Δεν έχεις πρόσβαση σε αυτή την ενέργεια.');}
    if(raw.status===409)throw new Error('Η εγγραφή άλλαξε. Ανανέωσε τη λίστα.');
    if(!raw.ok)throw new Error('Η υπηρεσία δεν είναι διαθέσιμη.');
    return raw.json();
  }
  $effect(()=>{if(!footVers&&browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  $effect(()=>{
    const current=actor,selected=filter,start=offset,version=refresh;void version;
    rows=[];verified=[];inspecting='';opener=undefined;next=null;policy=null;error='';search='';
    if(!browser||!current){loading=false;return;}
    const cancel=new AbortController();loading=true;
    const options={credentials:'same-origin',cache:'no-store',signal:cancel.signal} as const;
    void(async()=>{
      try{
        const [result,setting]=await Promise.all([
          fetch(scoped(endpoint+'?'+new URLSearchParams({state:selected,offset:String(start)})),options).then(response),
          fetch(scoped(endpoint+'/messaging'),options).then(response)
        ]);
        if(cancel.signal.aborted||actor!==current)return;
        if(!Array.isArray(result.items)||result.items.length>20||!result.items.every(checked)||
          !(result.next_offset===null||Number.isInteger(result.next_offset))||typeof setting.messaging_enabled!=='boolean'||!Number.isInteger(setting.version))
          throw new Error('Μη έγκυρη απάντηση διαχείρισης.');
        rows=result.items;next=result.next_offset;policy=setting;
      }catch(cause){if(!cancel.signal.aborted&&actor===current)error=cause instanceof Error?cause.message:'Αδυναμία φόρτωσης.';}
      finally{if(!cancel.signal.aborted&&actor===current)loading=false;}
    })();
    return()=>cancel.abort();
  });
  async function change(path:string,method:'POST'|'PUT',body:unknown){
    if(!actor||busy)return;const current=actor;
    inspecting='';moderating=true;status='';error='';
    try{
      const data=await response(await fetch(scoped(path),{method,credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)}));
      if(actor!==current)return;
      if(method==='POST'&&data?.updated!==true)throw new Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      status='Η αλλαγή αποθηκεύτηκε.';refresh++;
    }catch(cause){if(actor===current)error=cause instanceof Error?cause.message:'Η αλλαγή δεν ολοκληρώθηκε.';}
    finally{if(actor===current)moderating=false;}
  }
  function decide(row:Review,action:'approve'|'decline'|'suspend'|'release'){
    if(action==='suspend'&&!window.confirm('Να ανασταλεί η προβολή του προφίλ «'+row.display_name+'»;'))return;
    if(action==='decline'&&!window.confirm('Να απορριφθεί το αίτημα του μέλους «'+row.display_name+'»;'))return;
    void change(endpoint,'POST',{member_id:row.member_id,action,expected_version:row.revision,verified_adult:action==='approve'&&verified.includes(row.member_id)});
  }
</script>

    <section class="moderation" data-testid="admin-fan-network">
      {#if !footVers}<header class="admin-workspace-intro">
        <p class="admin-eyebrow">ΠΡΩΤΗ ΟΜΑΔΑ · ΕΛΕΓΧΟΣ ΠΡΟΦΙΛ</p>
        <h1 class="admin-repeat-title">Κερκίδα φιλάθλων</h1>
      </header>{/if}
      {#if !permitted}<p>Απαιτείται πρόσβαση Super Admin στην πρώτη ομάδα.</p>
      {:else}
        <nav class="admin-workspace-tabs" aria-label="Κατάσταση ελέγχου">{#each Object.entries(tabs) as [key,label]}
          <button type="button" aria-pressed={filter===key} disabled={busy} onclick={()=>{filter=key as Filter;offset=0;status='';}}>{label}</button>{/each}</nav>
        {#if error}<p role="alert">{error}</p><button disabled={busy} onclick={()=>refresh++}>Ανανέωση</button>{/if}
        {#if status}<p role="status">{status}</p>{/if}
        {#if loading}<p role="status">Φόρτωση…</p>
        {:else}
          {#if rows.length}
            <div class="review-tools">
              <label>Αναζήτηση στη σελίδα
                <input type="search" bind:this={searchInput} maxlength="100" placeholder="Όνομα ή @όνομα χρήστη"
                  bind:value={search} disabled={busy} oninput={()=>{verified=[];inspecting='';}}/>
              </label>
              {#if search}<button type="button" class="admin-secondary" disabled={busy} onclick={clearSearch}>Καθαρισμός</button>{/if}
              <p role="status">{visible.length} από {rows.length} · Σελίδα {Math.floor(offset/20)+1}</p>
            </div>
            {#if footVers && filter==='listed' && visible.length}
              <p class="reference">Για έλεγχο ταυτότητας και ηλικίας 19+ επίλεξε το εικονίδιο προβολής στο προφίλ του μέλους.</p>
            {/if}
            {#if !visible.length}<p role="status">Δεν βρέθηκαν προφίλ με αυτό το όνομα σε αυτή τη σελίδα.</p>{/if}
          {/if}
          <div class="review-grid">
          {#each visible as row (row.member_id)}
            <article class="admin-panel">
              <div class="review-title">
                <h2>{row.display_name} <small>@{row.handle}</small></h2>
                <span>{tabs[filter]}</span>
              </div>
              {#if row.bio}<p>{row.bio}</p>{/if}
              <p class="reference">Αριθμός ελέγχου <code>{row.member_id}</code></p>
              {#if filter==='requested'}
                {#if !row.current_version}<p class="review-block">Το μέλος άλλαξε το προφίλ μετά το αίτημα.</p>{/if}
                {#if !row.age_eligible}<p class="review-block">Τα στοιχεία ηλικίας αποκλείουν την έγκριση.</p>{/if}
                <label><input type="checkbox" bind:group={verified} value={row.member_id} disabled={busy||!row.current_version||!row.age_eligible}/>
                  Επιβεβαίωσα την ενηλικίωση του συγκεκριμένου μέλους.</label>
                <div class="actions"><button class="admin-primary" disabled={busy||!row.current_version||!row.age_eligible||!verified.includes(row.member_id)} onclick={()=>decide(row,'approve')}>Έγκριση</button>
                <button disabled={busy} data-danger onclick={()=>decide(row,'decline')}>Απόρριψη</button></div>
              {:else if filter==='suspended'||filter==='listed'}
                <RecordActions label={'Ενέργειες προφίλ: '+row.display_name} context={[actor,user?.role,user?.permissions.join(','),'lefteria_fc',row.member_id,row.revision,filter,permitted].join(':')} disabled={busy}>
                  {#snippet primary()}
                    {#if footVers && actor && filter==='listed' && row.state==='listed'}
                      <IconAction action="view" label="Έλεγχος ταυτότητας και ηλικίας 19+"
                        aria-label={'Έλεγχος ταυτότητας και ηλικίας 19+ για @'+row.handle}
                        aria-expanded={inspecting===row.member_id} disabled={busy}
                        onclick={event=>{
                          opener=event.currentTarget;
                          inspecting=inspecting===row.member_id?'':row.member_id;
                          status='';
                        }}/>
                    {/if}
                  {/snippet}
                  {#snippet more()}
                    {#if filter==='suspended'}<button disabled={busy} onclick={()=>decide(row,'release')}>Άρση αναστολής</button>
                    {:else if filter==='listed'}<button disabled={busy} data-danger onclick={()=>decide(row,'suspend')}>Αναστολή προφίλ</button>{/if}
                  {/snippet}
                </RecordActions>
                {#if footVers && actor && filter==='listed' && row.state==='listed' && inspecting===row.member_id}
                  {#key [actor,row.member_id,row.revision].join(':')}
                    <FootVersBusinessVerification {auth} member={row} bind:busy={checking}
                      close={()=>{inspecting='';opener?.focus();}} refresh={()=>refresh++}/>
                  {/key}
                {/if}
              {/if}
            </article>
          {/each}
          </div>
          {#if !rows.length&&!error}<p class="admin-panel" role="status">Δεν υπάρχουν προφίλ σε αυτή την κατάσταση.</p>{/if}
          <div class="actions">{#if offset>0}<button disabled={busy} onclick={()=>offset=Math.max(0,offset-20)}>Προηγούμενα</button>{/if}
            {#if next!==null}<button disabled={busy} onclick={()=>{if(next!==null)offset=next;}}>Επόμενα</button>{/if}</div>
          {#if policy}<section class="admin-panel policy"><h2>Προσωπικά μηνύματα φιλάθλων</h2>
            <p>{policy.messaging_enabled?'Ενεργά':'Ανενεργά'} · Απαιτείται αμοιβαία ακολούθηση και συναίνεση των δύο εγκεκριμένων μελών.</p>
            <button disabled={busy} onclick={()=>{if(policy)void change(endpoint+'/messaging','PUT',{enabled:!policy.messaging_enabled,expected_version:policy.version});}}>{policy.messaging_enabled?'Απενεργοποίηση μηνυμάτων':'Ενεργοποίηση μηνυμάτων'}</button>
          </section>{/if}
        {/if}
        {#if !footVers}{#key actor}<AdminFanModerationPolicy {auth}/><AdminFanContentReview {auth}/>{/key}{/if}
      {/if}
    </section>
<style>
  .moderation{min-width:0;overflow-wrap:anywhere}
  .review-tools,.review-title,.actions{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  .review-tools{align-items:end;margin:16px 0}
  .review-tools label{display:grid;gap:6px;flex:1 1 230px;max-width:28rem;min-width:0}
  .review-tools p{margin:0 0 10px auto;color:var(--admin-muted);font-size:.875rem}
  .review-grid{display:grid;gap:14px;grid-template-columns:repeat(auto-fit,minmax(min(100%,390px),1fr))}
  .moderation .review-grid article.admin-panel{margin:0;display:flex;flex-direction:column;align-items:start;gap:12px;min-width:0}
  .review-title{width:100%;justify-content:space-between}
  .review-title span{font-size:.8125rem;background:var(--admin-tint);color:var(--admin-accent);padding:4px 8px}
  article :is(h2,p){margin:0}
  .reference,small{font:400 .8125rem/1.5 var(--admin-display);color:var(--admin-muted)}
  article label{display:flex;align-items:center;gap:10px;padding-block:12px;min-height:44px;border-top:1px solid var(--admin-line);width:100%;margin-top:auto}
  input[type=checkbox]{flex:none;width:20px;height:20px;accent-color:var(--admin-gold)}
  .review-block{color:var(--admin-warning-ink)}
  .actions button,.review-tools button,.policy button{min-height:44px}
  .actions:not(:empty){width:100%}
  article .actions button{flex-grow:1}
  .moderation>.actions:not(:empty),.policy{margin-top:16px}
  @media(max-width:620px){
    .moderation .admin-workspace-tabs{display:grid;grid-template-columns:repeat(2,minmax(0,1fr))}
    .review-tools label{flex-basis:100%}
    .review-tools p{margin-left:0;margin-bottom:0;align-self:center}
  }
</style>
