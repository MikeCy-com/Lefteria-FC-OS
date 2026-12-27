<script lang="ts">
  import {getContext,onDestroy,untrack} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {createApiClient} from '../../../lib/api/client.ts';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import ImageFilePicker from '../../../lib/ui/ImageFilePicker.svelte';
  import PublicImage from '../../../lib/public/PublicImage.svelte';
  import {publicAppHref} from '../../../lib/mobile/navigation.ts';
  import {publishedMediaUrl} from '../../../lib/admin/published-media.ts';
  import {managedWebsiteMediaUrl,validWebsiteMediaAlt,parseWebsiteMediaUpload,websiteMediaUploadError} from '../../../lib/admin/website-media-upload.ts';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type Item={id:string;name:string;image_url:string|null;imported_image_url:string|null;has_override:boolean;version:number};
  type SelectedImage=NonNullable<ReturnType<typeof parseWebsiteMediaUpload>>;
  type Attempt={file:File;key:string;scope:string;owner:Owner;id:string;alt:string};
  const api=createApiClient({baseUrl:browser?window.location.origin:''});
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const allowed=$derived($auth.status==='authenticated'&&$auth.session&&
    ['manager','super_admin'].includes($auth.session.user.role)&&
    hasAdminPermission($auth.session.user.permissions,'shop:read')&&
    hasAdminPermission($auth.session.user.permissions,'shop:write')?
    $auth.session.user.organizations.filter(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'):[]);
  const authority=$derived(JSON.stringify([$auth.status,$auth.session?.user.id,$auth.session?.user.role,
    $auth.session?.user.permissions,allowed.map(o=>o.id)]));
  let owner=$state<Owner|null>(null);
  let rows=$state<Item[]>([]);
  let unsupported=$state<Item[]>([]);
  let verifiedOwner=$state<Owner|null>(null);
  const ownerLabel=$derived(owner==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία');
  let selectedId=$state<string|null>(null);
  let query=$state('');
  let reload=$state(0);
  let loading=$state(false);
  let busy=$state<'upload'|'save'|null>(null);
  let problem=$state('');
  let notice=$state('');
  let recovery:{organization:Owner;identity:string;id:string;message:string}|null=null;
  let alt=$state('');
  let staged=$state<SelectedImage|null>(null);
  let attempt=$state.raw<Attempt|null>(null);
  let operation:AbortController|null=null;
  let disposed=false;
  const selected=$derived(rows.find(row=>row.id===selectedId)??null);
  const filtered=$derived(rows.filter(row=>row.name.toLocaleLowerCase('el').includes(query.trim().toLocaleLowerCase('el'))));
  const canWrite=$derived(!!owner&&allowed.some(o=>o.id===owner));
  const pickerLocked=$derived(!!busy||loading||!!attempt||!!staged||!canWrite);
  const scope=$derived(JSON.stringify([authority,owner,selectedId,selected?.version,reload]));
  const validId=(x:unknown):x is string=>typeof x==='string'&&x.length>0&&x.length<=128&&
    x.trim()===x&&!/[\u0000-\u001f\u007f-\u009f]/.test(x);
  const routable=({id}:Item)=>id!=='.'&&id!=='..'&&!/[\/\\]/.test(id);
  function itemValid(x:unknown):x is Item {
    if(!x||typeof x!=='object'||Array.isArray(x))return false;
    const p=x as Partial<Item>;
    const image=(v:unknown)=>v===null||typeof v==='string'&&v.length<=2048;
    return validId(p.id)&&typeof p.name==='string'&&!!p.name.trim()&&p.name.length<=500&&
      image(p.image_url)&&image(p.imported_image_url)&&typeof p.has_override==='boolean'&&
      Number.isSafeInteger(p.version)&&Number(p.version)>=0&&
      (p.has_override?Number(p.version)>0&&!!managedWebsiteMediaUrl(p.image_url):p.image_url===p.imported_image_url);
  }
  function clearSelection(){
    operation?.abort();operation=null;
    busy=null;attempt=null;staged=null;alt='';problem='';notice='';
  }
  function clearCatalog(){
    clearSelection();rows=[];unsupported=[];selectedId=null;verifiedOwner=null;
  }
  function accessChanged(){
    clearCatalog();
    problem='Η πρόσβαση στον κατάλογο άλλαξε.';
    void auth.bootstrap();
  }
  onDestroy(()=>{disposed=true;operation?.abort();});
  $effect(()=>{
    if(!allowed.some(o=>o.id===owner))owner=(allowed[0]?.id as Owner|undefined)??null;
  });
  $effect(()=>{
    if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});
  });
  $effect(()=>{
    const organization=owner,identity=authority;
    void reload;
    const previous=recovery;
    recovery=null;
    untrack(()=>{clearCatalog();loading=false;});
    if(!browser||!organization||!allowed.some(o=>o.id===organization))return;
    const controller=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const {response,data}=await api.GET('/api/admin/website/shop-products',{
          params:{query:{organization_id:organization}},
          credentials:'same-origin',cache:'no-store',signal:controller.signal,headers:{Accept:'application/json'}
        });
        if(controller.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){accessChanged();return;}
        if(!response.ok||data?.organization_id!==organization||!Array.isArray(data.products)||data.products.length>500||
          !data.products.every(itemValid)||new Set(data.products.map(p=>p.id)).size!==data.products.length){
          problem='Η απόκριση προϊόντων δεν επαληθεύτηκε.';return;
        }
        // Validate every imported row and all raw IDs before restricting writes to route segments.
        rows=data.products.filter(routable);
        unsupported=data.products.filter(p=>!routable(p));
        verifiedOwner=organization;
        if(previous?.organization===organization&&previous.identity===identity){
          problem=previous.message;
          if(rows.some(p=>p.id===previous.id))selectedId=previous.id;
        }
      }catch{if(!controller.signal.aborted)problem='Αποτυχία φόρτωσης καταλόγου. Δοκιμάστε ξανά.';}
      finally{if(!controller.signal.aborted)loading=false;}
    })();
    return()=>controller.abort();
  });
  function select(id:string){
    if(busy||id===selectedId||!rows.some(r=>r.id===id))return;
    if(staged&&!window.confirm('Να απορριφθεί η μη αποθηκευμένη εικόνα;'))return;
    clearSelection();selectedId=id;
  }
  function changeOwner(value:Owner){
    if(busy||!allowed.some(o=>o.id===value)||value===owner)return;
    if(staged&&!window.confirm('Να απορριφθεί η μη αποθηκευμένη εικόνα;'))return;
    owner=value;
  }
  function cancelUpload(){
    if(busy==='save'||!attempt)return;
    operation?.abort();operation=null;busy=null;attempt=null;problem='';
  }
  function current(a:Attempt){
    return !disposed&&attempt===a&&a.scope===scope&&canWrite&&!staged&&
      owner===a.owner&&selected?.id===a.id&&alt===a.alt;
  }
  function choose(file:File){
    if(pickerLocked||!owner||!selected||!validWebsiteMediaAlt(alt))return;
    const next:Attempt={file,key:crypto.randomUUID(),scope,owner,id:selected.id,alt};
    attempt=next;void upload(next);
  }
  async function upload(a:Attempt){
    if(busy||!current(a))return;
    const controller=new AbortController();
    operation=controller;busy='upload';problem='';notice='';
    try{
      const {response,data}=await api.POST('/api/admin/website/shop-products/{id}/media',{
        credentials:'same-origin',cache:'no-store',signal:controller.signal,
        params:{query:{organization_id:a.owner},path:{id:a.id},
          header:{'X-Lefteria-Admin':'1','Idempotency-Key':a.key}},
        headers:{Accept:'application/json'},
        body:{alt:a.alt,file:a.file},
        bodySerializer:({alt,file})=>{
          const form=new FormData();
          form.append('alt',alt);
          form.append('file',file,a.file.name);
          return form;
        }
      });
      if(controller.signal.aborted||!current(a))return;
      if(response.status===401){auth.invalidateSession();cancelUpload();return;}
      if(response.status===403){accessChanged();return;}
      if(!response.ok){problem=websiteMediaUploadError(response.status);return;}
      const uploaded=parseWebsiteMediaUpload(data);
      if(!uploaded){problem='Η εικόνα δεν επαληθεύτηκε.';return;}
      staged=uploaded;attempt=null;
      notice=`Η εικόνα μεταφορτώθηκε ιδιωτικά. Αποθηκεύστε τη για να εμφανιστεί στον κατάλογο: ${ownerLabel}.`;
    }catch{if(!controller.signal.aborted&&current(a))problem='Αποτυχία μεταφόρτωσης. Δοκιμάστε ξανά.';}
    finally{if(operation===controller){operation=null;busy=null;}}
  }
  async function save(restore:boolean){
    if(busy||loading||attempt||!canWrite||!owner||!selected||
      (restore?!!staged||!selected.has_override:!staged))return;
    if(!window.confirm(`${restore?'Επαναφορά της αρχικής εικόνας':'Αποθήκευση της νέας εικόνας'} στον κατάλογο: ${ownerLabel};`))return;
    const currentScope=scope,organization=owner,item=selected,asset=restore?null:staged;
    const controller=new AbortController();operation=controller;busy='save';problem='';notice='';
    let message='Η αποθήκευση δεν επαληθεύτηκε. Ελέγξτε την τρέχουσα εικόνα πριν επαναλάβετε.';
    try{
      const {response,data:result}=await api.PUT('/api/admin/website/shop-products/{id}/image',{
        credentials:'same-origin',cache:'no-store',signal:controller.signal,
        params:{query:{organization_id:organization},path:{id:item.id},header:{'X-Lefteria-Admin':'1'}},
        headers:{'Content-Type':'application/json',Accept:'application/json'},
        body:asset?{expected_version:item.version,asset_id:asset.asset_id,variant:asset.variant}
          :{expected_version:item.version,asset_id:null,variant:null}
      });
      if(controller.signal.aborted||currentScope!==scope||!canWrite)return;
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){accessChanged();return;}
      if(response.status===409)message='Η εικόνα άλλαξε από άλλο διαχειριστή. Ελέγξτε την τρέχουσα εικόνα.';
      if(!response.ok||result?.organization_id!==organization||result.product_id!==item.id||
         result.version!==item.version+1||result.has_override!==!restore||
         result.image_url!==(asset?.url??null))throw Error(message);
      rows=rows.map(row=>row.id===item.id?{...row,version:result.version,has_override:!restore,
        image_url:asset?.url??row.imported_image_url}:row);
      staged=null;alt='';
      notice=`${restore?'Επαναφέρθηκε η αρχική εικόνα':'Η νέα εικόνα αποθηκεύτηκε'} στον κατάλογο: ${ownerLabel}.`;
    }catch{
      // The write may already have committed. Re-read before allowing another edit.
      if(!controller.signal.aborted&&currentScope===scope&&canWrite){
        recovery={organization,identity:authority,id:item.id,message};
        reload++;
      }
    }
    finally{if(operation===controller){operation=null;busy=null;}}
  }
  function refresh(){
    if(busy)return;
    if(staged&&!window.confirm('Να απορριφθεί η μη αποθηκευμένη εικόνα;'))return;
    reload++;
  }
