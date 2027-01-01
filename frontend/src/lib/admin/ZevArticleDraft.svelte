<script lang="ts">
  import {onDestroy} from 'svelte';
  import {AccessChanged} from './assistant-knowledge.ts';
  import type {AdminAuthController} from './controller.ts';
  import {saveNewsArticle,type NewsOwner,type ArticleSource} from './zev-news.ts';

  let {auth,item,disabled}:{auth:AdminAuthController;item:ArticleSource;disabled:boolean}=$props();
  let owner=$state<NewsOwner|''>(''),busy=$state(false),message=$state(''),saved=$state(false);
  const controller=new AbortController();
  onDestroy(()=>controller.abort());
  async function save(){
    if(!owner||busy||saved||disabled||document.hidden)return;
    const generation=auth.captureSessionGeneration();
    const current=()=>!controller.signal.aborted&&auth.isSessionCurrent(generation)&&!document.hidden;
    busy=true;
    try{
      const result=await saveNewsArticle(item,owner,controller.signal,current);
      if(!current())return;
      message=result==='created'?'Το άρθρο αποθηκεύτηκε ως ιδιωτικό πρόχειρο.':'Το ίδιο πρόχειρο υπάρχει ήδη.';
      saved=true;
    }catch(error){
      if(!current())return;
      if(error instanceof AccessChanged){void auth.bootstrap();return;}
      message='Η αποθήκευση δεν επιβεβαιώθηκε. Έλεγξε τα πρόχειρα πριν δοκιμάσεις ξανά.';
    }finally{busy=false;}
  }
</script>

<details data-testid="zev-article">
  <summary>Πρόχειρο άρθρο για την ιστοσελίδα</summary>
  <p>Έλεγξε το κείμενο και τις πηγές. Θα αντιγραφούν μόνο ο τίτλος και το κείμενο. Το άρθρο θα παραμείνει ιδιωτικό.</p>
  <label>Ιστότοπος
    <select bind:value={owner} disabled={busy||saved} onchange={()=>message=''}>
      <option value="">Επίλεξε ομάδα</option>
      <option value="lefteria_fc">Πρώτη ομάδα</option>
      <option value="lefteria_fc_academy">Ακαδημία</option>
    </select>
  </label>
  {#if saved}
    <a href={'/admin/news?organization_id='+owner}>Έλεγχος στα άρθρα</a>
  {:else}
    <button class="admin-secondary" type="button" disabled={disabled||busy||!owner} onclick={()=>void save()}>
      {busy?'Αποθήκευση…':'Αποθήκευση ιδιωτικού άρθρου'}
    </button>
  {/if}
  {#if message}<p role="status">{message}</p>{/if}
</details>

<style>
  details{margin-block:12px;line-height:1.55}
  summary{cursor:pointer;font-weight:650;padding-block:10px}
  label{display:flex;align-items:center;gap:12px;flex-wrap:wrap;margin-bottom:12px}
  select{max-width:100%;min-height:44px;background:var(--admin-ink);color:inherit;border:1px solid var(--admin-line);padding:8px}
  a{color:inherit;text-underline-offset:3px}
</style>
