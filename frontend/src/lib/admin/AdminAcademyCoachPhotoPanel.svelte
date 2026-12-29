<script lang="ts">
  import {onDestroy} from 'svelte';
  import ImageFilePicker from '../ui/ImageFilePicker.svelte';

  let {staffId,actorId,onExpired,onRevoked}:{
    staffId:string;actorId:string;onExpired:()=>void;onRevoked:()=>void;
  }=$props();
  const endpoint=$derived('/api/admin/football/coaches/'+encodeURIComponent(staffId)+'/photo?organization_id=lefteria_fc_academy');
  let open=$state(false),loading=$state(false),busy=$state(false);
  // A verified empty slot can have revision zero. Null means no write is safe yet.
  let revision=$state<number|null>(null),photoUrl=$state<string|null>(null);
  let selectedFile=$state<File|null>(null),problem=$state(''),notice=$state('');
  let request:AbortController|null=null,disposed=false;

  function clearPhoto(){
    if(photoUrl)URL.revokeObjectURL(photoUrl);
    photoUrl=null;revision=null;selectedFile=null;notice='';
  }
  function accessChanged(response:Response){
    if(response.status!==401&&response.status!==403)return false;
    clearPhoto();
    if(response.status===401)onExpired();else onRevoked();
    problem=response.status===401
      ?'Η σύνδεση έληξε. Συνδεθείτε ξανά.'
      :'Η πρόσβαση σε αυτή τη φωτογραφία ή στο τμήμα δεν είναι πλέον διαθέσιμη.';
    return true;
  }
  function current(controller:AbortController,id:string,actor:string){
    return !disposed&&request===controller&&!controller.signal.aborted&&staffId===id&&actorId===actor;
  }
  function finish(controller:AbortController){
    if(request===controller){request=null;loading=false;busy=false;}
  }
  function responseRevision(response:Response):number|null{
    const raw=response.headers.get('X-Photo-Revision');
    if(!raw||!/^(?:0|[1-9][0-9]{0,9})$/.test(raw))return null;
    const value=Number(raw);
    return Number.isSafeInteger(value)&&value<=1999999999?value:null;
  }
  async function load(savedRevision?:number){
    if(!open||busy||loading||disposed)return;
    const previousRevision=revision,retryFile=selectedFile;
    clearPhoto();
    const controller=new AbortController(),id=staffId,actor=actorId;
    request=controller;loading=true;problem='';
    try{
      const response=await fetch(endpoint,{credentials:'same-origin',cache:'no-store',
        signal:controller.signal,headers:{Accept:'image/jpeg'}});
      if(!current(controller,id,actor)||accessChanged(response))return;
      const nextRevision=responseRevision(response);
      if(nextRevision===null)throw Error('Η έκδοση της φωτογραφίας δεν επαληθεύτηκε.');
      const retry=previousRevision===nextRevision?retryFile:null;
      if(response.status===404){revision=nextRevision;selectedFile=retry;return;}
      if(response.status!==200)throw Error('Η ιδιωτική φωτογραφία δεν είναι διαθέσιμη.');
      if(response.headers.get('Content-Type')?.split(';')[0].trim().toLowerCase()!=='image/jpeg')
        throw Error('Μη έγκυρος τύπος φωτογραφίας.');
      const blob=await response.blob();
      if(!current(controller,id,actor))return;
      if(blob.size<4||blob.size>1024*1024)throw Error('Μη έγκυρο μέγεθος φωτογραφίας.');
      const url=URL.createObjectURL(blob);
      try{
        const preview=new Image();
        preview.src=url;
        try{await preview.decode();}
        catch{throw Error('Η φωτογραφία δεν ανοίγει. Δοκιμάστε ανανέωση.');}
        if(!current(controller,id,actor))return;
        photoUrl=url;revision=nextRevision;selectedFile=retry;
        if(savedRevision===nextRevision)notice='Η ιδιωτική φωτογραφία προπονητή αποθηκεύτηκε.';
      }finally{if(photoUrl!==url)URL.revokeObjectURL(url);}
    }catch(error){if(current(controller,id,actor))problem=error instanceof Error?error.message:'Αποτυχία φόρτωσης φωτογραφίας.';}
    finally{finish(controller);}
  }
  async function upload(file:File){
    if(busy||loading||!open||revision===null||(selectedFile&&file!==selectedFile)||file.size<1||file.size>5*1024*1024)return;
    const controller=new AbortController(),id=staffId,actor=actorId,expected=revision;
    request=controller;busy=true;problem='';notice='';selectedFile=file;
    const form=new FormData();form.append('file',file);
    try{
      const response=await fetch(endpoint,{method:'POST',credentials:'same-origin',cache:'no-store',
        signal:controller.signal,headers:{'X-Lefteria-Admin':'1','If-Match':'"'+expected+'"',Accept:'application/json'},body:form});
      if(!current(controller,id,actor)||accessChanged(response))return;
      if(response.status===409){clearPhoto();throw Error('Η φωτογραφία άλλαξε. Ανανεώστε πριν δοκιμάσετε ξανά.');}
      if(!response.ok)throw Error(response.status===413?'Η εικόνα υπερβαίνει τα 5 MiB.':'Η μεταφόρτωση δεν ολοκληρώθηκε.');
      const raw:unknown=await response.json();
      if(!current(controller,id,actor))return;
      if(!raw||typeof raw!=='object'||Array.isArray(raw))throw Error('Μη επαληθευμένη απάντηση.');
      const saved=raw as Record<string,unknown>;
      if(saved.organization_id!=='lefteria_fc_academy'||saved.staff_id!==id||
        saved.revision!==expected+1||saved.has_photo!==true)
        throw Error('Η αποθήκευση της φωτογραφίας δεν επαληθεύτηκε.');
      clearPhoto();
    }catch(error){if(current(controller,id,actor))problem=error instanceof Error?error.message:'Αποτυχία μεταφόρτωσης.';}
    finally{finish(controller);}
    if(!disposed&&!problem)await load(expected+1);
  }
  async function remove(){
    if(busy||loading||!open||revision===null||selectedFile||!photoUrl||!window.confirm('Να αφαιρεθεί η ιδιωτική φωτογραφία του προπονητή;'))return;
    const controller=new AbortController(),id=staffId,actor=actorId,expected=revision;
    request=controller;busy=true;problem='';notice='';
    try{
      const response=await fetch(endpoint,{method:'DELETE',credentials:'same-origin',cache:'no-store',
        signal:controller.signal,headers:{'X-Lefteria-Admin':'1','If-Match':'"'+expected+'"','Content-Type':'application/json',Accept:'application/json'},
        body:JSON.stringify({})});
      if(!current(controller,id,actor)||accessChanged(response))return;
      if(response.status===409){clearPhoto();throw Error('Η φωτογραφία άλλαξε. Ανανεώστε πριν την αφαιρέσετε.');}
      if(!response.ok)throw Error('Η αφαίρεση δεν ολοκληρώθηκε.');
      const raw:unknown=await response.json();
      if(!current(controller,id,actor))return;
      if(!raw||typeof raw!=='object'||Array.isArray(raw))throw Error('Μη επαληθευμένη απάντηση.');
      const saved=raw as Record<string,unknown>;
      if(saved.organization_id!=='lefteria_fc_academy'||saved.staff_id!==id||
        saved.revision!==expected+1||saved.has_photo!==false)throw Error('Η αφαίρεση δεν επαληθεύτηκε.');
      clearPhoto();revision=expected+1;notice='Η φωτογραφία αφαιρέθηκε.';
    }catch(error){if(current(controller,id,actor))problem=error instanceof Error?error.message:'Αποτυχία αφαίρεσης.';}
    finally{finish(controller);}
  }
  function toggle(){
    if(busy||loading)return;
    open=!open;
    if(open)void load();
    else{clearPhoto();problem='';request?.abort();request=null;}
  }
  onDestroy(()=>{disposed=true;request?.abort();request=null;clearPhoto();});
