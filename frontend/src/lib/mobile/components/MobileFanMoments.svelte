<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {createStoryHref} from '../fan-stories.ts';
  import type {FanSocialPost} from '../fan-social.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller}:{controller:MobileAuthController}=$props();
  const mine='/app?tab=home&channel=community&view=mine';
  const labels={published:'Δημοσιευμένη',draft:'Πρόχειρο',pending:'Σε έλεγχο',checking:'Σε έλεγχο',rejected:'Για διόρθωση'};
  const tabs=[['all','Όλα'],['stories','Ιστορίες'],['video','Βίντεο'],['photo','Φωτογραφίες'],['published','Δημοσιευμένα'],['draft','Πρόχειρα'],['review','Σε έλεγχο']] as const;
  type Tab=typeof tabs[number][0];
  let tab=$state<Tab>('all'),limit=$state(9);
  let items=$state<FanSocialPost[]>([]),next=$state<number|null>(null);
  let loading=$state(true),failed=$state(false),loadingMore=$state(false);
  let request:AbortController|undefined;
  const filtered=$derived(items.filter(item=>tab==='all'||(tab==='stories'?item.is_story:tab==='video'?!!item.video:tab==='photo'?item.images.length>0:
    tab==='review'?item.state==='checking'||item.state==='pending'||item.state==='rejected':item.state===tab&&!(tab==='published'&&item.is_story&&!item.story_active))));
  function clear(){
    request?.abort();
    items=[];next=null;limit=9;loadingMore=false;
  }
  async function load(append=false){
    if(append&&(loadingMore||loading||next===null))return;
    if(!append){clear();loading=true;}else loadingMore=true;
    failed=false;
    const {signal}=request=new AbortController();
    try{
      const page=await controller.getFanSocialFeed('mine',append?next??0:0,null);
      if(signal.aborted)return;
      const seen=new Set(items.map(item=>item.id));
      items=[...items,...page.items.filter(item=>item.own&&!seen.has(item.id))];
      next=page.next_offset;
      if(append)limit+=9;
    }catch{if(!signal.aborted)failed=true;}
    finally{if(!signal.aborted){loading=false;loadingMore=false;}}
  }
  function more(){
    if(filtered.length>limit)limit+=9;
    else void load(true);
  }
  function thumbnail(node:HTMLElement,post:FanSocialPost){
    const abort=new AbortController();
    let url='';
    const observer=new IntersectionObserver(entries=>{
      if(!entries.some(entry=>entry.isIntersecting))return;
      observer.disconnect();
      void (async()=>{
        try{
          const media=post.video?.state==='ready'
            ?await controller.getFanSocialVideo(post.id,post.video.id,true,abort.signal)
            :post.images.length?await controller.getFanSocialImage(post.id,post.images[0],abort.signal):null;
          if(!media||abort.signal.aborted)return;
          url=URL.createObjectURL(media);
          const image=new Image();
          image.alt='';
          image.onload=()=>{if(!abort.signal.aborted)node.replaceChildren(image);};
          image.src=url;
        }catch{/* Leave the text link available for a fresh authorized read. */}
      })();
    },{rootMargin:'120px'});
    observer.observe(node);
    return {destroy(){observer.disconnect();abort.abort();if(url)URL.revokeObjectURL(url);}};
  }
  onMount(()=>{
    const refresh=()=>{if(document.hidden)clear();else void load();};
    refresh();
    document.addEventListener('visibilitychange',refresh);
    return()=>{document.removeEventListener('visibilitychange',refresh);clear();};
  });
