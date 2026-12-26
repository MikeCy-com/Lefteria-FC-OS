<script lang="ts">
  import {onDestroy} from 'svelte';
  import ImageResolutionHint from './ImageResolutionHint.svelte';
  import {type ImageRecommendation} from './image-recommendations.ts';
  import {validateImageSelection} from './image-file-selection.ts';

  let {kind,label,acceptedTypes,maxBytes,disabled=false,uploadDetails,onConfirm}:{
    kind:ImageRecommendation;label:string;acceptedTypes:readonly string[];maxBytes:number;
    disabled?:boolean;uploadDetails?:string;onConfirm:(file:File)=>void
  }=$props();
  const controlId=$props.id();
  let input:HTMLInputElement;
  let selected=$state<File|null>(null);
  let previewUrl=$state<string|null>(null);
  let dimensions=$state<{width:number;height:number}|null>(null);
  let problem=$state('');
  const errors={
    count:'Επιλέξτε μία εικόνα κάθε φορά.',
    type:'Επιλέξτε έναν από τους υποστηριζόμενους τύπους εικόνας.',
    size:'Το αρχείο είναι κενό ή υπερβαίνει το επιτρεπόμενο μέγεθος.'
  };

  function clear(){
    if(previewUrl)URL.revokeObjectURL(previewUrl);
    selected=null;previewUrl=null;dimensions=null;problem='';
  }
  onDestroy(()=>{if(previewUrl)URL.revokeObjectURL(previewUrl);});

  function choose(files:FileList){
    if(disabled||files.length===0)return;
    clear();
    const failure=validateImageSelection(files,acceptedTypes,maxBytes);
    if(failure){problem=errors[failure];return;}
    const file=files[0];
    try{
      previewUrl=URL.createObjectURL(file);
      selected=file;
    }catch{
      clear();problem='Δεν ήταν δυνατή η τοπική προεπισκόπηση.';
    }
  }
  function change(event:Event){
    const target=event.currentTarget as HTMLInputElement;
    if(target.files)choose(target.files);
    target.value='';
  }
  function dragover(event:DragEvent){
    if(event.dataTransfer?.types.includes('Files')){
      event.preventDefault();
      event.dataTransfer.dropEffect=disabled?'none':'copy';
    }
  }
  function drop(event:DragEvent){
    if(!event.dataTransfer?.types.includes('Files'))return;
    event.preventDefault();
    if(!disabled)choose(event.dataTransfer.files);
  }
  function loaded(event:Event){
    const image=event.currentTarget as HTMLImageElement;
    if(image.src!==previewUrl)return;
    dimensions={width:image.naturalWidth,height:image.naturalHeight};
  }
  function failed(event:Event){
    if((event.currentTarget as HTMLImageElement).src!==previewUrl)return;
    clear();problem='Η εικόνα δεν ανοίγει. Δοκιμάστε άλλη φωτογραφία.';
  }
  function confirm(){
    const file=selected;
    if(disabled||!file||!dimensions||!dimensions.width||!dimensions.height)return;
    clear();onConfirm(file);
  }
</script>

<div class="image-file-picker" role="group" aria-label={label} data-testid="image-file-picker"
  ondragover={dragover} ondrop={drop}>
  <label for={controlId}>{label}</label>
  <input id={controlId} bind:this={input} type="file" accept={acceptedTypes.join(',')}
    {disabled} onchange={change} aria-describedby={controlId+'-hint'}/>
  <ImageResolutionHint {kind} {uploadDetails} id={controlId+'-hint'}/>
  <small class="drop-hint">Επιλέξτε αρχείο ή σύρετε μία εικόνα εδώ.</small>
  {#if problem}<p class="image-error" role="alert">{problem}</p>{/if}
  {#if selected && previewUrl}
    {#key previewUrl}
      <figure>
        <img src={previewUrl} alt="Τοπική προεπισκόπηση επιλεγμένης εικόνας" onload={loaded} onerror={failed}/>
        <figcaption>{selected.name} · {(selected.size/1024/1024).toFixed(2)} MiB
          {#if dimensions} · {dimensions.width} × {dimensions.height} px{/if}
        </figcaption>
      </figure>
    {/key}
    <p class="drop-hint" role="status">{dimensions?'Η εικόνα δεν έχει μεταφορτωθεί ακόμη.':'Φόρτωση τοπικής προεπισκόπησης…'}</p>
    <div class="picker-actions">
      <button class="admin-primary" type="button" disabled={disabled||!dimensions} onclick={confirm}>Μεταφόρτωση εικόνας</button>
      <button class="admin-secondary" type="button" disabled={disabled} onclick={()=>{clear();input?.focus();}}>Ακύρωση επιλογής</button>
    </div>
  {/if}
</div>

<style>
  .image-file-picker{display:grid;gap:8px;min-width:0;padding:12px;border:1px dashed var(--lf-line,var(--admin-line));border-radius:var(--lf-radius,6px)}
  .image-file-picker label{font-weight:700;color:var(--lf-text,var(--admin-text,currentColor))}
  .image-file-picker input{min-height:44px;width:100%;min-width:0;font:inherit}
  .drop-hint,figcaption{font-size:.8125rem;line-height:1.5;color:var(--lf-muted,var(--admin-muted,currentColor));overflow-wrap:anywhere;margin:0}
  .image-error{font-size:.875rem;line-height:1.5;margin:0}
  figure{margin:0;display:grid;gap:8px;min-width:0}
  figure img{display:block;width:100%;max-height:300px;object-fit:contain;background:var(--lf-bg,var(--admin-surface));border-radius:var(--lf-radius,6px)}
  .picker-actions{display:flex;flex-wrap:wrap;gap:8px}
  .picker-actions button{min-height:44px;max-width:100%;white-space:normal}
</style>
