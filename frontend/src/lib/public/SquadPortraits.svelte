<script lang="ts">
  import {positionLabel} from '../player-position';
  import type {SectionPlayer} from './sections-types';
  import {recordedNumber,statColumns} from './team-tables';
  import {personPublicLink} from './public-urls';
  import PublicImage from './PublicImage.svelte';
  import PublicIcon from './PublicIcon.svelte';
  import SquadNumber from './SquadNumber.svelte';

  let {players,profile,academy=false,compact=false}:{
    players:SectionPlayer[];
    profile?:(player:SectionPlayer)=>string|undefined;
    academy?:boolean;compact?:boolean;
  }=$props();
</script>

<div class="portraits" class:compact>
  {#each players as player,index (player.id)}
    {@const href=profile?profile(player):personPublicLink('player',player)}
    {@const number=recordedNumber(player.number)}
    {@const facts=statColumns.slice(0,3).filter(([key])=>recordedNumber(player.statistics?.[key])!==null)}
    <article data-testid={academy?'group-public-player':'team-public-player'}>
      <div class="photo">
        {#if player.image_url}
          <PublicImage src={player.image_url} eager={index<2}/>
        {:else if number!==null&&number>0}
          <SquadNumber number={number}/>
        {:else}
          <PublicImage src={null}/>
        {/if}
        {#if number!==null&&number>0}<span class="number" aria-label={'Φανέλα '+number}>{number}</span>{/if}
      </div>
      <div class="caption">
        {#if player.position}<span class="position">{positionLabel(player.position)}</span>{/if}
        <h3>
          {#if href}<a {href}>{player.name}<PublicIcon name="arrow" size={18}/></a>
          {:else}{player.name}{/if}
        </h3>
      </div>
      {#if facts.length&&!compact}
        <dl aria-label={academy?'Δημοσιευμένα ιστορικά στοιχεία':'Στατιστικά παίκτη'}>
          {#each facts as [key,label]}
            <div><dt>{label}</dt><dd>{recordedNumber(player.statistics?.[key])}</dd></div>
          {/each}
        </dl>
      {/if}
    </article>
  {/each}
</div>

<style>
  .portraits{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,240px),1fr));gap:var(--club-card-gap,20px)}
  article{display:flex;flex-direction:column;position:relative;min-width:0;isolation:isolate;border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);background:var(--lf-color-surface);color:var(--lf-color-text)}
  .photo{position:relative;display:grid;place-items:center;grid-template:100% / 100%;overflow:hidden;aspect-ratio:5/6;border-radius:var(--club-card-radius) var(--club-card-radius) 0 0;background:repeating-linear-gradient(110deg,transparent 0 36px,color-mix(in srgb,var(--lf-color-accent) 10%,transparent) 36px 38px),linear-gradient(125deg,var(--lf-color-bg),var(--lf-color-surface))}
  .photo::after{content:'';position:absolute;inset:auto 0 0;height:22%;background:linear-gradient(transparent,var(--lf-color-surface))}
  .photo :global(img){width:100%;height:100%;min-height:0;object-fit:cover;object-position:center 18%}
  .photo :global(img[data-fallback=true]){width:54%;height:auto;object-fit:contain}
  .number{position:absolute;inset:0 auto auto 0;padding:10px 20px 10px 12px;color:var(--lf-color-on-accent);background:var(--lf-color-accent);font:900 clamp(32px,3vw,48px)/.93 var(--club-display);clip-path:polygon(0 0,100% 0,78% 100%,0 100%);font-variant-numeric:tabular-nums}
  .caption{padding:10px 16px 16px;flex:1;overflow-wrap:anywhere}
  .position{display:block;color:var(--lf-color-accent);font:700 15px/1.15 var(--club-display);margin-bottom:6px;letter-spacing:.04em}
  h3{margin:0;font:800 clamp(23px,2.1vw,32px)/1.07 var(--club-display)}
  a{display:flex;gap:8px;align-items:center;justify-content:space-between;text-decoration:none;color:inherit}
  a::after{content:'';position:absolute;inset:0;z-index:1}
  a :global(svg){color:var(--lf-color-accent);flex:none}
  article:focus-within{outline:2px solid var(--lf-color-accent);outline-offset:3px}
  article:has(a:hover){border-color:var(--lf-color-accent)}
  dl{margin:0;display:flex;flex-wrap:wrap;border-top:1px solid var(--lf-color-border);font-variant-numeric:tabular-nums}
  dl div{flex:1 1 58px;display:flex;flex-direction:column-reverse;align-items:center;min-width:0;padding:12px 4px;gap:4px}
  dt{font-size:13px;color:var(--lf-color-muted)}
  dd{margin:0;font:800 24px/1 var(--club-display)}
  .compact{grid-template-columns:repeat(auto-fill,minmax(min(100%,190px),1fr))}
  .compact .photo{aspect-ratio:5/4}
  @media(prefers-reduced-motion:no-preference) and (hover:hover){
    .photo :global(img){transition:transform .28s ease-out}
    article:has(a:hover) .photo :global(img){transform:scale(1.045)}
  }
  @media(max-width:767px){
    .portraits{grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}
    .number{font-size:28px;padding:8px 14px 8px 8px}
    h3{font-size:20px}
    .position{font-size:14px}
    .caption{padding:8px 10px 12px}
    dl div{flex-basis:100%;flex-direction:row;justify-content:space-between;padding:4px 10px}
    dd{font-size:18px}
  }
  @media(max-width:340px){.portraits{grid-template-columns:1fr}}
</style>
