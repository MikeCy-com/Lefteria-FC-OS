<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {reelEmbedUrl,type FanReel} from '../fan-reels.ts';
  import MobileReelVideo from './MobileReelVideo.svelte';
  import MobileReelComments from './MobileReelComments.svelte';
  let {controller}:{controller:MobileAuthController}=$props();
  let slides=$state<HTMLDivElement>(), rows=$state<FanReel[]>([]), active=$state(0), next=$state<number|null>(null);
  let comments=$state<string|null>(null), loading=$state(false), liking=$state<string|null>(null), error=$state('');
  let reduced=$state(true), playingProvider=$state<string|null>(null);
  const labels={youtube:'YouTube',tiktok:'TikTok',instagram:'Instagram',facebook:'Facebook',direct:'Λευτεριά FC'};
  async function load(offset=0,advance=false) {
    if(loading)return;
    loading=true;error='';
    try {
      const data=await controller.getFanReels(offset);
      const merged=new Map((offset?rows:[]).map(row=>[row.id,row]));
      for(const row of data.items)merged.set(row.id,row);
      rows=[...merged.values()];next=data.next_offset;
      if(offset===0)active=0;
      if(advance && data.items.length) {await tick();move(rows.findIndex(row=>row.id===data.items[0].id));}
    }catch{error='Τα βίντεο δεν είναι διαθέσιμα αυτή τη στιγμή.';}finally{loading=false;}
  }
  function move(index:number) {
    if(index<0)return;
    if(index>=rows.length){if(next!==null)void load(next,true);return;}
    slides?.children[index]?.scrollIntoView({block:'nearest',behavior:reduced?'instant':'smooth'});
  }
  function syncPosition() {
    if(slides?.clientHeight){
      const index=Math.min(rows.length-1,Math.max(0,Math.round(slides.scrollTop/slides.clientHeight)));
      if(index!==active){playingProvider=null;active=index;}
    }
    if(active===rows.length-1&&next!==null&&!loading)void load(next);
  }
  function key(event:KeyboardEvent) {
    if(comments||!(event.target instanceof Element)||!event.target.closest('[data-testid="fan-reels"]')||event.target instanceof HTMLVideoElement)return;
    if(event.key==='ArrowDown'||event.key==='ArrowUp'){event.preventDefault();move(active+(event.key==='ArrowDown'?1:-1));}
  }
  function withdrawn(){playingProvider=null;comments=null;rows=[];next=null;void load();}
  async function like(row:FanReel) {
    if(liking)return;liking=row.id;error='';
    try {const result=await controller.setReelLike(row.id,!row.liked);rows=rows.map(item=>item.id===row.id?{...item,...result}:item);}
    catch(cause){if(cause&&typeof cause==='object'&&'status'in cause&&cause.status===404)withdrawn();
      else error='Το «μου αρέσει» δεν επιβεβαιώθηκε.';}
    finally{liking=null;}
  }
  async function refreshVisible() {
    const id=comments;
    if(!id)return;
    let offset=0;
    for(let page=0;page<rows.length+1;page++){
      const result=await controller.getFanReels(offset);
      if(comments!==id)return;
      const current=result.items.find(item=>item.id===id);
      if(current){rows=rows.map(item=>item.id===current.id?current:item);return;}
      if(result.next_offset===null){withdrawn();return;}
      offset=result.next_offset;
    }
  }
  onMount(()=>{
    const pref=matchMedia('(prefers-reduced-motion: reduce)');
    const update=()=>{reduced=pref.matches;};
    const onVisibility=()=>{if(document.hidden)playingProvider=null;};
    update();pref.addEventListener('change',update);document.addEventListener('visibilitychange',onVisibility);
    void load();
    return ()=>{pref.removeEventListener('change',update);document.removeEventListener('visibilitychange',onVisibility);};
  });
