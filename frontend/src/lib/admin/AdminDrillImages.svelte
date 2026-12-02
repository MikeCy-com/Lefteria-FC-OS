<script lang="ts">
  import {onDestroy} from 'svelte';
  import {drillImagePath,validDrillImageFile,validDrillImagePage,validDrillImageUpload} from './drill-images.ts';
  let {drillId,version,canUpload=false,onAuthorityChanged}:{drillId:string;version:number;canUpload?:boolean;onAuthorityChanged:()=>void}=$props();
  let images=$state<string[]>([]),next=$state<number|null>(null),offset=$state(0),loaded=$state(false),busy=$state(false);
  let error=$state(''),notice=$state(''),open=$state(false);
  let controller:AbortController|null=null;
  onDestroy(()=>controller?.abort());
  function responseError(response:Response):never {
    if(response.status===401||response.status===403){images=[];loaded=false;next=null;onAuthorityChanged();throw Error('Η πρόσβαση ή η έκδοση άλλαξε.');}
    if(response.status===409){images=[];loaded=false;next=null;throw Error('Η έκδοση άλλαξε. Ανοίξτε ξανά την άσκηση.');}
    if(response.status===413)throw Error('Η εικόνα υπερβαίνει τα 5 MB.');
    if(response.status===422)throw Error('Μη έγκυρη εικόνα. Επιλέξτε JPEG, PNG ή WebP.');
    throw Error('Οι εικόνες δεν είναι διαθέσιμες.');
  }
  async function loadPage(at:number,signal:AbortSignal){
    const response=await fetch(drillImagePath(drillId,version)+'?offset='+at,{credentials:'same-origin',cache:'no-store',signal});
    if(signal.aborted)return;
    if(!response.ok)responseError(response);
    const value:unknown=await response.json();
    if(signal.aborted)return;
    if(!validDrillImagePage(value,drillId,version,at))throw Error('Μη επαληθευμένη λίστα εικόνων.');
    images=value.images.map(x=>x.image_id);next=value.next_offset;offset=at;loaded=true;
  }
  async function load(at=0){
    if(busy)return;
    const c=new AbortController();controller=c;busy=true;error='';notice='';images=[];loaded=false;next=null;
    try{await loadPage(at,c.signal);}
    catch(e){if(!c.signal.aborted)error=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
    finally{if(!c.signal.aborted)busy=false;}
  }
  async function upload(event:Event){
    const input=event.currentTarget as HTMLInputElement,file=input.files?.[0];input.value='';
    if(!file||!canUpload||busy)return;
    if(!validDrillImageFile(file)){error='Επιλέξτε JPEG, PNG ή WebP έως 5 MB.';return;}
    const c=new AbortController();controller=c;busy=true;error='';notice='';
    try{
      const data=new FormData();data.append('file',file);
      const response=await fetch(drillImagePath(drillId,version),{method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'X-Lefteria-Admin':'1'},body:data,signal:c.signal});
      if(c.signal.aborted)return;
      if(!response.ok)responseError(response);
      const result:unknown=await response.json();
      if(c.signal.aborted)return;
      if(!validDrillImageUpload(result,drillId,version))throw Error('Η μεταφόρτωση δεν επαληθεύτηκε.');
      notice='Η εικόνα αποθηκεύτηκε στην έκδοση '+version+'.';
      open=true;images=[];loaded=false;next=null;await loadPage(0,c.signal);
    }catch(e){if(!c.signal.aborted)error=e instanceof Error?e.message:'Η μεταφόρτωση δεν επιβεβαιώθηκε.';}
    finally{if(!c.signal.aborted)busy=false;}
  }
  function toggle(){if(open){open=false;controller?.abort();busy=false;images=[];loaded=false;next=null;notice='';error='';}else{open=true;void load();}}
</script>
<section class="private-images" data-testid="private-drill-images">
  <div class="image-toolbar">
    <strong>Ιδιωτικές εικόνες · έκδοση {version}</strong>
    <button type="button" class="admin-secondary" aria-expanded={open} disabled={busy} onclick={toggle}>{open?'Απόκρυψη':'Προβολή εικόνων'}</button>
  </div>
  {#if canUpload}
    <p class="admin-muted">Οι εικόνες συνδέονται με την αποθηκευμένη έκδοση. Μετά από αλλαγή ή έγκριση της άσκησης, μεταφορτώστε τις εικόνες στη νέα έκδοση.</p>
    <label class="upload-label">Μεταφόρτωση εικόνας (έως 5 MB)
      <input type="file" accept="image/jpeg,image/png,image/webp" disabled={busy} onchange={upload}/>
    </label>
  {/if}
  {#if busy}<p role="status">Παρακαλώ περιμένετε…</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if open}
    {#if loaded}
      {#if images.length}
        <div class="images">
          {#each images as id (id)}
            <figure><img src={drillImagePath(drillId,version,id)} alt="Διάγραμμα άσκησης" loading="lazy" decoding="async" referrerpolicy="no-referrer"/></figure>
          {/each}
        </div>
      {:else}<p class="admin-muted">Δεν υπάρχουν εικόνες σε αυτή την έκδοση.</p>{/if}
      <div class="image-toolbar">
        <button type="button" disabled={busy||offset===0} onclick={()=>void load(Math.max(0,offset-20))}>Προηγούμενη</button>
        <button type="button" disabled={busy||next===null} onclick={()=>{if(next!==null)void load(next);}}>Επόμενη</button>
      </div>
    {/if}
    <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void load()}>Ανανέωση εικόνων</button>
  {/if}
</section>
<style>
  .private-images{display:grid;gap:10px;border:1px solid var(--admin-ui-line);padding:12px;border-radius:8px;min-width:0;margin:10px 0}
  .image-toolbar{display:flex;justify-content:space-between;align-items:center;gap:8px;flex-wrap:wrap}
  .upload-label{display:grid;gap:6px;min-width:0}
  input{width:100%;max-width:100%}
  .images{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,160px),1fr));gap:10px}
  figure{margin:0;min-width:0}
  img{display:block;width:100%;max-height:300px;object-fit:contain;background:#fff;border-radius:6px}
</style>
