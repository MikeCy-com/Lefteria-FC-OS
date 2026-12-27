<script lang="ts">
  import {onMount,untrack} from 'svelte';
  import {dayHref,dayKey,type DayItem} from '../fan-discovery.ts';
  import {fanCommunityHref,type FanSocialPost} from '../fan-social.ts';
  import type {FanReel} from '../fan-reels.ts';
  import type {MobileAuthController} from '../controller.ts';
  import MobileFanStoryTray from './MobileFanStoryTray.svelte';
  import MobileIcon from './MobileIcon.svelte';
  let {controller,viewer=false,pick=null,locked=false,onDisplay,onViewing}:{
    controller:MobileAuthController;viewer?:boolean;pick?:string|null;locked?:boolean;
    onViewing?:(active:boolean)=>void;
    onDisplay?:(item:DayItem|null,post?:FanSocialPost,reel?:FanReel)=>void;
  }=$props();

  let cards=$state<DayItem[]>([]),loading=$state(true),error=$state(''),failedAvatars=$state<string[]>([]);
  let selection=$state<string|null>(untrack(()=>pick));
  let request:AbortController|undefined,refreshTimer:ReturnType<typeof setTimeout>|undefined,expiryTimer:ReturnType<typeof setTimeout>|undefined;
  const index=$derived(cards.findIndex(item=>dayKey(item)===selection));
  const names={text:'Κείμενο',photo:'Φωτογραφία',video:'Βίντεο'};
  const time=new Intl.DateTimeFormat('el-CY',{hour:'2-digit',minute:'2-digit',timeZone:'Asia/Nicosia'});
  const name=(item:DayItem)=>item.organization_id==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC':
    item.organization_id==='lefteria_fc_academy'?'Ακαδημία':item.name?.trim()||'Φίλαθλος';
  const initials=(item:DayItem)=>name(item).split(/\s+/).slice(0,2).map(part=>part[0]).join('').toLocaleUpperCase('el-GR');
  const label=(item:DayItem)=>name(item)+' · '+names[item.format]+' · '+time.format(new Date(item.published_at));

  function scheduleExpiry(){
    clearTimeout(expiryTimer);
    const ends=Math.min(...cards.map(item=>item.deadline));
    if(!Number.isFinite(ends))return;
    expiryTimer=setTimeout(()=>{
      const now=performance.now();
      const expired=viewer&&cards.some(item=>dayKey(item)===selection&&item.deadline<=now);
      cards=cards.filter(item=>item.deadline>now);
      if(expired){onDisplay?.(null);error='Αυτή η στιγμή έληξε.';}
      scheduleExpiry();
    },Math.max(1,ends-performance.now()));
  }
  async function load(target=selection,background=false){
    request?.abort();clearTimeout(refreshTimer);
    const {signal}=request=new AbortController();
    if(!background){
      if(viewer)onDisplay?.(null);
      selection=target;error='';loading=true;
    }
    try{
      const data=await controller.getFanDay(signal);
      if(signal.aborted)return;
      cards=data;scheduleExpiry();
      if(!viewer){error='';return;}
      if(!selection&&data.length)selection=dayKey(data[0]);
      const item=data.find(row=>dayKey(row)===selection);
      if(!item){
        onDisplay?.(null);
        error=selection?'Αυτή η στιγμή έληξε ή δεν είναι πλέον διαθέσιμη.':'Δεν υπάρχουν ακόμη στιγμές στο τελευταίο 24ωρο.';
        return;
      }
      // Never replace a draft, an open discussion or an in-flight action during a background update.
      if(background&&locked)return;
      if(item.kind==='post'){
        const post=await controller.getFanSocialPost(item.id);
        if(signal.aborted||background&&locked)return;
        if(post.state!=='published'||post.audience==='private'||post.revision!==item.revision||!post.published_at||
          Date.parse(post.published_at)!==Date.parse(item.published_at)||item.deadline<=performance.now())throw Error();
        onDisplay?.(item,post);
      }else{
        const reel=await controller.getFanReel(item.id);
        if(signal.aborted||background&&locked)return;
        if(reel.organization_id!==item.organization_id||Date.parse(reel.published_at)!==Date.parse(item.published_at)
          ||item.deadline<=performance.now())throw Error();
        onDisplay?.(item,undefined,reel);
      }
      error='';
    }catch(cause){
      if(signal.aborted)return;
      const status=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;
      if(!viewer||status===401||status===403)cards=[];
      if(viewer)onDisplay?.(null);
      error=viewer?'Η στιγμή δεν είναι διαθέσιμη.':'Οι στιγμές του 24ώρου δεν φορτώθηκαν.';
    }finally{
      if(!signal.aborted){
        loading=false;
        refreshTimer=setTimeout(()=>void load(selection,true),viewer?30000:60000);
      }
    }
  }
  function stop(){
    request?.abort();clearTimeout(refreshTimer);clearTimeout(expiryTimer);
    cards=[];failedAvatars=[];error='';
  }
  onMount(()=>{
    function refresh(){
      stop();
      if(document.hidden){if(viewer)onDisplay?.(null);}
      else void load();
    }
    refresh();document.addEventListener('visibilitychange',refresh);
    return()=>{stop();document.removeEventListener('visibilitychange',refresh);};
  });
</script>