</script>
<section aria-label="Πρόσφατες στιγμές" aria-busy={loading}>
  <header><a href={mine}>Οι στιγμές μου <MobileIcon name="arrow" size={18}/></a>
    <a class="create" href={createStoryHref}><MobileIcon name="clock" size={18}/>Ιστορία</a>
    <a class="create" href={mine+'&write=1'}><MobileIcon name="plus" size={18}/>Νέα στιγμή</a>
  </header>
  {#if loading}<p role="status">Φόρτωση στιγμών…</p>
  {:else if items.length}
    <nav aria-label="Φιλτράρισμα στιγμών">
      {#each tabs as [key,title]}
        <button type="button" aria-pressed={tab===key} onclick={()=>{tab=key;limit=9;}}>{title}</button>
      {/each}
    </nav>
    <div class="tiles">
      {#each filtered.slice(0,limit) as item (item.id+':'+item.revision)}
        {@const draft=item.state==='draft'||item.state==='rejected'}
        <a href={mine+'&post='+item.id+(draft?'&write=1':'')} aria-label={(item.is_story?'Ιστορία · '+(item.state==='published'&&!item.story_active?'Ιδιωτικό αρχείο':labels[item.state]):labels[item.state])+' · '+(item.body||new Date(item.created_at).toLocaleDateString('el-CY'))}>
          <div class="art" use:thumbnail={item}><span>{item.body||'Προβολή'}</span></div>
          <b><MobileIcon name={item.video?'film':item.images.length?'grid':'messages'} size={16}/>
            {#if item.images.length>1}{item.images.length}{/if}</b>
          <small>{#if item.is_story}Ιστορία · {item.state==='published'?(item.story_active?'Ενεργή':'Αρχείο'):labels[item.state]}
            {:else if item.state==='published'&&item.audience!=='private'}♡ {item.likes_count} · {item.comments_count} σχόλια
            {:else if item.state==='published'}Μόνο εγώ
            {:else}{labels[item.state]}{draft?' ↗':''}{/if}
          </small>
        </a>
      {:else}
        <p>{next!==null?'Δεν βρέθηκαν τέτοιες στιγμές σε αυτή τη σελίδα.':'Δεν υπάρχουν ακόμη στιγμές εδώ.'}</p>
      {/each}
    </div>
    {#if !failed&&(filtered.length>limit||next!==null)}
      <button type="button" class="more" disabled={loadingMore} onclick={more}>{loadingMore?'Φόρτωση…':'Περισσότερες στιγμές'}</button>
    {/if}
  {:else if !failed}<p>Μοιράσου την πρώτη σου στιγμή ή κράτησέ τη ως πρόχειρο.</p>{/if}
  {#if failed}<p role="status">Οι στιγμές σου δεν φορτώθηκαν.</p><button class="more" onclick={()=>void load(items.length>0)}>Δοκίμασε ξανά</button>{/if}
</section>
<style>
  section{border-top:1px solid var(--lf-line);padding-top:12px}
  header,header a,small{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
  header{justify-content:space-between;margin-bottom:12px}
  a{color:inherit;text-decoration:none}
  header a,button{min-height:44px;font:700 18px/1.1 var(--lf-heading)}
  header .create{color:var(--lf-on-accent);background:var(--lf-accent);padding:0 12px;border-radius:var(--lf-radius)}
  .tiles{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:4px}
  .tiles a{aspect-ratio:4/5;position:relative;display:grid;align-content:center;overflow:hidden;background:linear-gradient(145deg,var(--lf-accent-wash),var(--lf-bg))}
  nav{display:flex;gap:14px;overflow-x:auto;border-bottom:1px solid var(--lf-line);margin-bottom:10px;scrollbar-width:thin}
  nav button,.more{border:0;border-bottom:3px solid transparent;background:none;color:var(--lf-muted);white-space:nowrap;cursor:pointer;padding:0 2px}
  nav button[aria-pressed=true]{color:var(--lf-accent);border-color:currentColor}
  .more{width:100%;margin-top:8px;color:var(--lf-accent);background:var(--lf-accent-wash)}
  .tiles p{grid-column:1/-1}
  .tiles a:focus-visible,button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:-2px}
  .art{position:absolute;inset:0;display:grid;place-items:center}
  b{position:absolute;top:6px;right:6px;border-radius:var(--lf-radius);padding:4px;display:flex;gap:4px;background:color-mix(in srgb,var(--lf-bg) 80%,transparent);font-size:12px}
  .art :global(img),small{position:absolute;inset:0;width:100%;height:100%;object-fit:cover}
  small{inset:auto 0 0;height:auto;padding:6px;box-sizing:border-box;font-size:11px;background:color-mix(in srgb,var(--lf-bg) 85%,transparent);gap:4px}
  span{display:-webkit-box;-webkit-line-clamp:3;line-clamp:3;-webkit-box-orient:vertical;overflow:hidden;margin:30px 6px 32px;overflow-wrap:anywhere;font:600 16px/1.1 var(--lf-heading)}
  p{color:var(--lf-muted)}
  @media(min-width:850px){.tiles{grid-template-columns:repeat(6,minmax(0,1fr))}}
  header{flex-wrap:wrap}
</style>
