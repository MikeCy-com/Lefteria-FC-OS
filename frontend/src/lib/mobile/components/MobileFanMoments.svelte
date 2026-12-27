<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanSocialPost} from '../fan-social.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller}:{controller:MobileAuthController}=$props();
  const mine='/app?tab=home&channel=community&view=mine';
  const labels={published:'Δημοσιευμένη',draft:'Πρόχειρο',pending:'Σε έλεγχο',checking:'Σε έλεγχο',rejected:'Για διόρθωση'};
  let items=$state<FanSocialPost[]>([]), thumbs=$state<Record<string,string>>({});
  let loading=$state(true),failed=$state(false);
  let request:AbortController|undefined;
  function clear(){
    request?.abort();
    for(const src of Object.values(thumbs)) URL.revokeObjectURL(src);
    thumbs={};items=[];
  }
  async function load(){
    clear();failed=false;loading=true;
    const {signal}=request=new AbortController();
    try{
      const page=await controller.getFanSocialFeed('mine',0,null);
      if(signal.aborted)return;
      items=page.items.filter(item=>item.own).slice(0,6);
      loading=false;
      for(const post of items){
        if(signal.aborted)return;
        try{
          const media=post.video?.state==='ready'
            ? await controller.getFanSocialVideo(post.id,post.video.id,true,signal)
            : post.images.length?await controller.getFanSocialImage(post.id,post.images[0],signal):null;
          if(media&&!signal.aborted)thumbs[post.id]=URL.createObjectURL(media);
        }catch{
          // The text link still goes through the authorized single-post lookup.
        }
      }
    }catch{if(!signal.aborted){failed=true;loading=false;}}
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
    <a class="create" href={mine+'&write=1'}><MobileIcon name="plus" size={18}/>Νέα στιγμή</a>
  </header>
  {#if loading}<p role="status">Φόρτωση στιγμών…</p>
  {:else if failed}<p role="status">Οι στιγμές σου δεν φορτώθηκαν.</p><button onclick={()=>void load()}>Δοκίμασε ξανά</button>
  {:else if items.length}
    <div class="tiles">
      {#each items as item (item.id)}
        <a href={mine+'&post='+item.id} aria-label={labels[item.state]+' · '+(item.body||new Date(item.created_at).toLocaleDateString('el-CY'))}>
          {#if thumbs[item.id]}<img src={thumbs[item.id]} alt=""/>{:else}<span>{item.body||'Προβολή'}</span>{/if}
          <small><MobileIcon name={item.video?'film':item.images.length?'grid':'messages'} size={16}/>{labels[item.state]}</small>
        </a>
      {/each}
    </div>
  {:else}<p>Μοιράσου την πρώτη σου στιγμή ή κράτησέ τη ως πρόχειρο.</p>{/if}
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
  img,small{position:absolute;inset:0;width:100%;height:100%;object-fit:cover}
  small{inset:auto 0 0;height:auto;padding:6px;box-sizing:border-box;font-size:11px;background:color-mix(in srgb,var(--lf-bg) 85%,transparent);gap:4px}
  span{display:-webkit-box;-webkit-line-clamp:3;line-clamp:3;-webkit-box-orient:vertical;overflow:hidden;margin:6px 6px 32px;overflow-wrap:anywhere;font:600 16px/1.1 var(--lf-heading)}
  p{color:var(--lf-muted)}
  @media(min-width:850px){.tiles{grid-template-columns:repeat(6,minmax(0,1fr))}}
</style>
