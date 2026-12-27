<script lang="ts">
  import {getContext,onDestroy,untrack} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import ImageFilePicker from '../../../lib/ui/ImageFilePicker.svelte';
  import PublicImage from '../../../lib/public/PublicImage.svelte';
  import {publishedMediaUrl} from '../../../lib/admin/published-media.ts';
  import {managedWebsiteMediaUrl,validWebsiteMediaAlt,parseWebsiteMediaUpload,websiteMediaUploadError} from '../../../lib/admin/website-media-upload.ts';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type Item={id:string;name:string;image_url:string|null;imported_image_url:string|null;has_override:boolean;version:number};
  type SelectedImage=NonNullable<ReturnType<typeof parseWebsiteMediaUpload>>;
  type Attempt={file:File;key:string;scope:string;owner:Owner;id:string;alt:string};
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
  let selectedId=$state<string|null>(null);
  let query=$state('');
  let reload=$state(0);
  let loading=$state(false);
  let busy=$state<'upload'|'save'|null>(null);
  let problem=$state('');
  let notice=$state('');
  let conflict=$state(false);
  let alt=$state('');
  let staged=$state<SelectedImage|null>(null);
  let attempt=$state.raw<Attempt|null>(null);
  let operation:AbortController|null=null;
  let disposed=false;
  const selected=$derived(rows.find(row=>row.id===selectedId)??null);
  const filtered=$derived(rows.filter(row=>row.name.toLocaleLowerCase('el').includes(query.trim().toLocaleLowerCase('el'))));
  const canWrite=$derived(!!owner&&allowed.some(o=>o.id===owner));
  const root='/api/admin/website/shop-products';
  const scope=$derived(JSON.stringify([authority,owner,selectedId,selected?.version,reload]));
  const validId=(x:unknown):x is string=>typeof x==='string'&&x.length>0&&x.length<=128&&
    x.trim()===x&&!/[\/\\\u0000-\u001f\u007f]/.test(x);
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
    busy=null;attempt=null;staged=null;alt='';conflict=false;problem='';notice='';
  }
  onDestroy(()=>{disposed=true;operation?.abort();});
  $effect(()=>{
    if(!allowed.some(o=>o.id===owner))owner=(allowed[0]?.id as Owner|undefined)??null;
  });
  $effect(()=>{
    if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});
  });
  $effect(()=>{
    const organization=owner,identity=authority,ticket=reload;
    void identity;void ticket;
    untrack(()=>{clearSelection();rows=[];selectedId=null;loading=false;});
    if(!browser||!organization||!allowed.some(o=>o.id===organization))return;
    const controller=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const response=await fetch(root+'?organization_id='+encodeURIComponent(organization),{
          credentials:'same-origin',cache:'no-store',signal:controller.signal,headers:{Accept:'application/json'}
        });
        if(controller.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση στον κατάλογο άλλαξε.');}
        if(!response.ok)throw Error('Ο δημόσιος κατάλογος δεν είναι διαθέσιμος.');
        const value:unknown=await response.json();
        if(!value||typeof value!=='object'||Array.isArray(value))throw Error('Μη έγκυρος κατάλογος.');
        const data=value as {organization_id?:unknown;products?:unknown};
        if(data.organization_id!==organization||!Array.isArray(data.products)||data.products.length>500||
          !data.products.every(itemValid)||new Set(data.products.map(p=>p.id)).size!==data.products.length)
          throw Error('Η απόκριση προϊόντων δεν επαληθεύτηκε.');
        if(!controller.signal.aborted){rows=data.products;}
      }catch(error){if(!controller.signal.aborted)problem=error instanceof Error?error.message:'Αποτυχία φόρτωσης.';}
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
    if(busy==='save')return;
    operation?.abort();operation=null;busy=null;attempt=null;problem='';
  }
  function current(a:Attempt){
    return !disposed&&attempt===a&&a.scope===scope&&canWrite&&!conflict&&
      owner===a.owner&&selected?.id===a.id&&alt===a.alt;
  }
  function choose(file:File){
    if(busy||loading||!canWrite||!owner||!selected||conflict||!validWebsiteMediaAlt(alt))return;
    const next:Attempt={file,key:crypto.randomUUID(),scope,owner,id:selected.id,alt};
    attempt=next;void upload(next);
  }
  async function upload(a:Attempt){
    if(busy||!current(a))return;
    const controller=new AbortController();
    operation=controller;busy='upload';problem='';notice='';
    const data=new FormData();data.append('alt',a.alt);data.append('file',a.file);
    try{
      const response=await fetch(root+'/'+encodeURIComponent(a.id)+'/media?organization_id='+encodeURIComponent(a.owner),{
        method:'POST',credentials:'same-origin',cache:'no-store',signal:controller.signal,
        headers:{'X-Lefteria-Admin':'1','Idempotency-Key':a.key,Accept:'application/json'},body:data
      });
      if(controller.signal.aborted||!current(a))return;
      if(response.status===401){auth.invalidateSession();cancelUpload();return;}
      if(response.status===403){void auth.bootstrap();cancelUpload();problem='Η πρόσβαση στο προϊόν άλλαξε.';return;}
      if(!response.ok)throw Error(websiteMediaUploadError(response.status));
      const uploaded=parseWebsiteMediaUpload(await response.json());
      if(controller.signal.aborted||!current(a))return;
      if(!uploaded)throw Error('Η εικόνα δεν επαληθεύτηκε.');
      staged=uploaded;attempt=null;
      notice='Η εικόνα μεταφορτώθηκε ιδιωτικά. Αποθηκεύστε τη για να εμφανιστεί στην ιστοσελίδα.';
    }catch(error){if(!controller.signal.aborted&&current(a))problem=error instanceof Error?error.message:'Αποτυχία μεταφόρτωσης.';}
    finally{if(operation===controller){operation=null;busy=null;}}
  }
  async function save(restore:boolean){
    if(busy||loading||conflict||!canWrite||!owner||!selected||(!restore&&!staged)||restore&&!selected.has_override)return;
    if(!window.confirm(restore?'Επαναφορά της αρχικής εικόνας στην ιστοσελίδα;':'Αποθήκευση της νέας εικόνας στο δημόσιο κατάστημα;'))return;
    const currentScope=scope,organization=owner,item=selected,asset=restore?null:staged;
    const controller=new AbortController();operation=controller;busy='save';problem='';notice='';attempt=null;
    try{
      const response=await fetch(root+'/'+encodeURIComponent(item.id)+'/image?organization_id='+encodeURIComponent(organization),{
        method:'PUT',credentials:'same-origin',cache:'no-store',signal:controller.signal,
        headers:{'X-Lefteria-Admin':'1','Content-Type':'application/json',Accept:'application/json'},
        body:JSON.stringify({expected_version:item.version,asset_id:asset?.asset_id??null,variant:asset?.variant??null})
      });
      if(controller.signal.aborted||currentScope!==scope||!canWrite)return;
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
      if(response.status===409){conflict=true;throw Error('Η εικόνα άλλαξε από άλλο διαχειριστή. Ανανεώστε τον κατάλογο.');}
      if(!response.ok)throw Error('Η αποθήκευση της εικόνας δεν ολοκληρώθηκε.');
      const result=await response.json();
      if(controller.signal.aborted||currentScope!==scope||!canWrite)return;
      if(result?.organization_id!==organization||result.product_id!==item.id||
         result.version!==item.version+1||result.has_override!==!restore||
         result.image_url!==(asset?.url??null))throw Error('Η αποθήκευση δεν επαληθεύτηκε. Ανανεώστε πριν επαναλάβετε.');
      rows=rows.map(row=>row.id===item.id?{...row,version:result.version,has_override:!restore,
        image_url:asset?.url??row.imported_image_url}:row);
      staged=null;alt='';
      notice=restore?'Επαναφέρθηκε η αρχική εικόνα.':'Η νέα εικόνα αποθηκεύτηκε στο δημόσιο κατάστημα.';
    }catch(error){if(!controller.signal.aborted&&currentScope===scope)problem=error instanceof Error?error.message:'Αποτυχία αποθήκευσης.';}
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
        <a class="admin-secondary" href="/shop?tab=merchandise">Δημόσια προβολή</a>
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
            {:else if !filtered.length}<p class="admin-muted">Δεν υπάρχουν διαθέσιμα προϊόντα για αυτό το φίλτρο.</p>
            {:else}
              {#each filtered as item (item.id)}
                <button type="button" class:selected={item.id===selectedId} class="shop-image-record"
                  aria-current={item.id===selectedId?'true':undefined} disabled={!!busy} onclick={()=>select(item.id)}>
                  <strong>{item.name}</strong><small>{item.has_override?'Ενημερωμένη εικόνα':'Αρχική εικόνα'}</small>
                </button>
              {/each}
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
                <input maxlength="500" value={alt} disabled={!!busy||conflict}
                  oninput={event=>{cancelUpload();alt=event.currentTarget.value;}} placeholder="Περιγράψτε το προϊόν"/>
              </label>
              {#key scope}
                <ImageFilePicker kind="product" label="Επιλογή φωτογραφίας προϊόντος"
                  acceptedTypes={['image/jpeg','image/png','image/webp']} maxBytes={10*1024*1024}
                  disabled={!!busy||loading||conflict||!validWebsiteMediaAlt(alt)}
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
                <button type="button" class="admin-primary" disabled={!!busy||!staged||conflict}
                  onclick={()=>void save(false)}>{busy==='save'?'Αποθήκευση…':'Αποθήκευση στην ιστοσελίδα'}</button>
                {#if staged}<button type="button" class="admin-secondary" disabled={!!busy}
                  onclick={()=>{cancelUpload();staged=null;notice='';}}>Απόρριψη νέας εικόνας</button>{/if}
                {#if selected.has_override}<button type="button" class="admin-secondary" disabled={!!busy||conflict}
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
  .shop-image-toolbar{padding:12px 16px}
  .shop-images label{display:grid;gap:6px;min-width:0}
  .shop-image-record{display:grid;text-align:left;gap:4px;padding:12px;border:1px solid var(--admin-line);background:var(--admin-surface);color:inherit;overflow-wrap:anywhere;min-width:0}
  .shop-image-record.selected{border-color:var(--admin-accent);background:var(--admin-surface-raised)}
  .shop-image-record small,.shop-image-preview figcaption{color:var(--admin-muted);font-size:.8125rem}
  .shop-image-preview{margin:0;display:grid;gap:6px;min-width:0}
  .shop-image-preview :global(img){width:100%;max-height:320px;object-fit:contain;display:block;background:var(--admin-surface);border:1px solid var(--admin-line)}
  @media(max-width:720px){.shop-image-layout{grid-template-columns:minmax(0,1fr)}.shop-image-actions button{flex:1;white-space:normal}}
</style>