</script>

<section class="academy-coach-photo" data-testid="admin-academy-coach-private-photo">
  <button type="button" class="admin-secondary photo-toggle" aria-expanded={open} disabled={busy||loading}
    onclick={toggle}>{open?'Κλείσιμο φωτογραφίας':'Φωτογραφία προπονητή'}</button>
  {#if open}
    {#if loading}<p role="status">Φόρτωση ιδιωτικής φωτογραφίας…</p>{/if}
    {#if problem}<p role="alert">{problem}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if photoUrl}
      <img src={photoUrl} alt="Ιδιωτική φωτογραφία προπονητή" referrerpolicy="no-referrer"/>
    {:else if revision!==null}<p class="admin-muted">Δεν υπάρχει αποθηκευμένη φωτογραφία.</p>{/if}
    <p class="admin-muted">Η φωτογραφία είναι ιδιωτική και ορατή μόνο σε εξουσιοδοτημένους διαχειριστές του Academy.</p>
    {#key selectedFile??revision}
      <ImageFilePicker kind="portrait" label="Επιλογή φωτογραφίας προπονητή"
        acceptedTypes={['image/jpeg','image/png','image/gif','image/webp']} maxBytes={5*1024*1024}
        disabled={busy||loading||!!selectedFile||revision===null} uploadDetails="JPEG, PNG, GIF ή WebP · έως 5 MiB. Προτιμήστε κατακόρυφο πορτρέτο 800 × 1000 px."
        onConfirm={file=>{if(!selectedFile)void upload(file);}}/>
    {/key}
    {#if selectedFile&&!busy}
      <button type="button" class="admin-secondary" disabled={loading} onclick={()=>void upload(selectedFile!)}>Επανάληψη μεταφόρτωσης</button>
      <button type="button" class="admin-secondary" disabled={loading} onclick={()=>{selectedFile=null;problem='';}}>Ακύρωση επιλογής</button>
    {/if}
    {#if photoUrl}
      <button type="button" class="admin-secondary" disabled={busy||loading||!!selectedFile} onclick={()=>void remove()}>Αφαίρεση φωτογραφίας</button>
    {/if}
    <button type="button" class="admin-secondary" disabled={busy||loading} onclick={()=>void load()}>Ανανέωση φωτογραφίας</button>
  {/if}
</section>
<style>
  .academy-coach-photo{display:grid;gap:8px;min-width:0}
  .academy-coach-photo p{margin:0}
  .academy-coach-photo img{width:88px;height:110px;object-fit:cover;border:1px solid var(--admin-line);border-radius:8px;background:var(--admin-surface-raised)}
  .photo-toggle{justify-self:start;min-height:40px}
  .academy-coach-photo>button{justify-self:start;max-width:100%;white-space:normal}
</style>