</script>

<svelte:head><title>Εικόνες ηλεκτρονικού καταστήματος | ΛΕΥΤΕΡΙΑ FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="shop-images" busy={$auth.busy||!!busy} onLogout={()=>void auth.logout()}>
    <section class="shop-images" data-testid="admin-shop-images">
      <header class="admin-workspace-intro">
        <p class="admin-eyebrow">ΔΗΜΟΣΙΟ ΚΑΤΑΣΤΗΜΑ</p>
        <h1>Εικόνες ηλεκτρονικού καταστήματος</h1>
        <p class="admin-muted">Αλλαγή φωτογραφιών υπαρχόντων προϊόντων. Οι τιμές, το απόθεμα και ο ιδιωτικός κατάλογος POS δεν αλλάζουν.</p>
        {#if canWrite&&owner&&verifiedOwner===owner&&!loading}
          <a class="admin-secondary" href={publicAppHref('shop',{organization_id:owner,catalog:'merchandise'})}>Δημόσιος κατάλογος: {ownerLabel}</a>
        {/if}
      </header>
      {#if canWrite&&owner}
        <div class="admin-panel shop-image-toolbar">
          <label>Οργανισμός
            <select value={owner} disabled={!!busy} onchange={event=>{changeOwner(event.currentTarget.value as Owner);event.currentTarget.value=owner??'';}}>
              {#each allowed as organization (organization.id)}
                <option value={organization.id}>{organization.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>
              {/each}
            </select>
          </label>
          <button type="button" class="admin-secondary" disabled={loading||!!busy} onclick={refresh}>Ανανέωση καταλόγου</button>
        </div>
        {#if problem}<p class="admin-error" role="alert">{problem}</p>{/if}
        {#if notice}<p class="admin-muted" role="status">{notice}</p>{/if}
        <div class="shop-image-layout">
          <aside class="admin-panel shop-image-directory">
            <label>Αναζήτηση προϊόντος<input type="search" bind:value={query} placeholder="Όνομα προϊόντος"/></label>
            {#if loading}<p role="status">Φόρτωση καταλόγου…</p>
            {:else if verifiedOwner&&!rows.length}<p class="admin-muted">{unsupported.length?'Δεν υπάρχουν προϊόντα με επεξεργάσιμη εικόνα.':'Ο κατάλογος είναι κενός.'}</p>
            {:else if verifiedOwner&&!filtered.length}<p class="admin-muted">Δεν υπάρχουν διαθέσιμα προϊόντα για αυτό το φίλτρο.</p>
            {:else}
              {#each filtered as item (item.id)}
                <button type="button" class:selected={item.id===selectedId} class="shop-image-record"
                  aria-current={item.id===selectedId?'true':undefined} disabled={!!busy} onclick={()=>select(item.id)}>
                  <strong>{item.name}</strong><small>{item.has_override?'Ενημερωμένη εικόνα':'Αρχική εικόνα'}</small>
                </button>
              {/each}
            {/if}
            {#if unsupported.length}
              <p class="admin-muted">Τα παρακάτω προϊόντα έχουν μη υποστηριζόμενο αναγνωριστικό. Η εικόνα τους δεν μπορεί να αλλάξει εδώ.</p>
              <ul>{#each unsupported as item (item.id)}<li>{item.name}</li>{/each}</ul>
            {/if}
          </aside>
          <section class="admin-panel shop-image-detail">
            {#if selected}
              <h2>{selected.name}</h2>
              <p class="admin-muted">Έκδοση εικόνας {selected.version} · {selected.has_override?'Αποθηκευμένη αλλαγή':'Αρχικός κατάλογος'}</p>
              <figure class="shop-image-preview">
                {#if staged}<img src={staged.url} alt="Ιδιωτική προεπισκόπηση προϊόντος" referrerpolicy="no-referrer"/>
                {:else if managedWebsiteMediaUrl(selected.image_url)}<img src={selected.image_url??''} alt={selected.name} referrerpolicy="no-referrer"/>
                {:else if publishedMediaUrl(selected.image_url)}<PublicImage src={selected.image_url??''} alt={selected.name}/>
                {:else}<p class="admin-muted">Χωρίς διαθέσιμη εικόνα</p>{/if}
                <figcaption>{staged?'Νέα ιδιωτική εικόνα · όχι δημοσιευμένη':'Τρέχουσα εικόνα καταστήματος'}</figcaption>
              </figure>
              <label>Περιγραφή νέας εικόνας
                <input maxlength="500" bind:value={alt} disabled={pickerLocked} placeholder="Περιγράψτε το προϊόν"/>
              </label>
              {#key scope+(attempt?.key??staged?.asset_id??'')}
                <ImageFilePicker kind="product" label="Επιλογή φωτογραφίας προϊόντος"
                  acceptedTypes={['image/jpeg','image/png','image/webp']} maxBytes={10*1024*1024}
                  disabled={pickerLocked||!validWebsiteMediaAlt(alt)}
                  uploadDetails="JPEG, PNG ή WebP · έως 10 MiB. Προσθέστε πρώτα περιγραφή εικόνας." onConfirm={choose}/>
              {/key}
              {#if busy==='upload'}
                <p role="status">Μεταφόρτωση και βελτιστοποίηση…</p>
                <button type="button" class="admin-secondary" onclick={cancelUpload}>Ακύρωση μεταφόρτωσης</button>
              {:else if attempt&&problem}
                <div class="shop-image-actions">
                  <button type="button" class="admin-secondary" onclick={()=>attempt&&void upload(attempt)}>Δοκιμή ξανά</button>
                  <button type="button" class="admin-secondary" onclick={cancelUpload}>Ακύρωση</button>
                </div>
              {/if}
              <div class="shop-image-actions">
                <button type="button" class="admin-primary" disabled={!!busy||loading||!!attempt||!staged}
                  onclick={()=>void save(false)}>{busy==='save'?'Αποθήκευση…':'Αποθήκευση στην ιστοσελίδα'}</button>
                {#if staged}<button type="button" class="admin-secondary" disabled={!!busy}
                  onclick={clearSelection}>Απόρριψη νέας εικόνας</button>{/if}
                {#if selected.has_override}<button type="button" class="admin-secondary" disabled={pickerLocked}
                  onclick={()=>void save(true)}>Επαναφορά αρχικής εικόνας</button>{/if}
              </div>
            {:else}<h2>Επιλέξτε προϊόν</h2><p class="admin-muted">Μόνο υπάρχοντα δημόσια προϊόντα εμφανίζονται εδώ.</p>{/if}
          </section>
        </div>
      {:else}<div class="admin-panel"><p role="alert">Δεν έχετε πρόσβαση στη διαχείριση εικόνων του δημόσιου καταστήματος.</p></div>{/if}
    </section>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  .shop-images{display:grid;gap:16px;min-width:0}
  .shop-image-toolbar,.shop-image-actions{display:flex;flex-wrap:wrap;align-items:end;gap:12px}
  .shop-image-layout{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,2fr);gap:16px}
  .shop-image-directory,.shop-image-detail{display:grid;align-content:start;gap:12px;min-width:0;padding:16px}
  .shop-image-directory li{overflow-wrap:anywhere}
  .shop-image-toolbar{padding:12px 16px}
  .shop-images label{display:grid;gap:6px;min-width:0}
  .shop-image-record{display:grid;text-align:left;gap:4px;padding:12px;border:1px solid var(--admin-line);background:var(--admin-surface);color:inherit;overflow-wrap:anywhere;min-width:0}
  .shop-image-record.selected{border-color:var(--admin-accent);background:var(--admin-surface-raised)}
  .shop-image-record small,.shop-image-preview figcaption{color:var(--admin-muted);font-size:.8125rem}
  .shop-image-preview{margin:0;display:grid;gap:6px;min-width:0}
  .shop-image-preview :global(img){width:100%;max-height:320px;object-fit:contain;display:block;background:var(--admin-surface);border:1px solid var(--admin-line)}
  @media(max-width:720px){.shop-image-layout{grid-template-columns:minmax(0,1fr)}.shop-image-actions button{flex:1;white-space:normal}}
</style>
