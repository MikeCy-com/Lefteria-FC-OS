<script lang="ts">
  import type { Snippet } from 'svelte';
  import PolicyOutline from './PolicyOutline.svelte';
  import PublicShell from './PublicShell.svelte';
  import PublicIcon from './PublicIcon.svelte';
  import type { PublicIconName } from './icon-types';
  import type { PublicPageData } from './types';
  let { data, title, kind, description, icon, testid, contents, intro, children }: {
    data: PublicPageData;
    title: string;
    kind: 'terms' | 'privacy';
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
      <div class="policy-edition">
        <PublicIcon name={icon} size={19} /> Νομικά
        <span>Τελευταία ενημέρωση <time datetime="2026-02">Φεβρουάριος 2026</time></span>
      </div>
      <h1 id={`${testid}-title`} tabindex="-1">{title}</h1>
      <nav class="policy-switch" aria-label="Νομικά έγγραφα">
        <a href="/privacy" aria-current={kind === 'privacy' ? 'page' : undefined}><PublicIcon name="shield" size={16}/> Απόρρητο</a>
        <a href="/terms" aria-current={kind === 'terms' ? 'page' : undefined}><PublicIcon name="scale" size={16}/> Όροι χρήσης</a>
      </nav>
    </header>
    <div class="policy-workspace">
      <PolicyOutline {contents} />
      <div class="policy-body">
        <div class="policy-intro"><PublicIcon name={icon} size={20}/><div>{@render intro()}</div></div>
        {@render children()}
        <a class="policy-top" href={'#'+testid+'-title'}><PublicIcon name="up" size={16}/> Αρχή εγγράφου</a>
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
    padding:clamp(20px,3.8vw,54px) var(--club-page-padding,clamp(16px,5vw,46px)) clamp(42px,8vw,90px);
    color:var(--lf-color-text,var(--club-paper,#fff));
  }
  .policy-title {border-block-start:3px solid var(--policy-accent);padding-top:18px}
  .policy-edition,.policy-switch,.policy-switch a,.policy-top {display:flex;align-items:center}
  .policy-edition {gap:8px;color:var(--policy-accent);font-weight:750;text-transform:uppercase;font-size:15px}
  .policy-edition span {margin-inline-start:auto;text-transform:none;text-align:right;font-size:14px;color:var(--policy-muted);font-weight:400}
  .policy-edition time {color:var(--lf-color-text);margin-inline-start:4px;white-space:nowrap}
  .policy-title h1 {margin:16px 0 20px;scroll-margin-top:calc(var(--public-header,64px) + 60px);font:850 clamp(36px,5.2vw,64px)/1.04 var(--lf-h1-family,var(--club-display));overflow-wrap:anywhere}
  .policy-switch {gap:22px;border-bottom:1px solid var(--policy-line)}
  .policy-switch a {min-height:44px;gap:8px;padding:8px 0;color:var(--policy-muted);font-weight:650;text-decoration:none;border-bottom:3px solid transparent}
  .policy-switch a[aria-current] {color:var(--policy-accent);border-color:currentColor}
  .policy-switch a:hover {color:var(--policy-accent)}
  .policy-workspace {display:grid;align-items:start;gap:clamp(20px,4vw,48px);margin-top:clamp(18px,3vw,34px)}
  .policy-body {min-width:0;max-width:76ch;line-height:1.65;text-wrap:pretty;}
  .policy-edition {flex-wrap:wrap;row-gap:12px;}
  .policy-title .policy-switch {flex-wrap:wrap;}
  .policy-switch a:focus-visible,.policy-top:focus-visible {outline:2px solid var(--policy-accent);outline-offset:3px}
  .policy-body :global(.policy-section:target) {border-block-start-color:var(--policy-accent)}
  @media(max-width:380px) {
    .policy-edition span {flex-basis:100%;text-align:start}
    .policy-title .policy-switch {gap:8px}
    .policy-switch a {flex:auto}
  }
  .policy-intro {display:flex;gap:12px;padding:clamp(14px,2vw,20px);border:1px solid color-mix(in srgb,var(--policy-accent) 32%,transparent);background:color-mix(in srgb,var(--policy-accent) 5%,var(--lf-color-bg));font-size:clamp(16px,1.3vw,18px);line-height:1.55;overflow-wrap:anywhere}
  .policy-intro :global(svg) {flex-shrink:0;margin-top:3px;color:var(--policy-accent)}
  .policy-intro :global(p) {margin:0}
  .policy-body :global(.policy-section:focus-visible) {outline:2px solid var(--policy-accent);outline-offset:3px}
  .policy-body :global(.legal-other) {margin-top:22px}
  .policy-body :global(.legal-other a),.policy-top {display:inline-flex;align-items:center;gap:8px;min-height:44px;color:var(--policy-accent);font-weight:700}
  .policy-top {color:var(--lf-color-text)}
  @media(max-width:849px) {
    .policy-body :global(.policy-section) {scroll-margin-top:calc(var(--public-header,64px) + 78px)}
    .policy-edition time {display:block}
    .policy-switch {gap:16px}
    .policy-switch a {font-size:15px}
  }
  @media(min-width:850px) {
    .policy-workspace {grid-template-columns:minmax(0,1fr) clamp(245px,21vw,290px)}
    .policy-body {grid-area:1/1}
  }
  @media print {
    .policy-workspace {display:block}
    .policy-switch,.policy-top {display:none}
  }
</style>