{#if viewer}
  <section class="day-view" aria-label="Στιγμές του τελευταίου 24ώρου" aria-busy={loading}>
    <div class="steps" aria-hidden="true">
      {#each cards as item,i (dayKey(item))}<span class:current={i===index}></span>{/each}
    </div>
    <div class="switch">
      <button type="button" disabled={loading||locked||index<=0} aria-label="Προηγούμενη στιγμή" onclick={()=>void load(dayKey(cards[index-1]))}><MobileIcon name="back" size={20}/></button>
      <span aria-live="polite">
        {#if loading}Φόρτωση…{:else if index>=0}{index+1} / {cards.length} · {time.format(new Date(cards[index].published_at))}{:else}24 ώρες{/if}
      </span>
      {#if index===cards.length-1&&index>=0}
        <a class="finish" href={fanCommunityHref()}>Στο Feed <MobileIcon name="arrow" size={17}/></a>
      {:else}
        <button type="button" disabled={loading||locked||index+1>=cards.length} aria-label="Επόμενη στιγμή"
          onclick={()=>void load(dayKey(cards[index+1]))}><MobileIcon name="arrow" size={20}/></button>
      {/if}
      <a href={fanCommunityHref()} aria-label="Κλείσιμο και επιστροφή στο Feed"><MobileIcon name="close" size={20}/></a>
    </div>
    {#if error}<div class="feedback" role="status">{error}<button type="button" disabled={loading||locked} onclick={()=>void load()}>Ανανέωση</button></div>{/if}
  </section>
{:else}
  <nav class="strip" aria-label="Ιστορίες και στιγμές του τελευταίου 24ώρου">
    <MobileFanStoryTray {controller} {onViewing}/>
    {#if cards.length}
    <a class="start" href={dayHref(cards[0])} aria-label="Άνοιξε τις στιγμές του τελευταίου 24ώρου"><strong>24<span>ω</span></strong><small>Στιγμές</small></a>
    {#each cards as item (dayKey(item))}
      <a href={dayHref(item)} aria-label={label(item)} title={label(item)}>
        <span class="ring">
          {#if item.kind==='reel'}<MobileIcon name="crest" size={30}/>
          {:else if item.avatar_url&&!failedAvatars.includes(item.avatar_url)}
            <img src={item.avatar_url} alt="" width="42" height="42" loading="lazy"
              onerror={()=>failedAvatars=[...failedAvatars,item.avatar_url??'']}/>
          {:else}{initials(item)}{/if}
          {#if item.format==='video'}<span class="video" aria-hidden="true">▶</span>{/if}
        </span>
        <small>{item.kind==='reel'&&item.organization_id==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ':name(item)}</small>
      </a>
    {/each}
    {/if}
  </nav>
  {#if error}<div class="feedback" role="status">{error}<button type="button" onclick={()=>void load()}>Ανανέωση</button></div>{/if}
{/if}

<style>
  .strip,.switch,.steps,.feedback{display:flex;align-items:center;gap:8px;min-width:0}
  .strip{overflow-x:auto;overscroll-behavior-x:contain;scrollbar-width:none;padding:2px 0 10px;scroll-snap-type:x proximity}
  .strip a,.switch a,.switch button,.feedback button{color:var(--lf-text);display:flex;align-items:center;justify-content:center;text-decoration:none;box-sizing:border-box;min-height:44px;min-width:44px;cursor:pointer;background:transparent;border:0}
  .strip a{flex:none;flex-direction:column;gap:5px;width:62px;scroll-snap-align:start}
  .strip small{display:block;width:100%;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;text-align:center;font-size:11px;font-weight:650;line-height:1.2}
  .ring,.start strong{position:relative;display:grid;place-items:center;box-sizing:border-box;width:46px;height:46px;border-radius:50%;border:2px solid var(--lf-accent);background:var(--lf-surface);font:800 19px/1 var(--lf-heading)}
  .ring img{object-fit:cover;border-radius:inherit;width:100%;height:100%;min-width:0;min-height:0;border:2px solid var(--lf-bg);box-sizing:border-box}
  .start strong{display:flex;justify-content:center;background:var(--lf-accent-wash);color:var(--lf-accent);font-size:23px}
  .start strong span{font-size:14px}
  .start small,.switch a,.feedback button{color:var(--lf-accent)}
  .video{position:absolute;inset:auto -3px -1px auto;display:grid;place-items:center;font-size:9px;line-height:1;background:var(--lf-accent);color:var(--lf-on-accent);width:16px;height:16px;border:2px solid var(--lf-bg);border-radius:50%}
  .steps{gap:4px}
  .steps span{flex:1;height:3px;border-radius:3px;background:var(--lf-line)}
  .steps .current{background:var(--lf-accent)}
  .switch{justify-content:space-between;font-size:13px;font-weight:700;font-variant-numeric:tabular-nums;gap:4px}
  .switch span{flex:1;text-align:center}
  .switch .finish{gap:4px}
  .switch button:disabled{opacity:.35;cursor:default}
  .feedback{justify-content:space-between;color:var(--lf-muted);font-size:13px}
  .feedback button{font:inherit;font-weight:700;min-width:88px}
  .strip a:focus-visible{outline:2px solid var(--lf-accent);outline-offset:-2px;border-radius:var(--lf-radius)}
  @media(max-height:700px){.strip a{width:54px}.ring,.start strong{width:38px;height:38px;font-size:16px}.strip{padding-bottom:6px;gap:6px}.strip small{font-size:10px}}
</style>
