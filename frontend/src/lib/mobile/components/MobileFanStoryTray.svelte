<script lang="ts">
  import {onMount} from 'svelte';
  import {createStoryHref,type StoryItem} from '../fan-stories.ts';
  import type {MobileAuthController} from '../controller.ts';
  import MobileIcon from './MobileIcon.svelte';
  import MobileFanStoryViewer from './MobileFanStoryViewer.svelte';
  let {controller,onViewing}:{controller:MobileAuthController;onViewing?:(active:boolean)=>void}=$props();
  let items=$state<StoryItem[]>([]),next=$state<number|null>(null),loading=$state(true),failed=$state(false);
  let selected=$state<StoryItem|null>(null),fallback=$state<string[]>([]);
  let request:AbortController|undefined,expire:ReturnType<typeof setTimeout>|undefined;
  const groups=$derived.by(()=>{
    const groups=new Map<string,StoryItem[]>();
    for(const item of items){
      const existing=groups.get(item.member_id);
      if(existing)existing.push(item);else groups.set(item.member_id,[item]);
    }
    return [...groups.values()];
  });
  const position=$derived(items.findIndex(row=>row.id===selected?.id));
  function choose(item:StoryItem|null){
    selected=item;onViewing?.(!!item);
  }
  function schedule(){
    clearTimeout(expire);
    const deadline=Math.min(...items.map(row=>row.deadline));
    if(Number.isFinite(deadline))expire=setTimeout(()=>{
      const now=performance.now();
      items=items.filter(item=>item.deadline>now);
      if(selected&&selected.deadline<=now)choose(null);
      schedule();
    },Math.max(1,deadline-performance.now()));
  }
  async function load(offset=0){
    request?.abort();
    const {signal}=request=new AbortController();
    loading=true;failed=false;
    try{
      const data=await controller.getFanStories(offset,signal);
      if(signal.aborted)return;
      const previous=offset?items:[];
      const used=new Set(previous.map(item=>item.id));
      items=[...previous,...data.items.filter(row=>!used.has(row.id))];
      next=data.next;schedule();
    }catch{if(!signal.aborted){failed=true;items=[];next=null;}}
    finally{if(!signal.aborted)loading=false;}
  }
  function close(){choose(null);void load();}
  onMount(()=>{
    function refresh(){
      request?.abort();clearTimeout(expire);items=[];next=null;fallback=[];choose(null);
      if(!document.hidden)void load();
    }
    refresh();
    const timer=setInterval(()=>{if(!document.hidden&&!selected&&!loading)void load();},60000);
    document.addEventListener('visibilitychange',refresh);
    return()=>{
      request?.abort();clearInterval(timer);clearTimeout(expire);
      document.removeEventListener('visibilitychange',refresh);onViewing?.(false);
    };
  });
</script>

<a class="story create" href={createStoryHref} aria-label="Δημιούργησε ιστορία 24 ωρών">
  <span class="ring"><MobileIcon name="plus" size={23}/></span><small>Ιστορία</small>
</a>
{#each groups as group (group[0].member_id)}
  {@const item=group[0]}
  <button type="button" class="story" aria-label={(item.own?'Η ιστορία μου':'Ιστορίες · '+item.name)+' · '+group.length}
    onclick={()=>choose(item)}>
    <span class="ring">
      {#if item.avatar_url&&!fallback.includes(item.member_id)}
        <img src={item.avatar_url} alt="" width="42" height="42" loading="lazy"
          onerror={()=>fallback=[...fallback,item.member_id]}/>
      {:else}{item.name.trim().charAt(0)}{/if}
      {#if group.length>1}<b>{group.length}</b>{/if}
    </span>
    <small>{item.own?'Εγώ':item.name}</small>
  </button>
{/each}
{#if failed}
  <button class="story" onclick={()=>void load()} aria-label="Οι ιστορίες δεν φορτώθηκαν. Δοκίμασε ξανά.">
    <span class="ring"><MobileIcon name="refresh" size={18}/></span><small>Ανανέωση</small>
  </button>
{:else if next!==null}
  <button class="story" disabled={loading} onclick={()=>void load(next??0)} aria-label="Περισσότερες ιστορίες">
    <span class="ring"><MobileIcon name="arrow" size={18}/></span><small>{loading?'Φόρτωση…':'Κι άλλες'}</small>
  </button>
{/if}
{#if selected}
  {#key selected.id+':'+selected.revision}
    <MobileFanStoryViewer {controller} selection={{kind:'story',item:selected}} index={position} total={items.length}
      onStep={by=>{const target=items[position+by];if(target)choose(target);}} onClose={close}/>
  {/key}
{/if}
<style>
  .story{scroll-snap-align:start;display:flex;flex-direction:column;align-items:center;justify-content:center;flex:none;width:62px;min-height:44px;background:transparent;border:0;padding:0;gap:5px;color:var(--lf-text);font:inherit;text-decoration:none;cursor:pointer}
  .story:focus-visible{outline:2px solid var(--lf-accent);outline-offset:-2px;border-radius:var(--lf-radius)}
  .ring{position:relative;display:grid;place-items:center;box-sizing:border-box;width:46px;height:46px;border-radius:50%;border:2px solid var(--lf-accent);background:var(--lf-surface);font:800 19px/1 var(--lf-heading)}
  .create .ring{color:var(--lf-on-accent);background:var(--lf-accent)}
  .ring img{object-fit:cover;border-radius:inherit;width:100%;height:100%;min-width:0;min-height:0;border:2px solid var(--lf-bg);box-sizing:border-box}
  small{width:100%;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;font-size:11px;line-height:1.2;font-weight:650;text-align:center}
  b{position:absolute;inset:auto -4px -2px auto;border:2px solid var(--lf-bg);border-radius:16px;min-width:16px;font:700 11px/16px var(--lf-heading);background:var(--lf-accent);color:var(--lf-on-accent)}
  @media(max-height:700px){.story{width:54px}.ring{width:38px;height:38px;font-size:16px}.story small{font-size:10px}}
</style>
