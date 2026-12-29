<script lang="ts">
  import {publicationChanged} from '../../../lib/public/publication-updates';
  import { page } from '$app/state';
  import { requestedAdminOrganization } from '../../../lib/admin/admin-organization.ts';
  import ImageResolutionHint from '../../../lib/ui/ImageResolutionHint.svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import { getContext, tick, onDestroy } from 'svelte';
  import ImageFilePicker from '../../../lib/ui/ImageFilePicker.svelte';
  import { validWebsiteMediaAlt, parseWebsiteMediaUpload, websiteMediaUploadError, managedWebsiteMediaUrl } from '../../../lib/admin/website-media-upload.ts';
  import { browser } from '$app/env';
  import { goto } from '$app/navigation';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import PublishedMediaBrowser from '../../../lib/admin/PublishedMediaBrowser.svelte';
  import AdminFanAdvertisements from '../../../lib/admin/AdminFanAdvertisements.svelte';
  import { publishedMediaUrl, type PublishedMediaAsset } from '../../../lib/admin/published-media.ts';
  import PublicImage from '../../../lib/public/PublicImage.svelte';
  import { catalogHref, withCatalogSlugs } from '../../../lib/public/PublicCatalog.ts';
  import type { PublicOrganization } from '../../../lib/public/types.ts';

  type Kind = 'sponsor'|'partner';
  type Copy = {name:string;description:string|null;image_url:string|null;
    website_url:string|null;display_order:number};
  type Item = {organization_id:PublicOrganization;kind:Kind;item_id:string;version:number;
    draft:Copy;published:Copy|null;published_at:string|null;updated_at:string|null;is_native:boolean};
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const allowed=$derived($auth.status==='authenticated'&&$auth.session &&
    hasAdminPermission($auth.session.user.permissions,'sponsors:read')?
    $auth.session.user.organizations.filter(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'):[]);
  let organization=$state<PublicOrganization|null>(null);
  let items=$state<Item[]>([]);
  let selectedKey=$state<string|null>(null);
  let draft=$state<Copy|null>(null);
  let loading=$state(false);
  let saving=$state(false);
  let adBusy=$state(false),adDirty=$state(false);
  let error=$state('');
  let notice=$state('');
  let reload=$state(0);
  let query=$state('');
  let tab=$state<'all'|Kind>('all');
  let mediaOpen=$state(false);
  let createOpen=$state(false);
  let newKind=$state<Kind>('sponsor');
  let newName=$state('');
  let createError=$state('');
  let imageAlt=$state('');
  let uploadingMedia=$state(false);
  let mediaProblem=$state('');
  type MediaAttempt={file:File;key:string;scope:string;kind:Kind;id:string;alt:string;previousUrl:string|null};
  let mediaAttempt=$state.raw<MediaAttempt|null>(null);
  let mediaController:AbortController|null=null;
  let destroyed=false;
  const selected=$derived(items.find(item=>item.kind+':'+item.item_id===selectedKey)??null);
  const canWrite=$derived(!!organization&&$auth.status==='authenticated'&&!!$auth.session&&
    hasAdminPermission($auth.session.user.permissions,'sponsors:write')&&
    $auth.session.user.organizations.some(o=>o.id===organization));
  const canPublish=$derived(canWrite&&['manager','super_admin'].includes($auth.session?.user.role??''));
  const dirty=$derived(!!draft&&!!selected&&(selected.version===0||
    JSON.stringify(draft)!==JSON.stringify(selected.draft)));
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{Diacritic}/gu,'').toLocaleLowerCase('el').replaceAll('ς','σ');
  const term=$derived(normalize(query.trim()));
  const filtered=$derived(items.filter(item=>(tab==='all'||item.kind===tab)&&
    (!term||normalize(item.draft.name).includes(term))));
  let searchBox=$state<HTMLInputElement>();
  let editorPanel=$state<HTMLElement>();
  $effect(()=>{void organization;tab='all';query='';});
  function focusDirectory(){
    searchBox?.focus({preventScroll:true});
    searchBox?.scrollIntoView({block:'center'});
  }
  const title=$derived(organization==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα');
  function resetEditor(){cancelMediaUpload();selectedKey=null;draft=null;mediaOpen=false;notice='';error='';imageAlt='';}
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  $effect(()=>{
    if(!allowed.some(org=>org.id===organization)){
      organization=requestedAdminOrganization(page.url,allowed)??(allowed[0]?.id as PublicOrganization|undefined)??null;
      resetEditor();items=[];
    }
  });
  $effect(()=>{
    const owner=organization,ticket=reload,actor=$auth.session?.user.id;
    void ticket;void actor;
    const controller=new AbortController();
    items=[];loading=false;resetEditor();
    if(!browser||!owner||$auth.status!=='authenticated'||!allowed.some(o=>o.id===owner))return;
    loading=true;
    void(async()=>{
      try{
        const response=await fetch('/api/admin/website/sponsorships?organization_id='+owner,{
          credentials:'same-origin',cache:'no-store',signal:controller.signal,
          headers:{Accept:'application/json'}
        });
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){void auth.bootstrap();throw Error('Τα δικαιώματα προβολής άλλαξαν.');}
        if(!response.ok)throw Error('Δεν είναι διαθέσιμη η εγκεκριμένη συλλογή. Ελέγξτε τη βάση και τα δικαιώματα.');
        const payload:unknown=await response.json();
        if(!Array.isArray(payload)||payload.length>400||
          !payload.every((row:unknown)=>validRow(row,owner)))
          throw Error('Η απόκριση χορηγών/συνεργατών δεν επαληθεύτηκε.');
        if(!controller.signal.aborted){items=payload;error='';}
      }catch(cause){
        if(!controller.signal.aborted)error=cause instanceof Error?cause.message:'Αδυναμία φόρτωσης.';
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return()=>controller.abort();
  });
  function validCopy(value:unknown):value is Copy{
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const p=value as Partial<Copy>;
    return typeof p.name==='string'&&p.name.length<=160&&
      (p.description===null||typeof p.description==='string')&&
      (p.image_url===null||typeof p.image_url==='string')&&
      (p.website_url===null||typeof p.website_url==='string')&&
      Number.isSafeInteger(p.display_order);
  }
  function validRow(value:unknown,owner:PublicOrganization):value is Item{
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const row=value as Partial<Item>;
    return row.organization_id===owner&&(row.kind==='sponsor'||row.kind==='partner')&&
      typeof row.item_id==='string'&&row.item_id.length>0&&row.item_id.length<=128&&
      Number.isSafeInteger(row.version)&&Number(row.version)>=0&&validCopy(row.draft)&&
      (row.published===null||validCopy(row.published))&&
      (row.published_at===null||typeof row.published_at==='string')&&
      (row.updated_at===null||typeof row.updated_at==='string')&&
      typeof row.is_native==='boolean'&&(!row.is_native||/^cms-[0-9a-f]{32}$/.test(row.item_id));
  }
  function setOrganization(value:PublicOrganization){
    if(saving||adBusy||value===organization||!allowed.some(o=>o.id===value))return;
    if((dirty||adDirty||createOpen&&newName.trim())&&!window.confirm('Υπάρχουν μη αποθηκευμένες αλλαγές. Αλλαγή οργανισμού;'))return;
    organization=value;resetEditor();items=[];createOpen=false;newName='';createError='';
  }
  async function selectItem(item:Item){
    if(saving||item.organization_id!==organization)return;
    if(selectedKey!==item.kind+':'+item.item_id){
      if((dirty||createOpen&&newName.trim())&&!window.confirm('Απόρριψη μη αποθηκευμένων αλλαγών;'))return;
      cancelMediaUpload();imageAlt='';
      selectedKey=item.kind+':'+item.item_id;
      draft=$state.snapshot(item.draft);
      notice='';error='';mediaOpen=false;createOpen=false;createError='';
      await tick();
    }
    editorPanel?.focus({preventScroll:true});
    editorPanel?.scrollIntoView({block:'start'});
  }
  function validateDraft(value:Copy|null):boolean{
    if(!value)return false;
    return value.name.trim().length>0&&value.name.length<=160&&
      (!value.description||value.description.length<=800)&&
      (!value.image_url||managedWebsiteMediaUrl(value.image_url)!==null||publishedMediaUrl(value.image_url)!==null)&&
      (!value.website_url||(/^https:\/\//i.test(value.website_url)&&
        publishedMediaUrl(value.website_url)!==null))&&
      Number.isSafeInteger(value.display_order)&&value.display_order>=0&&value.display_order<=10000;
  }
  async function mutate(path:'/draft'|'/publication',payload:unknown):Promise<Item>{
    if(!organization||!selected)throw Error('Επιλέξτε πρώτα εγκεκριμένο οργανισμό.');
    const response=await fetch('/api/admin/website/sponsorships'+path+'?organization_id='+organization,{
      method:'POST',credentials:'same-origin',cache:'no-store',
      headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1',Accept:'application/json'},
      body:JSON.stringify(payload)
    });
    if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
    if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση απορρίφθηκε.');}
    if(response.status===409)throw Error('Η εγγραφή άλλαξε από άλλο διαχειριστή. Απαιτείται ανανέωση.');
    if(response.status===404)throw Error('Η χορηγία δεν υπάρχει πια στον ενεργό δημοσιευμένο κατάλογο.');
    if(!response.ok)throw Error('Η ενέργεια δεν έγινε αποδεκτή από τον διακομιστή.');
    const item:unknown=await response.json();
    if(!validRow(item,organization)||item.item_id!==selected.item_id||item.kind!==selected.kind||
       item.version<=selected.version)throw Error('Η απάντηση δεν επαληθεύτηκε.');
    return item;
  }
  function accept(item:Item){
    cancelMediaUpload();imageAlt='';
    items=items.map(existing=>existing.kind===item.kind&&existing.item_id===item.item_id?item:existing);
    selectedKey=item.kind+':'+item.item_id;
    draft=$state.snapshot(item.draft);
    mediaOpen=false;
  }
  function toggleNew(){
    if(!canWrite||saving)return;
    if(dirty&&!window.confirm('Απόρριψη μη αποθηκευμένων αλλαγών;'))return;
    createOpen=!createOpen;
    createError='';
    if(createOpen){cancelMediaUpload();imageAlt='';selectedKey=null;draft=null;newName='';notice='';error='';}
  }
  async function createNative(){
    if(!canWrite||!organization||saving||newName.trim().length===0||newName.length>160)return;
    const owner=organization,kind=newKind;
    saving=true;createError='';notice='';error='';
    try{
      const response=await fetch('/api/admin/website/sponsorships/native?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1',Accept:'application/json'},
        body:JSON.stringify({kind,draft:{
          name:newName.trim(),description:null,image_url:null,website_url:null,display_order:items.length
        }})
      });
      if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
      if(response.status===403){void auth.bootstrap();throw Error('Δεν έχετε δικαίωμα δημιουργίας σε αυτόν τον οργανισμό.');}
      if(response.status===409)throw Error('Δεν ήταν δυνατή η νέα εγγραφή. Ανανεώστε και επαναλάβετε.');
      if(!response.ok)throw Error('Η δημιουργία ιδιωτικού πρόχειρου απορρίφθηκε.');
      const payload:unknown=await response.json();
      if(!validRow(payload,owner)||!payload.is_native||payload.kind!==kind||
        payload.version!==1||payload.published!==null)
        throw Error('Η νέα ιδιωτική εγγραφή δεν επαληθεύτηκε.');
      if(owner!==organization)return;
      items=[payload,...items];tab=kind;query='';selectedKey=kind+':'+payload.item_id;
      cancelMediaUpload();imageAlt='';
      draft=structuredClone(payload.draft);createOpen=false;newName='';mediaOpen=false;
      notice='Η εγγραφή δημιουργήθηκε ως ιδιωτικό πρόχειρο. Ολοκληρώστε τα στοιχεία και ζητήστε έγκριση δημοσίευσης.';
    }catch(cause){createError=cause instanceof Error?cause.message:'Αποτυχία δημιουργίας.';}
    finally{saving=false;}
  }
  async function save(){
    if(!canWrite||!selected||!organization||!draft||saving)return;
    if(!validateDraft(draft)){error='Ελέγξτε όνομα, κείμενο, HTTPS εικόνα/ιστοσελίδα και σειρά εμφάνισης.';return;}
    saving=true;error='';notice='';
    try{
      const row=await mutate('/draft',{kind:selected.kind,item_id:selected.item_id,
        expected_version:selected.version,draft});
      accept(row);notice='Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Η δημόσια ιστοσελίδα δεν άλλαξε.';
    }catch(cause){error=cause instanceof Error?cause.message:'Αποτυχία αποθήκευσης.';}
    finally{saving=false;}
  }
  async function publish(publishNext:boolean){
    if(!canPublish||!selected||selected.version<1||dirty||saving)return;
    if(!window.confirm(publishNext?'Δημοσίευση εγκεκριμένου περιεχομένου στην ιστοσελίδα;':
      selected.is_native?'Απόσυρση της νέας εγγραφής από την ιστοσελίδα; Το πρόχειρο θα διατηρηθεί.':
      'Απόσυρση αλλαγών και επιστροφή στα αρχικά δημοσιευμένα στοιχεία;'))return;
    saving=true;error='';notice='';
    try{
      const row=await mutate('/publication',{kind:selected.kind,item_id:selected.item_id,
        expected_version:selected.version,publish:publishNext});
      accept(row);
      publicationChanged();
      notice=publishNext?'Το εγκεκριμένο περιεχόμενο δημοσιεύτηκε.':
        selected.is_native?'Η νέα εγγραφή αποσύρθηκε από την ιστοσελίδα. Το ιδιωτικό πρόχειρο διατηρήθηκε.':
        'Οι αλλαγές αποσύρθηκαν. Εμφανίζονται τα αρχικά εισαγμένα στοιχεία.';
    }catch(cause){error=cause instanceof Error?cause.message:'Η δημοσίευση απέτυχε.';}
    finally{saving=false;}
  }
  function useImage(asset:PublishedMediaAsset){
    if(!canWrite||saving||!draft||!organization||asset.organization_id!==organization)return;
    const url=publishedMediaUrl(asset.url);
    if(!url)return;
    cancelMediaUpload();draft.image_url=url;mediaOpen=false;
    notice='Η εικόνα επιλέχθηκε. Αποθηκεύστε το πρόχειρο για να διατηρηθεί.';
  }
  function mediaScope(){
    return JSON.stringify([$auth.status,$auth.session?.user.id,$auth.session?.user.role,
      $auth.session?.user.permissions,$auth.session?.user.organizations.map(o=>o.id),
      organization,selectedKey,selected?.version,reload,canWrite]);
  }
  function currentMediaAttempt(attempt:MediaAttempt){
    return !destroyed&&mediaAttempt===attempt&&canWrite&&!!draft&&!!selected&&
      !!organization&&selected.organization_id===organization&&selected.kind===attempt.kind&&
      selected.item_id===attempt.id&&mediaScope()===attempt.scope&&draft.image_url===attempt.previousUrl&&
      imageAlt===attempt.alt;
  }
  function cancelMediaUpload(){
    mediaController?.abort();mediaAttempt=null;mediaProblem='';
  }
  onDestroy(()=>{destroyed=true;mediaController?.abort();});
  $effect(()=>{
    const attempt=mediaAttempt;
    if(attempt&&!currentMediaAttempt(attempt))cancelMediaUpload();
  });
  function beginMediaUpload(file:File){
    if(saving||loading||!canWrite||!organization||!selected||!draft||
       selected.organization_id!==organization||!validWebsiteMediaAlt(imageAlt))return;
    const attempt:MediaAttempt={file,key:crypto.randomUUID(),scope:mediaScope(),
      kind:selected.kind,id:selected.item_id,alt:imageAlt,previousUrl:draft.image_url};
    mediaAttempt=attempt;void uploadSponsorshipImage(attempt);
  }
  async function uploadSponsorshipImage(attempt:MediaAttempt){
    if(saving||!currentMediaAttempt(attempt))return;
    const controller=new AbortController();
    mediaController=controller;uploadingMedia=true;saving=true;mediaProblem='';error='';notice='';
    const data=new FormData();
    data.append('alt',attempt.alt);
    data.append('file',attempt.file);
    try{
      const response=await fetch('/api/admin/website/sponsorships/'+attempt.kind+'/'+encodeURIComponent(attempt.id)+
        '/media?organization_id='+encodeURIComponent(organization!),{
        method:'POST',credentials:'same-origin',cache:'no-store',signal:controller.signal,
        headers:{'X-Lefteria-Admin':'1','Idempotency-Key':attempt.key,Accept:'application/json'},body:data
      });
      if(controller.signal.aborted||!currentMediaAttempt(attempt))return;
      if(response.status===401){auth.invalidateSession();cancelMediaUpload();return;}
      if(response.status===403){void auth.bootstrap();cancelMediaUpload();error='Η πρόσβαση στη συνεργασία άλλαξε.';return;}
      if(!response.ok)throw Error(response.status===404?
        'Η συνεργασία δεν βρέθηκε. Ανανεώστε τον κατάλογο.':websiteMediaUploadError(response.status));
      const uploaded=parseWebsiteMediaUpload(await response.json());
      if(controller.signal.aborted||!currentMediaAttempt(attempt)||!draft)return;
      if(!uploaded)throw Error('Η απόκριση μεταφόρτωσης δεν επαληθεύτηκε.');
      draft.image_url=uploaded.url;mediaAttempt=null;mediaOpen=false;
      notice='Η εικόνα μεταφορτώθηκε ιδιωτικά. Αποθηκεύστε το πρόχειρο και ζητήστε έγκριση δημοσίευσης.';
    }catch(cause){
      if(!controller.signal.aborted&&currentMediaAttempt(attempt))
        mediaProblem=cause instanceof Error?cause.message:'Η μεταφόρτωση απέτυχε. Δοκιμάστε ξανά.';
    }finally{
      if(mediaController===controller){
        mediaController=null;uploadingMedia=false;saving=false;
      }
    }
  }
  let publicPreview = $state<string | null>(null);
  $effect(() => {
    const item = selected;
    publicPreview = null;
    if (!browser || !item?.published) return;
    const controller = new AbortController();
    const kind = item.kind === 'sponsor' ? 'sponsors' : 'partners';
    void (async () => {
      try {
        const response = await fetch('/api/public/sections?organization_id='+encodeURIComponent(item.organization_id),
          {credentials:'omit',cache:'no-store',signal:controller.signal});
        if (!response.ok) return;
        const sections = await response.json();
        if (sections?.organization_id !== item.organization_id || !Array.isArray(sections[kind])) return;
        const rows = sections[kind].filter((row: {id?: unknown; name?: unknown} | null) =>
          row && typeof row.id === 'string' && typeof row.name === 'string');
        const published = withCatalogSlugs(kind,rows,item.organization_id).find(row => row.id === item.item_id);
        if (published && !controller.signal.aborted) publicPreview = catalogHref(kind,published,published.name ?? '');
      } catch {
        // A missing public projection leaves the editable record available.
      }
    })();
    return () => controller.abort();
  });
</script>

<svelte:head><title>Χορηγοί & συνεργάτες | Διαχείριση Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="sponsors" busy={$auth.busy||saving||adBusy} onLogout={()=>void auth.logout()}>
    <div class="sponsorship-admin" data-testid="admin-sponsorship-editor">
      <header class="sponsorship-header admin-workspace-intro">
        <h1 class="admin-repeat-title">Χορηγοί & συνεργάτες</h1>
        {#if hasAdminPermission($auth.session.user.permissions,'marketing:read')}<a class="admin-secondary" href="#fan-feed-mix">Ρυθμίσεις Feed ↓</a> <a class="admin-secondary" href="#fan-advertisements">Διαφημίσεις στη ροή φιλάθλων ↓</a>{/if}
      </header>
      {#if allowed.length&&organization}
        <section class="sponsorship-target">
          <label>Οργανισμός <select value={organization} disabled={saving||adBusy} onchange={e=>{
              setOrganization(e.currentTarget.value as PublicOrganization);
              e.currentTarget.value=organization??'';
            }}
            aria-label="Οργανισμός χορηγιών">
            {#each allowed as item (item.id)}
              <option value={item.id}>{item.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>
            {/each}
          </select></label>
          <span class="admin-organization-context-label">{canPublish?'Έγκριση & δημοσίευση':canWrite?'Επεξεργασία προχείρων':'Μόνο ανάγνωση'}</span>
        </section>
        <div class="sponsorship-grid">
          <aside class="admin-panel sponsorship-list" aria-label="Υφιστάμενοι χορηγοί και συνεργάτες">
            <h2>Κατάλογος συνεργασιών</h2>
            {#if canWrite}
              <button type="button" class="admin-primary sponsorship-new" disabled={saving||loading}
                aria-expanded={createOpen} onclick={toggleNew} data-testid="sponsorship-new">
                {createOpen?'Ακύρωση νέας εγγραφής':'＋ Νέος χορηγός ή συνεργάτης'}
              </button>
              {#if createOpen}
                <form class="sponsorship-create" data-testid="sponsorship-create"
                  onsubmit={e=>{e.preventDefault();void createNative();}}>
                  <h3>Νέο ιδιωτικό πρόχειρο · {title}</h3>
                  <label>Είδος εγγραφής
                    <select bind:value={newKind} disabled={saving}>
                      <option value="sponsor">Χορηγός</option>
                      <option value="partner">Συνεργάτης</option>
                    </select>
                  </label>
                  <label>Επωνυμία
                    <input required maxlength="160" bind:value={newName}
                      autocomplete="off" placeholder="Επωνυμία συνεργασίας" disabled={saving}/>
                  </label>
                  {#if createError}<p role="alert" class="sponsorship-error">{createError}</p>{/if}
                  <button class="admin-secondary" type="submit"
                    disabled={saving||!newName.trim()||newName.length>160}>Δημιουργία ιδιωτικού πρόχειρου</button>
                  <p class="admin-muted">Καμία νέα εγγραφή δεν εμφανίζεται στον δημόσιο ιστότοπο πριν από ξεχωριστή έγκριση Manager.</p>
                </form>
              {/if}
            {/if}
            <label>Αναζήτηση <input type="search" bind:value={query} bind:this={searchBox} placeholder="Επωνυμία…"/></label>
            <label>Είδος <select bind:value={tab}>
              <option value="all">Όλα</option>
              <option value="sponsor">Χορηγοί</option>
              <option value="partner">Συνεργάτες</option>
            </select></label>
            <div class="sponsorship-results">
              {#if !loading&&(!error||selected)}<span role="status">{filtered.length} από {items.length} στη λίστα</span>{/if}
              {#if query||tab!=='all'}
                <button type="button" data-testid="sponsorship-reset" onclick={()=>{tab='all';query='';focusDirectory();}}>Καθαρισμός</button>
              {/if}
            </div>
            {#if loading}<p role="status">Ανάκτηση πραγματικών συνεργασιών…</p>{/if}
            {#if error&&!selected}<p role="alert" class="sponsorship-error">{error}</p>{/if}
            {#if !loading&&!error&&filtered.length===0}
              <p class="admin-muted">Δεν υπάρχουν καταχωρίσεις για αυτά τα φίλτρα.</p>
            {/if}
            <nav class="sponsorship-records" aria-label="Επιλογή χορηγού ή συνεργάτη">
              {#each filtered as item (item.kind+':'+item.item_id)}
                <button type="button" class:selected={selectedKey===item.kind+':'+item.item_id}
                  aria-current={selectedKey===item.kind+':'+item.item_id?'true':undefined}
                  onclick={()=>void selectItem(item)}>
                  <span>{item.kind==='sponsor'?'ΧΟΡΗΓΟΣ':'ΣΥΝΕΡΓΑΤΗΣ'}</span>
                  <strong>{item.draft.name}</strong>
                  <small>{item.published?(item.is_native?'Δημοσιευμένη νέα εγγραφή':'Δημοσιευμένη αλλαγή'):
                    item.is_native?'Νέο ιδιωτικό πρόχειρο':item.version>0?'Ιδιωτικό πρόχειρο':'Αρχική καταχώριση'}</small>
                </button>
              {/each}
            </nav>
            <button type="button" class="admin-secondary" disabled={loading||saving||dirty}
              onclick={()=>reload++}>Ανανέωση καταλόγου</button>
          </aside>
          <div class="sponsorship-workspace">
            {#if selected&&draft}
              <section class="admin-panel sponsorship-editor" tabindex="-1" bind:this={editorPanel}>
                <div class="sponsorship-editor-head">
                  <button type="button" class="admin-secondary" onclick={focusDirectory}>← Κατάλογος</button>
                  <div>
                    <p class="admin-eyebrow">{selected.kind==='sponsor'?'ΧΟΡΗΓΟΣ':'ΣΥΝΕΡΓΑΤΗΣ'} · {title}</p>
                    <h2>{draft.name}</h2>
                    <p class="admin-muted">Έκδοση {selected.version} · {selected.is_native?'Τοπική καταχώριση':'Εισαγμένη εγγραφή'} · {selected.published_at?'Δημοσιευμένη ενημέρωση':'Χωρίς δημοσιευμένη ενημέρωση'}</p>
                  </div>
                  {#if publicPreview&&!(canPublish&&selected.version>0&&selected.published)}<a class="admin-secondary" href={publicPreview}
                    target="_blank" rel="noopener noreferrer">Δημόσια προβολή</a>{/if}
                </div>
                <form onsubmit={e=>{e.preventDefault();void save();}}>
                  <label>Εμφανιζόμενο όνομα <input required maxlength="160" value={draft.name}
                    oninput={e=>{if(draft)draft.name=e.currentTarget.value;}} disabled={!canWrite||saving}/></label>
                  <label>{selected.kind==='sponsor'?'Περιγραφή':'Σύντομο κείμενο συνεργασίας'}
                    <textarea rows="4" maxlength="800" value={draft.description??''}
                      oninput={e=>{if(draft)draft.description=e.currentTarget.value||null;}}
                      disabled={!canWrite||saving}></textarea></label>
                  {#if canWrite}
                    <label>Περιγραφή νέας εικόνας
                      <input bind:value={imageAlt} maxlength="500" disabled={saving}
                        placeholder="Περιγράψτε σύντομα την εικόνα"/>
                    </label>
                    {#key mediaScope()}
                      <ImageFilePicker kind={selected.kind==='sponsor'?'logo':'partner'}
                        label={selected.kind==='sponsor'?'Μεταφόρτωση λογότυπου':'Μεταφόρτωση εικόνας εξωφύλλου'}
                        acceptedTypes={['image/jpeg','image/png','image/webp']} maxBytes={10*1024*1024}
                        uploadDetails="JPEG, PNG ή WebP · έως 10 MiB. Προσθέστε πρώτα περιγραφή εικόνας."
                        disabled={saving||!canWrite||!validWebsiteMediaAlt(imageAlt)}
                        onConfirm={beginMediaUpload}/>
                    {/key}
                    {#if uploadingMedia}
                      <p role="status">Μεταφόρτωση και βελτιστοποίηση…</p>
                      <button type="button" class="admin-secondary" onclick={cancelMediaUpload}>Ακύρωση μεταφόρτωσης</button>
                    {:else if mediaProblem&&mediaAttempt}
                      <p role="alert" class="sponsorship-error">{mediaProblem}</p>
                      <div class="sponsorship-actions">
                        <button type="button" class="admin-primary" disabled={saving}
                          onclick={()=>mediaAttempt&&void uploadSponsorshipImage(mediaAttempt)}>Δοκιμή ξανά</button>
                        <button type="button" class="admin-secondary" onclick={cancelMediaUpload}>Ακύρωση</button>
                      </div>
                    {/if}
                    {#if draft.image_url}<button type="button" class="admin-secondary" disabled={saving}
                      onclick={()=>{cancelMediaUpload();if(draft)draft.image_url=null;}}>Αφαίρεση εικόνας</button>{/if}
                  {:else}
                    <ImageResolutionHint kind={selected.kind==='sponsor'?'logo':'partner'}/>
                  {/if}
                  <label>{selected.kind==='sponsor'?'Σύνδεσμος λογότυπου (προαιρετικός)':'Σύνδεσμος εικόνας εξωφύλλου (προαιρετικός)'}
                    <input type="text" maxlength="2048" placeholder="https://… ή /api/uploads/…"
                      value={draft.image_url??''} oninput={e=>{if(draft)draft.image_url=e.currentTarget.value||null;}}
                      disabled={!canWrite||saving}/></label>
                  {#if canWrite}
                    <button class="admin-secondary" type="button" aria-expanded={mediaOpen}
                      disabled={saving} onclick={()=>mediaOpen=!mediaOpen}>
                      {mediaOpen?'Κλείσιμο βιβλιοθήκης':'Επιλογή δημοσιευμένης εικόνας'}
                    </button>
                  {/if}
                  {#if mediaOpen&&canWrite}
                    <div class="sponsorship-media">
                      <PublishedMediaBrowser {organization} onPick={useImage} embedded/>
                    </div>
                  {/if}
                  <label>Επίσημη ιστοσελίδα συνεργάτη (HTTPS)
                    <input type="url" maxlength="2048" placeholder="https://…"
                      value={draft.website_url??''} oninput={e=>{if(draft)draft.website_url=e.currentTarget.value||null;}}
                      disabled={!canWrite||saving}/></label>
                  <label>Σειρά εμφάνισης <input type="number" min="0" max="10000" step="1"
                    value={draft.display_order} oninput={e=>{if(draft)draft.display_order=e.currentTarget.valueAsNumber;}}
                    disabled={!canWrite||saving}/></label>
                  <p class="admin-muted">{selected.is_native?'Η νέα εγγραφή παραμένει ιδιωτική μέχρι την έγκριση.':'Η εισαγμένη ταυτότητα και τα ιστορικά στοιχεία παραμένουν ανέπαφα.'}</p>
                  {#if error}<p role="alert" class="sponsorship-error">{error}</p>{/if}
                  {#if notice}<p role="status" class="sponsorship-notice">{notice}</p>{/if}
                  <div class="sponsorship-actions">
                    {#if canWrite}<button type="submit" class="admin-primary" disabled={saving||!dirty||!validateDraft(draft)}>
                      {uploadingMedia?'Μεταφόρτωση…':saving?'Αποθήκευση…':'Αποθήκευση ιδιωτικού πρόχειρου'}
                    </button>{/if}
                    {#if canPublish&&selected.version>0}
                      {#if selected.published}
                        <button type="button" class="admin-secondary" disabled={saving||dirty}
                          onclick={()=>void publish(true)}>Επαναδημοσίευση πρόχειρου</button>
                        <RecordActions label={'Ενέργειες συνεργασίας: '+draft.name} disabled={saving}
                          context={JSON.stringify([$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions,organization,selectedKey,selected.version,canPublish,dirty,publicPreview])}>
                          {#snippet more()}
                            {#if publicPreview}<a href={publicPreview} target="_blank" rel="noopener noreferrer">Δημόσια προβολή</a>{/if}
                            <button type="button" data-danger disabled={saving||dirty} onclick={()=>void publish(false)}>Απόσυρση αλλαγών</button>
                          {/snippet}
                        </RecordActions>
                      {:else}
                        <button type="button" class="admin-secondary" disabled={saving||dirty}
                          onclick={()=>void publish(true)}>Έγκριση & δημοσίευση</button>
                      {/if}
                    {/if}
                  </div>
                  {#if selected.published&&dirty}<p class="admin-muted">Οι νέες αλλαγές απαιτούν νέα αποθήκευση και ανθρώπινη έγκριση.</p>{/if}
                </form>
              </section>
              <section class="admin-panel sponsorship-preview" aria-label="Ιδιωτική προεπισκόπηση">
                <div class="sponsorship-preview-header"><strong>LIVE PREVIEW</strong><span>Μόνο πρόχειρο · όχι δημόσια αλλαγή</span></div>
                {#if draft.image_url&&(managedWebsiteMediaUrl(draft.image_url)||publishedMediaUrl(draft.image_url))}
                  <div class="sponsorship-preview-image"><PublicImage src={draft.image_url} alt={draft.name}/></div>
                {/if}
                <h2>{draft.name}</h2>
                {#if draft.description}<p>{draft.description}</p>{/if}
                {#if draft.website_url&&/^https:\/\//i.test(draft.website_url)}
                  <a target="_blank" rel="noopener noreferrer" href={draft.website_url}>Επίσημος ιστότοπος ↗</a>
                {/if}
              </section>
            {:else}
              <section class="admin-panel sponsorship-intro">
                <p class="admin-eyebrow">{title}</p>
                <div class="sponsorship-editor-head">
                  <h2>Επιλέξτε συνεργασία</h2>
                  <ContextHint label="Αναζήτηση και περιορισμοί διαχείρισης" context={$auth.session?.user.id}
                    text="Αναζητήστε μια επωνυμία για να δείτε τα στοιχεία και την προεπισκόπηση της εγγραφής. Συμβάσεις, οικονομικά και διαγραφή δεν έχουν ενεργοποιηθεί."/>
                </div>
                {#if canWrite}<p class="admin-muted">Η δημοσίευση γίνεται χωριστά, με αρμοδιότητα Manager ή Super Admin.</p>{/if}
              </section>
            {/if}
          </div>
        </div>
        {#if hasAdminPermission($auth.session.user.permissions,'marketing:read')}
          {#key organization+':'+$auth.session.user.id+':'+$auth.session.user.role+':'+$auth.session.user.permissions.join(',')}
            <AdminFanAdvertisements {auth} {organization} onDirty={value=>adDirty=value} onBusy={value=>adBusy=value}/>
          {/key}
        {/if}
      {:else}
        <section class="admin-panel"><p role="alert">Δεν έχετε δικαίωμα sponsors:read ή εξουσιοδοτημένο οργανισμό.</p></section>
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
.sponsorship-admin{display:grid;grid-template-columns:minmax(0,1fr);gap:14px;color:var(--admin-text);min-width:0}
.sponsorship-admin .sponsorship-header{margin:0}
.sponsorship-header h1{margin:6px 0}
.sponsorship-target,.sponsorship-results{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap}
.sponsorship-target label{width:min(100%,22rem);grid-template-columns:max-content minmax(0,1fr);align-items:center}
.sponsorship-results{color:var(--admin-gold);font-size:.875rem}
.sponsorship-admin .sponsorship-editor{scroll-margin-block-start:calc(var(--admin-header-height) + 12px)}
.sponsorship-grid{display:grid;grid-template-columns:minmax(230px,310px) minmax(0,1fr);align-items:start;gap:18px}
.sponsorship-list{display:grid;gap:12px;padding:17px;min-width:0}
.sponsorship-list h2{margin:0}
.sponsorship-new{width:100%;text-align:center;min-height:44px}
.sponsorship-create{display:grid;gap:12px;padding:15px;border:1px solid var(--admin-accent-border);border-radius:7px;background:var(--admin-soft)}
.sponsorship-create h3{font-size:16px;margin:0;color:var(--admin-accent)}
.sponsorship-create .admin-muted{font-size:12px;margin:0}
.sponsorship-admin label{display:grid;gap:7px;font-size:.875rem;font-weight:700;color:var(--admin-text);min-width:0}
.sponsorship-admin :is(input,select,textarea){min-width:0;width:100%;background:var(--admin-surface);border:1px solid var(--admin-border);color:var(--admin-text);border-radius:5px;padding:11px 12px;font:400 14px/1.45 'Fira Sans',sans-serif}
.sponsorship-admin :is(button,input,textarea,select,a):focus-visible{outline:3px solid var(--admin-accent-border);outline-offset:2px}
.sponsorship-records{display:grid;gap:8px;max-height:64vh;overflow-y:auto}
.sponsorship-records button{text-align:left;display:grid;gap:5px;padding:12px;border:1px solid var(--admin-line);background:var(--admin-soft);border-radius:6px;color:var(--admin-text);cursor:pointer}
.sponsorship-records button.selected{border-color:var(--admin-accent-border);background:var(--admin-tint);box-shadow:inset 3px 0 var(--admin-gold)}
.sponsorship-records button:focus-visible{outline-offset:-4px}
.sponsorship-records button:hover{border-color:var(--admin-gold)}
.sponsorship-records button,.sponsorship-admin :is(input,textarea,select){border-radius:var(--admin-radius)}
.sponsorship-records span{font-size:10px;letter-spacing:.05em;color:var(--admin-accent);font-weight:800}
.sponsorship-records strong{font-size:15px;overflow-wrap:anywhere}
.sponsorship-records small{font-size:12px;color:var(--admin-muted)}
.sponsorship-workspace{min-width:0;display:grid;gap:17px}
.sponsorship-editor,.sponsorship-preview,.sponsorship-intro{padding:12px;min-width:0}
.sponsorship-editor-head{display:flex;justify-content:space-between;align-items:start;gap:16px;flex-wrap:wrap;margin-bottom:17px}
.sponsorship-editor-head h2,.sponsorship-intro h2{margin:0 0 5px}
.sponsorship-editor form{display:grid;gap:15px}
.sponsorship-actions{display:flex;gap:8px;align-items:center;flex-wrap:wrap}
.sponsorship-actions :global([data-record-actions]){margin-inline-start:auto}
.sponsorship-actions > button,.sponsorship-editor .admin-secondary{min-height:44px}
.sponsorship-error{color:var(--admin-error-ink);font-size:13px}
.sponsorship-notice{color:var(--admin-success-ink);font-size:13px}
.sponsorship-media{max-height:520px;overflow-y:auto;min-width:0}
.sponsorship-preview{display:grid;gap:14px;align-content:start}
.sponsorship-preview-header{display:flex;justify-content:space-between;gap:9px;flex-wrap:wrap;color:var(--admin-accent);font-size:11px;letter-spacing:.03em}
.sponsorship-preview-header span{color:var(--admin-muted)}
.sponsorship-preview-image{height:220px;background:var(--admin-surface);display:grid;place-items:center;border:1px solid var(--admin-line);border-radius:6px}
.sponsorship-preview-image :global(img){max-height:100%;max-width:100%;object-fit:contain;padding:10px}
.sponsorship-preview h2{font:italic 900 clamp(25px,3vw,35px)/1.1 'Fira Sans Extra Condensed',sans-serif;margin:0}
.sponsorship-preview p{color:var(--admin-text);white-space:pre-wrap;overflow-wrap:anywhere}
.sponsorship-preview>a{color:var(--admin-accent)}
@media(max-width:960px){.sponsorship-grid{grid-template-columns:minmax(0,1fr)}.sponsorship-records{max-height:300px}}
</style>
