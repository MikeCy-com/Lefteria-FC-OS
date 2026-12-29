<script lang="ts">
  import PublicIcon from './PublicIcon.svelte';
  let {links,current,team}:{links:{id:string;label:string;href:string|undefined}[];current:string;team:string}=$props();
  const options=$derived(links.filter(item=>item.href));
  const index=$derived(options.findIndex(item=>item.id===current));
  const previous=$derived(options[(index+options.length-1)%options.length]);
  const next=$derived(options[(index+1)%options.length]);
</script>

{#if index>=0&&options.length>2}
  <nav aria-label={'Συνέχεια στην ομάδα '+team}>
    <a href={previous.href}><PublicIcon name="back" size={22}/><span><small>Προηγούμενη ενότητα</small>{previous.label}</span></a>
    <a href={next.href}><span><small>Επόμενη ενότητα</small>{next.label}</span><PublicIcon name="arrow" size={22}/></a>
  </nav>
{/if}

<style>
  nav{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:1px;background:var(--lf-color-border);border-block:1px solid var(--lf-color-border)}
  a{background:var(--lf-color-surface);color:var(--lf-color-text);display:flex;align-items:center;gap:clamp(8px,2vw,24px);min-height:84px;padding:20px var(--club-page-padding,20px);font:800 clamp(20px,2.4vw,36px)/1.1 var(--club-display);text-decoration:none;overflow-wrap:anywhere}
  a:last-child{text-align:end;justify-content:end}
  small{display:block;color:var(--lf-color-muted);font:600 14px/1.2 var(--club-display);margin-bottom:6px}
  a :global(svg){flex:none;color:var(--lf-color-accent)}
  a:is(:hover,:focus-visible){color:var(--lf-color-accent);background:var(--lf-color-bg)}
  @media(max-width:600px){a{font-size:18px;padding:14px 10px}small{font-size:13px}a :global(svg){display:none}}
</style>
