<script lang="ts">
  import {onMount} from 'svelte';
  import ImageFilePicker from '../ui/ImageFilePicker.svelte';
  import {managedWebsiteMediaUrl,validWebsiteMediaAlt,parseWebsiteMediaUpload,websiteMediaUploadError} from './website-media-upload.ts';

  let {groupId,actorId,onExpired,onRevoked}:{
    groupId:string;actorId:string;onExpired:()=>void;onRevoked:()=>void
  }=$props();
  const owner='lefteria_fc_academy';
  type Image=NonNullable<ReturnType<typeof parseWebsiteMediaUpload>>;
  type Photo={organization_id:string;group_id:string;revision:number;asset_id:string|null;variant:string|null};
  type Attempt={file:File;key:string;groupId:string;actorId:string;revision:number;alt:string};
  let photo=$state<Photo|null>(null);
  let staged=$state<Image|null>(null);
  let attempt=$state.raw<Attempt|null>(null);
  let alt=$state('Ομαδική φωτογραφία');
  let busy=$state<'load'|'upload'|'save'|null>(null);
  let problem=$state('');
  let notice=$state('');
  let conflict=$state(false);
  let operation:AbortController|null=null;
  let alive=false;
  const root=$derived('/api/admin/football/academy-group-profiles/'+encodeURIComponent(groupId));
  const query='?organization_id='+owner;
  const currentUrl=$derived(photo?.asset_id&&photo.variant?managedWebsiteMediaUrl('/api/media/'+photo.asset_id+'/'+photo.variant):null);
  function checkedPhoto(raw:unknown,id:string):Photo|null {
    if(!raw||typeof raw!=='object'||Array.isArray(raw))return null;
    const p=raw as Photo;
    if(p.organization_id!==owner||p.group_id!==id||!Number.isSafeInteger(p.revision)||p.revision<0)return null;
    if(p.asset_id===null&&p.variant===null)return p;
    if(p.revision<1||typeof p.asset_id!=='string'||typeof p.variant!=='string'||
       !managedWebsiteMediaUrl('/api/media/'+p.asset_id+'/'+p.variant))return null;
    return p;
  }
  function accessChanged(response:Response){
    if(response.status!==401&&response.status!==403)return false;
    photo=null;staged=null;attempt=null;conflict=true;
    if(response.status===401)onExpired();else onRevoked();
    return true;
  }
  function stillCurrent(controller:AbortController,id:string,actor:string){
    return alive&&operation===controller&&!controller.signal.aborted&&groupId===id&&actorId===actor;
  }
  function end(controller:AbortController){
    if(operation===controller){operation=null;busy=null;}
  }
  async function load(){
    if(!alive||busy)return;
    const controller=new AbortController(),id=groupId,actor=actorId;
    operation=controller;busy='load';problem='';notice='';photo=null;staged=null;attempt=null;conflict=false;
    try{
      const response=await fetch(root+'/photo'+query,{credentials:'same-origin',cache:'no-store',
        signal:controller.signal,headers:{Accept:'application/json'}});
      if(!stillCurrent(controller,id,actor)||accessChanged(response))return;
      if(!response.ok)throw Error('Η ιδιωτική φωτογραφία δεν είναι διαθέσιμη.');
      const result=checkedPhoto(await response.json(),id);
      if(!stillCurrent(controller,id,actor))return;
      if(!result)throw Error('Μη επαληθευμένα στοιχεία φωτογραφίας.');
      photo=result;
    }catch(error){if(stillCurrent(controller,id,actor))problem=error instanceof Error?error.message:'Αποτυχία φόρτωσης.';}
    finally{end(controller);}
  }
  onMount(()=>{alive=true;void load();return()=>{alive=false;operation?.abort();operation=null;};});
  function cancel(){
    if(busy==='save'||busy==='load')return;
    operation?.abort();operation=null;busy=null;attempt=null;problem='';
  }
  function currentAttempt(a:Attempt){
    return alive&&attempt===a&&a.groupId===groupId&&a.actorId===actorId&&
      a.revision===photo?.revision&&a.alt===alt&&!conflict;
  }
  function choose(file:File){
    if(busy||!photo||conflict||!validWebsiteMediaAlt(alt))return;
    const a:Attempt={file,key:crypto.randomUUID(),groupId,actorId,revision:photo.revision,alt};
    attempt=a;void upload(a);
  }
  async function upload(a:Attempt){
    if(busy||!currentAttempt(a))return;
    const controller=new AbortController();
    operation=controller;busy='upload';problem='';notice='';
    const form=new FormData();form.append('alt',a.alt);form.append('file',a.file);
    try{
      const response=await fetch(root+'/media'+query,{method:'POST',credentials:'same-origin',cache:'no-store',
        signal:controller.signal,headers:{'X-Lefteria-Admin':'1','Idempotency-Key':a.key,Accept:'application/json'},body:form});
      if(!stillCurrent(controller,a.groupId,a.actorId)||!currentAttempt(a)||accessChanged(response))return;
      if(!response.ok)throw Error(websiteMediaUploadError(response.status));
      const image=parseWebsiteMediaUpload(await response.json());
      if(!stillCurrent(controller,a.groupId,a.actorId)||!currentAttempt(a))return;
      if(!image)throw Error('Η μεταφόρτωση δεν επαληθεύτηκε.');
      staged=image;attempt=null;notice='Η εικόνα μεταφορτώθηκε ιδιωτικά. Αποθηκεύστε τη για να την ορίσετε στο τμήμα.';
    }catch(error){if(stillCurrent(controller,a.groupId,a.actorId)&&currentAttempt(a))
      problem=error instanceof Error?error.message:'Αποτυχία μεταφόρτωσης.';}
    finally{end(controller);}
  }
  async function save(remove:boolean){
    if(busy||!photo||conflict||remove&&!photo.asset_id||!remove&&!staged)return;
    if(!window.confirm(remove?'Αφαίρεση της ιδιωτικής φωτογραφίας;':'Αποθήκευση της φωτογραφίας μόνο για εξουσιοδοτημένους διαχειριστές;'))return;
    const id=groupId,actor=actorId,revision=photo.revision,asset=remove?null:staged;
    const controller=new AbortController();
    operation=controller;busy='save';attempt=null;problem='';notice='';
    try{
      const response=await fetch(root+'/photo'+query,{method:'PUT',credentials:'same-origin',cache:'no-store',
        signal:controller.signal,headers:{'X-Lefteria-Admin':'1','Content-Type':'application/json',Accept:'application/json'},
        body:JSON.stringify({expected_revision:revision,asset_id:asset?.asset_id??null,variant:asset?.variant??null})});
      if(!stillCurrent(controller,id,actor)||accessChanged(response))return;
      if(response.status===409){conflict=true;throw Error('Η φωτογραφία άλλαξε. Ανανεώστε τα στοιχεία.');}
      if(!response.ok)throw Error('Η αποθήκευση δεν ολοκληρώθηκε.');
      const result=checkedPhoto(await response.json(),id);
      if(!stillCurrent(controller,id,actor))return;
      if(!result||result.revision!==revision+1||result.asset_id!==(asset?.asset_id??null)||
        result.variant!==(asset?.variant??null)){
        conflict=true;throw Error('Η αποθήκευση δεν επαληθεύτηκε. Ανανεώστε τα στοιχεία.');
      }
      photo=result;staged=null;notice=remove?'Η φωτογραφία αφαιρέθηκε.':'Η ιδιωτική φωτογραφία αποθηκεύτηκε.';
    }catch(error){if(stillCurrent(controller,id,actor)){
      conflict=true;problem=error instanceof Error?error.message:'Αποτυχία αποθήκευσης.';}}
    finally{end(controller);}
  }
  function refresh(){
    if(busy||staged&&!window.confirm('Να απορριφθεί η μη αποθηκευμένη εικόνα;'))return;
    void load();
  }
