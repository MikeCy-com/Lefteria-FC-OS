<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {fanAdImagePath,fanAdvertisementHref,type FanAdvertisement} from '../fan-advertisements.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobileReelVideo from './MobileReelVideo.svelte';
  let {controller,advertisement,active=true,onUnavailable}:{controller:MobileAuthController;advertisement:FanAdvertisement;active?:boolean;onUnavailable:(id:string)=>void}=$props();
  let element=$state<HTMLElement>(),visible=$state(false),image=$state<string|null>(null),loading=$state(false),error=$state('');
  const creative=$derived(advertisement.creative),href=$derived(fanAdvertisementHref(creative));
  const uploaded=$derived(creative.image_url===fanAdImagePath(advertisement.id,advertisement.revision));
  const caption=$derived(creative.source_kind==='product'?'Στο επίσημο κατάστημα':creative.source_kind==='reel'?'Δες το βίντεο':'Περισσότερα');
  $effect(()=>{
    const id=advertisement.id,revision=advertisement.revision,hasUpload=uploaded,isActive=active&&visible;image=null;error='';loading=false;
    if(!hasUpload||!isActive)return;const request=new AbortController();let objectUrl:string|null=null;loading=true;
    void(async()=>{try{const blob=await controller.getFanAdvertisementImage(id,revision,request.signal);if(!request.signal.aborted){objectUrl=URL.createObjectURL(blob);image=objectUrl;}}
      catch(cause){if(!request.signal.aborted){const status=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;if(status===404||status===403||status===401)onUnavailable(id);else error='Η εικόνα δεν είναι διαθέσιμη.';}}
      finally{if(!request.signal.aborted)loading=false;}})();
    return()=>{request.abort();if(objectUrl)URL.revokeObjectURL(objectUrl);};
  });
  onMount(()=>{const observer=new IntersectionObserver(entries=>{visible=entries.some(entry=>entry.isIntersecting&&entry.intersectionRatio>=.1);},{threshold:[0,.1]});if(element)observer.observe(element);return()=>observer.disconnect();});
</script>
<div class="advertisement" class:shop={creative.source_kind==='product'} bind:this={element}>
  <header><span>ΔΙΑΦΗΜΙΣΗ</span><strong>{advertisement.organization_id==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC':'ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑΣ'}</strong></header>
  <div class="ad-visual">
    {#if !uploaded&&creative.source_kind==='reel'&&creative.provider==='direct'&&creative.media_url}<MobileReelVideo src={creative.media_url} title={creative.title} active={active&&visible}/>
    {:else}<a href={href} aria-label={caption+': '+creative.title}>
      {#if uploaded&&image}<img src={image} alt={creative.title}/>{:else if !uploaded&&creative.image_url}<PublicImage src={creative.image_url} alt={creative.title}/>
      {:else}<div class="ad-placeholder"><MobileIcon name={creative.source_kind==='reel'?'film':creative.source_kind==='product'?'bag':'crest'} size={64}/>{#if loading}<span role="status">Φόρτωση εικόνας…</span>{:else if error}<span role="status">{error}</span>{/if}</div>{/if}
    </a>{/if}
  </div>
  <div class="ad-caption"><h2>{creative.title}</h2>{#if creative.summary}<p>{creative.summary}</p>{/if}
    {#if creative.source_kind==='product'&&creative.price_eur!==null}<strong class="ad-price">{new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(creative.price_eur)}</strong>{/if}
    <a class="ad-cta" href={href}>{caption}<MobileIcon name={creative.source_kind==='product'?'bag':'arrow'} size={20}/></a>
  </div>
</div>
<style>
  .advertisement{display:flex;flex-direction:column;min-height:380px;height:100%;background:var(--lf-surface);color:var(--lf-text)}header{display:flex;justify-content:space-between;align-items:center;gap:12px;padding:14px 16px;border-bottom:1px solid var(--lf-line);font-size:9px;letter-spacing:.06em;flex:none}header>span{color:var(--lf-accent);font-weight:700}header>strong{font-size:9px;color:var(--lf-muted)}.ad-visual{display:grid;place-items:center;min-height:240px;height:360px;background:var(--lf-bg);overflow:hidden}.ad-visual>a{display:grid;place-items:center;width:100%;height:100%;min-height:0}.ad-visual img,.ad-visual :global(img){display:block;width:100%;height:100%;max-height:360px;object-fit:contain}.ad-visual :global(.player){width:100%;height:100%}.ad-placeholder{display:grid;place-items:center;gap:20px;padding:24px;color:var(--lf-accent)}.ad-placeholder span{font-size:11px;color:var(--lf-muted)}.ad-caption{padding:20px;flex:none}h2{font:800 clamp(24px,3vw,32px)/1.08 var(--lf-heading);margin:0;overflow-wrap:anywhere}.ad-caption p{display:-webkit-box;-webkit-line-clamp:3;line-clamp:3;-webkit-box-orient:vertical;overflow:hidden;font-size:13px;line-height:1.5;margin:8px 0;color:var(--lf-muted)}a{color:inherit;text-decoration:none}.ad-cta{display:flex;align-items:center;justify-content:space-between;gap:12px;min-height:44px;margin-top:12px;padding:8px 14px;border:1px solid var(--lf-brand-edge);border-radius:var(--lf-radius);font-size:12px;font-weight:700;color:var(--lf-accent);background:var(--lf-accent-wash)}.ad-price{display:block;font:800 30px/1 var(--lf-heading);color:var(--lf-accent);margin-top:12px}
  .advertisement{min-height:0}
  .ad-visual{flex:1;min-height:0;height:auto;grid-template-rows:minmax(0,1fr)}
  .ad-visual img,.ad-visual :global(img){max-height:100%}
  .shop .ad-visual{background:radial-gradient(ellipse at center,var(--lf-accent-wash),var(--lf-bg) 76%)}
  .ad-caption{max-height:46%;overflow-y:auto;box-sizing:border-box}
  .shop .ad-caption{border-top:2px solid var(--lf-accent)}
  .shop .ad-cta{background:var(--lf-accent);color:var(--lf-on-accent)}
  .ad-cta:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  @media(max-width:767px){.advertisement{min-height:0}header{padding:10px 12px;font-size:8px}header>strong{font-size:8px}.ad-visual{flex:1;min-height:0;height:auto}.ad-visual img,.ad-visual :global(img){max-height:100%}.ad-caption{padding:16px}h2{font-size:27px}.ad-caption p{-webkit-line-clamp:2;line-clamp:2;font-size:12px}.ad-cta{margin-top:12px}.ad-price{font-size:28px}}
</style>
