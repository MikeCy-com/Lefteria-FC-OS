<script lang="ts">
 import {getContext,untrack} from 'svelte';
 import {browser} from '$app/env';
 import {goto} from '$app/navigation';
 import {page} from '$app/state';
 import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';
 import AdminFrame from '../../../../lib/admin/AdminFrame.svelte';
 import AdminSessionStatus from '../../../../lib/admin/AdminSessionStatus.svelte';
 import RecordActions from '../../../../lib/public/RecordActions.svelte';
 import {socialProviders,validSocialSettings,officialMetaAuthorization,type SocialOwner,type SocialSettings,type SocialConnection,type SocialCandidate} from '../../../../lib/admin/social-settings.ts';

 const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
 const owners=$derived($auth.status==='authenticated'&&$auth.session?.user.role==='super_admin'?
  $auth.session.user.organizations.filter((o):o is typeof o & {id:SocialOwner}=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'):[]);
 const labels={facebook:'Facebook',instagram:'Instagram',google_business:'Google Business Profile',tiktok:'TikTok',youtube:'YouTube',linkedin:'LinkedIn',x:'X'};
 const name=(owner:SocialOwner)=>owner==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία';
 let data=$state<Partial<Record<SocialOwner,SocialSettings>>>({}),errors=$state<Partial<Record<SocialOwner,string>>>({});
 let busy=$state(''),notice=$state(''),failure=$state(''),revision=$state(0);
 let showUnavailable=$state(false);
 const callbackStatus=$derived(page.url.searchParams.get('result'));
 const callbackOwner=$derived(page.url.searchParams.get('organization_id'));
 const callbackMessages:Record<string,string>={select:'Επιλέξτε τη σωστή σελίδα από τα διαθέσιμα αποτελέσματα.',cancelled:'Η εξουσιοδότηση ακυρώθηκε.',failed:'Η εξουσιοδότηση δεν επιβεβαιώθηκε. Δοκιμάστε ξανά.',no_pages:'Δεν βρέθηκαν διαθέσιμες σελίδες.'};
 const endpoint='/api/admin/settings/social';
 const request=(owner:SocialOwner,path='')=>endpoint+path+'?organization_id='+encodeURIComponent(owner);

 $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
 $effect(()=>{
  const actor=$auth.session?.user.id,available=owners.map(o=>o.id);void revision;
  data={};errors={};
  if(!browser||!actor||!available.length)return;
  const abort=new AbortController();
  untrack(()=>{for(const owner of available)void(async()=>{
   try{
    const reply=await fetch(request(owner),{credentials:'same-origin',cache:'no-store',signal:abort.signal,headers:{Accept:'application/json'}});
    if(abort.signal.aborted||$auth.session?.user.id!==actor)return;
    if(reply.status===401){auth.invalidateSession();return;}
    if(reply.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
    if(!reply.ok)throw Error('Οι συνδέσεις δεν είναι διαθέσιμες.');
    const raw:unknown=await reply.json();
    if(!validSocialSettings(raw,owner))throw Error('Μη επαληθευμένα δεδομένα συνδέσεων.');
    if(!abort.signal.aborted&&$auth.session?.user.id===actor&&owners.some(o=>o.id===owner))data={...data,[owner]:raw};
   }catch(e){if(!abort.signal.aborted)errors={...errors,[owner]:e instanceof Error?e.message:'Αποτυχία φόρτωσης.'};}
  })();});
  return()=>abort.abort();
 });
 async function mutate(owner:SocialOwner,path:string,body:object,kind:'start'|'select'|'disconnect',candidate?:SocialCandidate){
  const actor=$auth.session?.user.id,current=data[owner];
  if(!browser||busy||!actor||!current||!owners.some(o=>o.id===owner))return;
  if(kind!=='disconnect'&&!current.meta_configured)return;
  busy=owner+':'+kind;failure='';notice='';
  try{
   const response=await fetch(request(owner,path),{method:'POST',credentials:'same-origin',cache:'no-store',
    headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)});
   if(actor!==$auth.session?.user.id||!owners.some(o=>o.id===owner))return;
   if(response.status===401){auth.invalidateSession();return;}
   if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται.');}
   if(response.status===409)throw Error('Η σελίδα ανήκει ήδη σε άλλον οργανισμό ή η σύνδεση άλλαξε.');
   if(!response.ok)throw Error('Η ενέργεια δεν επιβεβαιώθηκε.');
   if(kind==='disconnect'){
    if(response.status!==204)throw Error('Η αποσύνδεση δεν επιβεβαιώθηκε.');
    notice='Η τοπική σύνδεση αφαιρέθηκε.';revision++;return;
   }
   const raw=await response.json();
   if(actor!==$auth.session?.user.id||!owners.some(o=>o.id===owner))return;
   if(kind==='start'){
    const url=officialMetaAuthorization(raw?.authorization_url);
    if(!url)throw Error('Μη επαληθευμένη διεύθυνση εξουσιοδότησης.');
    window.location.assign(url);return;
   }
   if(!candidate||raw?.organization_id!==owner||raw?.provider!=='facebook'||raw?.external_account_id!==candidate.id||raw?.authorized!==true||
      typeof raw.id!=='string'||!Number.isSafeInteger(raw.revision)||raw.revision<1)
    throw Error('Η επιλεγμένη σελίδα δεν επιβεβαιώθηκε.');
   notice='Η σελίδα «'+candidate.name+'» αποθηκεύτηκε για '+name(owner)+'.';revision++;
  }catch(e){if(actor===$auth.session?.user.id)failure=e instanceof Error?e.message:'Αποτυχία ενέργειας.';}
  finally{busy='';}
 }
 function choose(owner:SocialOwner,candidate:SocialCandidate){
  if(!data[owner]?.candidates.some(c=>c.id===candidate.id)||!window.confirm('Σύνδεση «'+candidate.name+'» με '+name(owner)+';'))return;
  void mutate(owner,'/meta/select',{page_id:candidate.id},'select',candidate);
 }
 function disconnect(owner:SocialOwner,connection:SocialConnection){
  if(connection.organization_id!==owner||!data[owner]?.connections.some(c=>c.id===connection.id&&c.revision===connection.revision&&c.authorized)||
    !window.confirm('Αφαίρεση της τοπικής σύνδεσης «'+connection.display_name+'»; Δεν ανακαλείται η κοινή εξουσιοδότηση στη Meta.'))return;
  void mutate(owner,'/disconnect',{id:connection.id,revision:connection.revision},'disconnect');
 }
</script>
<svelte:head><title>Συνδέσεις κοινωνικών δικτύων | Λευτεριά FC</title><meta name="robots" content="noindex,nofollow"/><meta name="referrer" content="no-referrer"/></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
 <AdminFrame user={$auth.session.user} active="settings" busy={$auth.busy} onLogout={()=>void auth.logout()}>
  <section class="social-settings" data-testid="admin-social-settings">
   <header class="social-toolbar admin-page-heading">
    <div><a href="/admin/settings">‹ Ρυθμίσεις</a><h1>Συνδέσεις κοινωνικών δικτύων</h1></div>
    {#if owners.length}<button type="button" class="admin-secondary" disabled={!!busy} onclick={()=>revision++}>Ανανέωση</button>{/if}
   </header>
   {#if !owners.length}<p role="alert">Απαιτείται πρόσβαση Super Admin στον οργανισμό.</p>
   {:else}
    {#if failure}<p role="alert">{failure}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    <div class="social-tools">
     {#if owners.length>1}
      <nav aria-label="Συνδέσεις ανά οργανισμό">
       {#each owners as org (org.id)}
        <a class="admin-secondary" href={'#channels-'+org.id}>{name(org.id)}</a>
       {/each}
      </nav>
     {/if}
     <label><input type="checkbox" bind:checked={showUnavailable}/> Εμφάνιση και μη διαθέσιμων δικτύων</label>
    </div>
    <div class="social-organizations">
     {#each owners as org (org.id)}
      {@const current=data[org.id]}
      <section class="admin-panel social-owner" id={'channels-'+org.id} tabindex="-1" data-testid={'social-owner-'+org.id}>
       <div class="social-row">
        <h2>{name(org.id)}</h2>
        {#if current}<span class="saved-count">Αποθηκευμένες εξουσιοδοτήσεις · {current.connections.filter(account=>account.authorized).length}</span>{/if}
       </div>
       {#if !notice&&callbackStatus&&callbackMessages[callbackStatus]&&callbackOwner===org.id}<p role="status">{callbackMessages[callbackStatus]}</p>{/if}
       {#if errors[org.id]}<p role="alert">{errors[org.id]}</p>
       {:else if !current}<p role="status">Φόρτωση συνδέσεων…</p>
       {:else}
        {#if current.candidates.length}
         <section class="social-candidates" data-testid="social-page-selection"><h3>Επιλέξτε Facebook Page</h3>
          {#each current.candidates as candidate (candidate.id)}
           <div class="social-row"><div><strong>{candidate.name}</strong><small>Page ID: {candidate.id}</small>{#if candidate.instagram_id}<small>Συνδεδεμένο Instagram ID: {candidate.instagram_id} (δεν έχει ενεργοποιηθεί)</small>{/if}</div><button type="button" class="admin-primary" aria-label={'Επιλογή · '+candidate.name+' · '+name(org.id)} disabled={!!busy||!current.meta_configured} onclick={()=>choose(org.id,candidate)}>Επιλογή</button></div>
          {/each}
         </section>
        {/if}
        {#each socialProviders as provider (provider)}
         {@const accounts=current.connections.filter(c=>c.provider===provider)}
         {#if provider==='facebook'||accounts.length||showUnavailable}
         <section class="social-channel">
          <div class="social-row"><strong>{labels[provider]}</strong>
           {#if provider==='facebook'}<button type="button" class="admin-secondary" aria-label={'Σύνδεση Facebook · '+name(org.id)} disabled={!!busy||!current.meta_configured} onclick={()=>void mutate(org.id,'/meta/start',{},'start')}>+ Σύνδεση</button>
           {:else}<small>Η σύνδεση δεν έχει ενεργοποιηθεί</small>{/if}
          </div>
          {#if provider==='facebook'&&!current.meta_configured}<small>Απαιτείται διαμόρφωση του παρόχου Meta.</small>{/if}
          {#if !accounts.length&&provider==='facebook'}<small>Δεν υπάρχουν συνδέσεις.</small>{/if}
          {#each accounts as account (account.id)}
           <div class="social-account">
            <div><strong>{account.display_name}</strong><small>{account.external_account_id}</small><small>{account.authorized?'Αποθηκευμένη εξουσιοδότηση · απαιτείται έλεγχος δικαιωμάτων':'Αποσυνδεδεμένος'}</small>
             {#if account.linked_instagram_id}<small>Instagram ID: {account.linked_instagram_id} · όχι ενεργή σύνδεση</small>{/if}
            </div>
            {#if account.authorized}
              <RecordActions label={'Ενέργειες σύνδεσης: '+account.display_name} context={[$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions.join(','),org.id,account.id,account.revision,account.authorized].join(':')} disabled={!!busy}>
                {#snippet more()}
                  <button type="button" class="admin-secondary" aria-label={'Αποσύνδεση · '+account.display_name+' · '+name(org.id)} disabled={!!busy} data-danger onclick={()=>disconnect(org.id,account)}>Αποσύνδεση</button>
                {/snippet}
              </RecordActions>
            {/if}
           </div>
          {/each}
         </section>
         {/if}
        {/each}
       {/if}
      </section>
     {/each}
    </div>
    <p class="admin-muted">Οι συνδέσεις αποθηκεύονται χωριστά ανά οργανισμό. Η εξουσιοδότηση δεν σημαίνει ότι έχουν εγκριθεί όλες οι δυνατότητες δημοσίευσης ή σχολίων.</p>
   {/if}
  </section>
 </AdminFrame>
{:else}<AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>{/if}
<style>
 .social-settings{display:grid;gap:14px;min-width:0}.social-toolbar,.social-row,.social-account{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}.social-toolbar h1,.social-owner h2,.social-candidates h3{margin:0}.social-toolbar a{color:var(--admin-accent)}.social-organizations{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr));gap:16px;align-items:start}.social-owner{display:grid;gap:12px;min-width:0}.social-channel,.social-candidates{display:grid;gap:10px;padding:12px 0;border-top:1px solid var(--admin-line)}.social-account{padding:10px;border:1px solid var(--admin-line);border-radius:6px;overflow-wrap:anywhere}.social-row>div,.social-account>div{display:grid;gap:5px;flex:1;min-width:0}.social-settings small{display:block;color:var(--admin-muted);font-size:12px}.social-candidates{border:1px solid var(--admin-accent-border);padding:12px}.social-settings button{min-height:44px}
 .social-tools,.social-tools nav,.social-tools label{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
 .social-tools{justify-content:space-between}
 .social-tools label{flex-wrap:nowrap;cursor:pointer}
 .social-tools input{accent-color:var(--admin-gold);width:18px;height:18px;flex:none}
 .social-tools label,.social-settings a{min-height:44px}
 .social-toolbar a{display:inline-flex;align-items:center}
 .social-settings .social-organizations .admin-panel.social-owner{margin:0;border-top:3px solid var(--admin-accent-border);scroll-margin-top:calc(var(--admin-header-height) + 16px);overflow-wrap:anywhere}
 .social-owner:target{outline:2px solid var(--admin-accent);outline-offset:2px}
 .saved-count{font-size:.875rem;font-weight:650;color:var(--admin-accent)}
 .social-candidates{background:var(--admin-tint)}
 .social-account{background:var(--admin-canvas)}
 .social-account>div,.social-candidates .social-row>div{flex:1 1 190px}
 .social-settings small{font-size:.875rem;line-height:1.45}
 @media(max-width:500px){
   .social-account button,.social-candidates button{flex-grow:1}
   .social-tools nav{width:100%}
   .social-tools nav a{flex:1 1 auto}
 }
</style>