</script>

<section class="group-photo" data-testid="admin-academy-private-group-photo">
  <header>
    <p class="admin-eyebrow">ΙΔΙΩΤΙΚΗ ΦΩΤΟΓΡΑΦΙΑ</p>
    <h3>Ομαδική φωτογραφία</h3>
    <p class="admin-muted">Ορατή μόνο σε εξουσιοδοτημένους διαχειριστές του τμήματος. Δεν εμφανίζεται στο δημόσιο προφίλ, στους γονείς ή στους φιλάθλους. Χρησιμοποιήστε μόνο φωτογραφία για την οποία έχετε την απαιτούμενη άδεια.</p>
  </header>
  {#if problem}<p role="alert">{problem}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if busy==='load'}<p role="status">Φόρτωση φωτογραφίας…</p>
  {:else if photo}
    {#if staged||currentUrl}
      <figure>
        <img src={staged?.url??currentUrl??''} alt="Ιδιωτική ομαδική φωτογραφία" referrerpolicy="no-referrer"/>
        <figcaption>{staged?'Νέα φωτογραφία · δεν έχει αποθηκευτεί':'Αποθηκευμένη ιδιωτική φωτογραφία'}</figcaption>
      </figure>
    {:else}<p class="admin-muted">Δεν υπάρχει αποθηκευμένη φωτογραφία.</p>{/if}
    <label>Περιγραφή φωτογραφίας (χωρίς ονόματα παιδιών)
      <input maxlength="500" value={alt} disabled={!!busy||!!staged||conflict}
        oninput={event=>{cancel();alt=event.currentTarget.value;}}/>
    </label>
    {#key photo.revision}
      <ImageFilePicker kind="academy-group" label="Επιλογή ομαδικής φωτογραφίας"
        acceptedTypes={['image/jpeg','image/png','image/webp']} maxBytes={10*1024*1024}
        disabled={!!busy||!!staged||conflict||!validWebsiteMediaAlt(alt)}
        uploadDetails="JPEG, PNG ή WebP · έως 10 MiB. Προτιμήστε οριζόντια φωτογραφία με ολόκληρη την ομάδα." onConfirm={choose}/>
    {/key}
    {#if busy==='upload'}
      <p role="status">Μεταφόρτωση και βελτιστοποίηση…</p>
      <button type="button" class="admin-secondary" onclick={cancel}>Ακύρωση μεταφόρτωσης</button>
    {:else if attempt&&problem}
      <div class="photo-actions">
        <button type="button" class="admin-secondary" onclick={()=>attempt&&void upload(attempt)}>Δοκιμή ξανά</button>
        <button type="button" class="admin-secondary" onclick={cancel}>Ακύρωση</button>
      </div>
    {/if}
    <div class="photo-actions">
      <button type="button" class="admin-primary" disabled={!!busy||!staged||conflict}
        onclick={()=>void save(false)}>{busy==='save'?'Αποθήκευση…':'Αποθήκευση ιδιωτικής φωτογραφίας'}</button>
      {#if staged}<button type="button" class="admin-secondary" disabled={!!busy}
        onclick={()=>{cancel();staged=null;notice='';}}>Απόρριψη νέας φωτογραφίας</button>{/if}
      {#if photo.asset_id}<button type="button" class="admin-secondary" disabled={!!busy||!!staged||conflict}
        onclick={()=>void save(true)}>Αφαίρεση φωτογραφίας</button>{/if}
    </div>
  {/if}
  <button type="button" class="admin-secondary" disabled={!!busy} onclick={refresh}>Ανανέωση φωτογραφίας</button>
</section>
<style>
  .group-photo{display:grid;gap:12px;min-width:0;padding:16px;border:1px solid var(--admin-line);background:var(--admin-surface)}
  .group-photo header,.group-photo label{display:grid;gap:6px;min-width:0}
  .group-photo h3,.group-photo p{margin:0}
  .group-photo figure{margin:0;display:grid;gap:8px;min-width:0}
  .group-photo img{width:100%;max-height:300px;object-fit:contain;background:var(--admin-surface-raised)}
  .group-photo figcaption{font-size:.875rem;color:var(--admin-muted)}
  .photo-actions{display:flex;flex-wrap:wrap;gap:8px}
  .group-photo button{min-height:44px;max-width:100%;white-space:normal;justify-self:start}
</style>