</script>
<svelte:window onkeydown={key}/>
<section class="reels" data-testid="fan-reels">
  <header><a href="/app?tab=home">‹ Κερκίδα</a><h1>Βίντεο συλλόγου</h1></header>
  {#if rows.length}
    <div class="slides" bind:this={slides} onscroll={syncPosition} role="region" aria-label="Βίντεο συλλόγου">
      {#each rows as row,i (row.id)}
        <article aria-label={row.title}>
          {#if row.provider==='direct'}
            <MobileReelVideo src={row.media_url} title={row.title} active={i===active&&!comments}/>
          {:else}
            {@const playerUrl=reelEmbedUrl(row.provider,row.media_url)}
            <div class="provider">
              {#if playerUrl && playingProvider===row.id && i===active && !comments}
                <iframe title={row.title+' · '+labels[row.provider]} src={playerUrl} allow="autoplay; encrypted-media; picture-in-picture; fullscreen"
                  referrerpolicy="strict-origin-when-cross-origin" sandbox="allow-scripts allow-same-origin allow-presentation"></iframe>
              {:else if playerUrl}
                <button class="play" disabled={i!==active} onclick={()=>playingProvider=row.id}>Αναπαραγωγή εδώ · {labels[row.provider]}</button>
              {/if}
              <a href={row.media_url} target="_blank" rel="noopener noreferrer">Προβολή στο {labels[row.provider]} ↗</a>
            </div>
          {/if}
          <div class="caption"><small>{row.organization_id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</small>
            <h2>{row.title}</h2>{#if row.caption}<p>{row.caption}</p>{/if}
            <div class="actions"><button aria-pressed={row.liked} disabled={liking!==null} onclick={()=>like(row)}>Μου αρέσει · {row.likes_count}</button>
              <button onclick={()=>{playingProvider=null;comments=row.id;}}>Σχόλια · {row.comments_count}</button></div>
          </div>
        </article>
      {/each}
    </div>
    <nav aria-label="Πλοήγηση βίντεο"><button disabled={active<=0} onclick={()=>move(active-1)}>Προηγούμενο</button>
      <button disabled={loading||(active>=rows.length-1&&next===null)} onclick={()=>move(active+1)}>Επόμενο</button></nav>
  {:else if !loading && !error}<p>Δεν έχουν δημοσιευτεί βίντεο.</p>{/if}
  {#if loading}<p role="status">Φόρτωση βίντεο…</p>{/if}
  {#if error}<p role="alert">{error}</p><button disabled={loading} onclick={()=>load()}>Ανανέωση</button>{/if}
</section>
{#if comments}{#key comments}<MobileReelComments id={comments} {controller} onClose={()=>comments=null} onWithdrawn={withdrawn}
  onChanged={()=>void refreshVisible().catch(()=>{error='Η ανανέωση των σχολίων δεν επιβεβαιώθηκε.';})}/>{/key}{/if}
<style>
  .reels{width:min(100%,44rem);margin:0 auto;color:var(--lf-text)}
  header,nav,.actions{display:flex;align-items:center;justify-content:space-between;gap:8px}
  h1,h2{font-family:var(--lf-heading);margin:0} h2{font-size:clamp(24px,4vw,38px)}
  header{margin-bottom:8px}
  .slides{height:clamp(18rem,calc(100dvh - 225px),44rem);overflow-y:auto;scroll-snap-type:y mandatory;overscroll-behavior:contain;scrollbar-width:thin;background:#111}
  article{height:100%;scroll-snap-align:start;display:grid;grid-template-rows:minmax(0,1fr) auto;overflow:hidden}
  .provider{height:100%;width:100%;min-height:0;object-fit:contain}.provider{display:flex;flex-direction:column;justify-content:center;align-items:center;gap:6px;min-width:0;background:#161616}
  iframe{width:100%;min-height:0;flex:1;border:0;background:#101010}
  .play{color:var(--lf-text);font-weight:700}
  .caption{padding:12px 16px;max-height:18rem;overflow:auto;overflow-wrap:anywhere;background:#151515}
  .caption p{margin:5px 0;white-space:pre-line}
  small {color:var(--lf-accent)} .actions{justify-content:start;margin-top:8px;flex-wrap:wrap}
  a,button{display:inline-flex;align-items:center;justify-content:center;min-height:44px;padding:6px 12px;border:1px solid var(--lf-line);border-radius:6px;color:var(--lf-text);background:var(--lf-surface);text-decoration:none}
  [aria-pressed=true],.provider a{color:var(--lf-accent)}
  nav{margin-top:8px}
  @media(prefers-reduced-motion:reduce){.slides{scroll-snap-type:y proximity}}
</style>
