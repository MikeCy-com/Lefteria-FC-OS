<script lang="ts">
  import { onMount, type Snippet } from 'svelte';
  let active = $state('');
  let ready = $state(false);
  let expanded = $state(false);
  let contentsButton: HTMLButtonElement;
  onMount(() => {
    ready = true;
    const sections = contents.map(([id]) => document.getElementById(id));
    const update = () => {
      const current = sections.findLast(section => section && section.getBoundingClientRect().top <= 148);
      active = current?.id ?? '';
    };
    update();
    window.addEventListener('scroll', update, {passive:true});
    window.addEventListener('resize', update);
    return () => {
      window.removeEventListener('scroll', update);
      window.removeEventListener('resize', update);
    };
  });
  import PublicShell from './PublicShell.svelte';
  import PublicIcon from './PublicIcon.svelte';
  import type { PublicIconName } from './icon-types';
  import type { PublicPageData } from './types';
  let { data, title, description, icon, testid, contents, intro, children }: {
    data: PublicPageData;
    title: string;
    description: string;
    icon: PublicIconName;
    testid: string;
    contents: ReadonlyArray<readonly [id: string, label: string]>;
    intro: Snippet;
    children: Snippet;
  } = $props();
</script>
<svelte:head><title>{title} · Λευτεριά FC</title><meta name="description" content={description} /></svelte:head>
<PublicShell site={data.site} organization={data.organization} navigationGroups={data.navigationGroups} branding={data.branding}>
  <article class="policy-document" aria-labelledby={`${testid}-title`} data-testid={testid}>
    <header class="policy-title">
      <div>
        <PublicIcon name={icon} size={24} />
        <h1 id={`${testid}-title`}>{title}</h1>
      </div>
      <p>Τελευταία ενημέρωση <time datetime="2026-02">Φεβρουάριος 2026</time></p>
    </header>
    <div class="policy-workspace">
      <nav class="policy-outline" class:ready aria-label="Περιεχόμενα εγγράφου">
        <div class="policy-index-title"><h2 data-section-title>Περιεχόμενα</h2></div>
        <button type="button" bind:this={contentsButton} aria-controls="policy-index" aria-expanded={expanded}
          aria-label={active ? 'Περιεχόμενα / ' + contents.find(([id]) => id === active)?.[1] : 'Περιεχόμενα'}
          onclick={() => expanded = !expanded}>
          <PublicIcon name="menu" size={18}/>{contents.find(([id]) => id === active)?.[1] ?? 'Περιεχόμενα'}
          <span>{expanded ? '−' : '+'}</span>
        </button>
        <ol id="policy-index" class:expanded>
          {#each contents as [anchor, label] (anchor)}
            <li><a href={'#'+anchor} aria-current={active === anchor ? 'location' : undefined}
              onclick={() => expanded = false}
              onkeydown={e => { if(e.key === 'Escape' && expanded) {expanded=false;contentsButton.focus();} }}
            >{label}</a></li>
          {/each}
        </ol>
      </nav>
      <div class="policy-body">
        <div class="policy-intro">{@render intro()}</div>
        {@render children()}
      </div>
    </div>
  </article>
</PublicShell>

<style>
  .policy-document {
    --policy-accent:var(--lf-color-accent,var(--club-accent,#f6bb38));
    --policy-muted:var(--lf-color-muted,#cccccc);
    --policy-line:var(--lf-color-border,#3d3d3d);
    --policy-surface:var(--lf-color-surface,#171717);
    width:min(100%,1250px);
    margin-inline:auto;
    padding:clamp(25px,5vw,64px) var(--club-page-padding,clamp(16px,5vw,46px)) clamp(42px,8vw,90px);
    color:var(--lf-color-text,var(--club-paper,#fff));
  }
  .policy-title { display:flex;flex-wrap:wrap;justify-content:space-between;align-items:end;gap:14px;
    padding:clamp(14px,3vw,28px) 0;border-block-start:3px solid var(--policy-accent);border-block-end:1px solid var(--policy-line); }
  .policy-title > div { min-width:0;display:grid;gap:8px; }
  .policy-title :global(svg) { color:var(--policy-accent); }
  .policy-title h1 { margin:0; font:850 clamp(36px,6vw,67px)/1 var(--lf-h1-family,'Fira Sans Extra Condensed',sans-serif); overflow-wrap:anywhere; }
  .policy-title p { margin:0;color:var(--policy-muted);font-size:.85rem; }
  .policy-title time { display:block;color:var(--lf-color-text);margin-top:3px; }
  .policy-workspace { display:grid; align-items:start; gap:clamp(20px,5vw,55px); margin-top:clamp(18px,4vw,36px); }
  .policy-outline { min-width:0;padding:13px 15px;border-inline-start:2px solid var(--policy-accent);background:var(--policy-surface); }
  .policy-outline h2 { margin:0 0 6px; color:var(--policy-accent); font-size:21px; }
  .policy-outline ol { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:4px 17px; margin:0; padding-inline-start:22px; color:var(--policy-muted); font-size:14px; }
  .policy-outline button {display:none}
  .policy-outline a[aria-current] {color:var(--policy-accent);font-weight:700}
  .policy-outline :is(a,button):focus-visible {outline:2px solid var(--policy-accent);outline-offset:2px}
  .policy-outline li::marker { color:var(--policy-accent); }
  .policy-outline a { display:flex;align-items:center;min-height:44px;padding:4px 0;color:inherit;line-height:1.25;text-decoration:none;overflow-wrap:anywhere; }
  .policy-outline a:hover { color:var(--policy-accent); text-decoration:underline; }
  .policy-body { min-width:0; max-width:76ch; }
  .policy-intro { padding:0 0 18px;border-block-end:1px solid var(--policy-line);color:var(--lf-color-text);font-size:clamp(16px,2vw,19px);line-height:1.65; }
  .policy-intro :global(p) { margin:0; }
  .policy-body :global(.legal-other) { margin-top:22px; text-align:start; }
  .policy-body :global(.legal-other a) { display:inline-flex; align-items:center; min-height:44px; color:var(--policy-accent); font-weight:700; }
  @media(max-width:849px) {
    .policy-outline {
      position:sticky;top:var(--public-header,64px);z-index:2;
      max-height:calc(86dvh - var(--public-header,64px));overflow:auto;
      padding:4px 12px;border-block-end:1px solid var(--policy-line)
    }
    .policy-outline.ready button {
      display:flex;align-items:center;gap:10px;width:100%;min-height:48px;text-align:left;
      background:none;border:0;color:var(--policy-accent);font:700 17px var(--club-display);cursor:pointer
    }
    .policy-outline button span {margin-inline-start:auto;font-size:24px}
    .policy-outline ol {grid-template-columns:1fr}
    .policy-outline.ready .policy-index-title,.policy-outline.ready ol:not(.expanded) {display:none}
    .policy-outline:not(.ready) {position:static}
    .policy-body :global(.policy-section) {scroll-margin-top:calc(var(--public-header,64px) + 72px)}
  }
  @media(min-width:850px) {
    .policy-workspace { grid-template-columns:minmax(0,1fr) minmax(0,230px);grid-template-areas:"body outline"; }
    .policy-body { grid-area:body; }
    .policy-outline { grid-area:outline;position:sticky;top:calc(var(--public-header,76px) + 18px);max-height:calc(100dvh - var(--public-header,76px) - 36px);overflow:auto; }
    .policy-outline ol { grid-template-columns:1fr; }
  }
</style>
