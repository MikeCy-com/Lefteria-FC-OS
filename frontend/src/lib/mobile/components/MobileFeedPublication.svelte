<script lang="ts">
  import {FAN_PUBLICATION_LABELS,publicationKey,type FanPublication} from '../fan-club-publications.ts';
  import {greekDate} from '../../public/content.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import MobileIcon from './MobileIcon.svelte';
  let {item,href,eager=false}:{item:FanPublication;href:string;eager?:boolean}=$props();
  const money = new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'});
  const product = $derived(item.kind==='product');
</script>

<article class="release" data-feed-item data-kind={item.kind} data-publication-key={publicationKey(item)}
  class:photo={!!item.image&&!product} class:product>
  <a {href} data-testid="fan-publication-link">
    <div class="visual">
      {#if item.image}<PublicImage src={item.image} alt={product?item.title:''} {eager}/>
      {:else}<MobileIcon name={item.kind==='event'?'calendar':item.kind==='announcement'?'bell':product?'bag':'crest'} size={72}/>{/if}
    </div>
    <div class="byline">
      <strong>{FAN_PUBLICATION_LABELS[item.kind]}</strong>
      <span>{item.owner==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC':'Ακαδημία'}</span>
    </div>
    <div class="caption">
      {#if item.date}<time datetime={item.date}>{greekDate(item.date)}{item.location?' · '+item.location:''}</time>{/if}
      <h2>{item.title}</h2>
      {#if item.summary}<p>{item.summary}</p>{/if}
      {#if product}
        <div class="price">
          {#if item.priceEur!==undefined}<b>{money.format(item.priceEur)}</b>{/if}
          <span>{item.inStock===true?'Διαθέσιμο':item.inStock===false?'Εκτός αποθέματος':'Δες διαθεσιμότητα'}</span>
        </div>
        {#if item.sizes?.length}<p>{item.sizes.join(' · ')}</p>{/if}
      {/if}
      <span class="cta">{product?'Δες το προϊόν':item.kind==='event'?'Δες την εκδήλωση':'Διάβασε περισσότερα'}<MobileIcon name={product?'bag':'arrow'} size={18}/></span>
    </div>
  </a>
</article>

<style>
  .release{background:var(--lf-bg);overflow:hidden;isolation:isolate}
  a{height:100%;display:flex;flex-direction:column;position:relative;text-decoration:none;color:var(--lf-text);background:linear-gradient(145deg,var(--lf-accent-wash),transparent 80%)}
  .visual{flex:1;min-height:0;display:grid;grid-template:minmax(0,1fr) / minmax(0,1fr);place-items:center;overflow:hidden;color:var(--lf-accent);background:repeating-linear-gradient(112deg,transparent 0 48px,var(--lf-accent-wash) 48px 49px)}
  .visual :global(img){width:100%;height:100%;object-fit:cover}
  .photo .visual,.photo .visual::after{position:absolute;inset:0}
  .photo .visual::after{content:'';background:linear-gradient(transparent 24%,color-mix(in srgb,var(--lf-bg) 85%,transparent) 70%,var(--lf-bg))}
  .product .visual{background:var(--lf-paper)}
  .product .visual :global(img){object-fit:contain;max-height:100%}
  .byline{position:absolute;inset:16px 16px auto;display:flex;align-items:center;flex-wrap:wrap;font-size:12px;font-weight:700}
  .byline>*{padding:7px 10px;background:var(--lf-bg)}
  .byline strong{color:var(--lf-on-accent);background:var(--lf-accent)}
  .caption{margin-top:auto;box-sizing:border-box;position:relative;padding:clamp(16px,4vw,32px);max-height:74%;overflow:auto;overflow-wrap:anywhere}
  h2{margin:8px 0;font:800 clamp(28px,5.5vw,44px)/1.02 var(--lf-heading);text-wrap:balance}
  p{display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;line-clamp:3;overflow:hidden;font-size:14px;line-height:1.45;margin:8px 0}
  .cta,.price{display:flex;align-items:center;gap:12px;font-size:14px;font-weight:700;margin-top:12px;color:var(--lf-accent)}
  time{font-size:12px}.price b{font:800 26px/1 var(--lf-heading)}.price span{color:var(--lf-text)}
  a:focus-visible{outline:2px solid var(--lf-accent);outline-offset:-3px}
  @media(max-height:560px){p{-webkit-line-clamp:1;line-clamp:1}.caption{padding:12px}h2{font-size:24px}}
</style>
