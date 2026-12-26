<script lang="ts">
  import { onDestroy, untrack, type Snippet } from 'svelte';
  import { on } from 'svelte/events';
  import { placeActionSurface, visualViewportBounds } from '../public/action-surface.ts';

  let { label, text, children, context = '' }: {
    label: string;
    context?: string;
    text?: string;
    children?: Snippet;
  } = $props();

  const id = $props.id();
  let anchor: HTMLButtonElement;
  let panel: HTMLSpanElement;
  let opened = $state(false);
  let pinned = false;
  let suppressFocus = false;
  let timer: ReturnType<typeof setTimeout> | undefined;
  const short = $derived(!children && (text?.length ?? 0) <= 150);

  function position() {
    const rect = anchor.getBoundingClientRect();
    const view = visualViewportBounds(window);
    if (!rect.width || rect.right < view.left || rect.left > view.left + view.width ||
        rect.bottom < view.top || rect.top > view.top + view.height) {
      close();
      return;
    }
    placeActionSurface(anchor, panel, 'center');
  }

  function close(restore = false) {
    clearTimeout(timer);
    pinned = false;
    opened = false;
    panel?.hidePopover?.();
    if (restore && anchor?.isConnected) {
      suppressFocus = true;
      anchor.focus({ preventScroll: true });
      suppressFocus = false;
    }
  }

  function reveal(pin: boolean) {
    clearTimeout(timer);
    if (!anchor?.isConnected || !panel?.isConnected) return;
    pinned ||= pin;
    if (opened) return;
    panel.showPopover?.();
    opened = true;
    position();
  }

  // Also used when the browser cannot offer the requested installation prompt.
  export function show() { reveal(true); }

  function leave() {
    clearTimeout(timer);
    if (!opened) return;
    timer = setTimeout(() => {
      if (!pinned && document.activeElement !== anchor && !panel?.contains(document.activeElement)) close();
    }, 140);
  }

  onDestroy(() => clearTimeout(timer));

  $effect(() => {
    void context; void label; void text;
    untrack(() => close());
  });

  $effect(() => {
    if (!opened) return;
    const outside = (event: Event) => {
      if (event.target instanceof Node && !anchor.contains(event.target) && !panel.contains(event.target)) close();
    };
    const escape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' || event.isComposing) return;
      event.preventDefault();
      event.stopPropagation();
      close(panel.contains(document.activeElement));
    };
    const move = (event: Event) => {
      if (event.target instanceof Node && panel.contains(event.target)) return;
      position();
    };
    const stop = [
      on(document, 'pointerdown', outside, { capture: true }),
      on(document, 'focusin', outside),
      on(window, 'keydown', escape, { capture: true }),
      on(window, 'resize', move),
      on(window, 'scroll', move, { capture: true }),
      on(window, 'popstate', () => close()),
      on(window, 'hashchange', () => close()),
      on(panel, 'click', event => {
        if (event.target instanceof Element && event.target.closest('a[href]')) close();
      })
    ];
    window.visualViewport?.addEventListener('resize', move);
    window.visualViewport?.addEventListener('scroll', move);
    return () => {
      for (const unsubscribe of stop) unsubscribe();
      window.visualViewport?.removeEventListener('resize', move);
      window.visualViewport?.removeEventListener('scroll', move);
      clearTimeout(timer);
    };
  });
</script>

<span class="lf-context-hint" data-context-hint>
  <button type="button" class="lf-hint-trigger" bind:this={anchor}
    aria-label={'Βοήθεια: ' + label} aria-expanded={opened} aria-controls={id}
    aria-describedby={short ? id : undefined}
    onpointerenter={event => { if (short && event.pointerType === 'mouse') reveal(false); }}
    onpointerleave={leave}
    onfocus={() => { if (short && !suppressFocus && anchor.matches(':focus-visible')) reveal(false); }}
    onclick={event => {
      event.stopPropagation();
      if (pinned) close(); else show();
    }}>
    <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor"
      stroke-width="1.8" stroke-linecap="round">
      <circle cx="12" cy="12" r="9.25"/><path d="M12 11v5m0-9v.3"/>
    </svg>
  </button>
  <span {id} bind:this={panel} class="lf-hint-panel" popover="manual" data-open={opened}
    role={short ? 'tooltip' : 'region'} aria-label={short ? undefined : label}
    onpointerenter={() => clearTimeout(timer)} onpointerleave={leave}>
    {#if text}{text}{/if}
    {@render children?.()}
  </span>
</span>

<style>
  .lf-context-hint {
    --hint-accent: var(--admin-accent,var(--lf-accent,var(--club-accent,#f6bb38)));
    display: inline-flex;
    flex: none;
    align-items: center;
    vertical-align: middle;
    line-height: 1;
  }
  .lf-context-hint button.lf-hint-trigger {
    display: inline-grid;
    place-items: center;
    width: 32px;
    min-width: 32px;
    min-height: 32px;
    height: 32px;
    margin: 0;
    padding: 0;
    color: var(--hint-accent);
    background: transparent;
    border: 0;
    border-radius: var(--admin-radius,var(--lf-radius,4px));
    cursor: pointer;
    touch-action: manipulation;
  }
  .lf-context-hint .lf-hint-trigger:is(:hover,[aria-expanded=true]) {
    background: color-mix(in srgb,var(--hint-accent) 12%,transparent);
  }
  .lf-context-hint .lf-hint-trigger:focus-visible { outline: 2px solid var(--hint-accent); outline-offset: -2px; }
  .lf-context-hint .lf-hint-panel {
    display: none;
    position: fixed;
    inset: auto;
    z-index: 1000;
    box-sizing: border-box;
    margin: 0;
    width: max-content;
    max-width: min(21rem,var(--action-available-width,calc(100vw - 16px)));
    padding: 12px 14px;
    border: 1px solid var(--admin-line,var(--lf-line,#414141));
    border-radius: var(--admin-radius,var(--lf-radius,4px));
    background: var(--admin-elevated,var(--lf-elevated,#1c1c1c));
    color: var(--admin-text,var(--lf-text,#fff));
    box-shadow: 0 8px 24px #0005;
    font: 400 .875rem/1.45 var(--club-font-body,sans-serif);
    text-align: start;
    text-transform: none;
    letter-spacing: normal;
    white-space: normal;
    overflow: auto;
    overflow-wrap: anywhere;
    overscroll-behavior: contain;
  }
  .lf-context-hint .lf-hint-panel[role=tooltip] { padding: 9px 12px; font-size: .8125rem; }
  .lf-context-hint .lf-hint-panel:popover-open { display: block; }
  .lf-hint-panel :global(:first-child) { margin-top: 0; }
  .lf-hint-panel :global(:last-child) { margin-bottom: 0; }
  .lf-hint-panel :global(a) { color: var(--hint-accent); text-decoration: underline; }
  @media (pointer:coarse), (max-width: 767px) {
    .lf-context-hint button.lf-hint-trigger { width: 44px; height: 44px; min-width: 44px; min-height: 44px; }
  }
  @media (prefers-reduced-motion:no-preference) {
    .lf-hint-panel:popover-open { animation: show-hint .12s ease-out; }
    @keyframes show-hint { from { opacity: 0; transform: translateY(3px); } }
  }
</style>
