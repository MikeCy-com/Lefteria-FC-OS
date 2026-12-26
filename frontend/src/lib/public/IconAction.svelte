<script lang="ts">
  import {tick,untrack,onDestroy} from 'svelte';
  import type {HTMLAnchorAttributes,HTMLButtonAttributes} from 'svelte/elements';
  import PublicIcon from './PublicIcon.svelte';
  import type {PublicIconName} from './icon-types';
  import {placeActionSurface,actionSurfaceGeometry,visualViewportBounds} from './action-surface.ts';

  type Action='view'|'edit'|'delete'|'more';
  type Props=Omit<HTMLButtonAttributes,'children'|'onclick'> &
    Omit<HTMLAnchorAttributes,'children'|'onclick'|'type'> & {
      action:Action; label:string; tooltipHidden?:boolean;
      onclick?:(event:MouseEvent & {currentTarget:EventTarget & HTMLButtonElement & HTMLAnchorElement})=>void;
    };
  let {action,label,tooltipHidden=false,href,disabled=false,type='button',
    class:className='',onclick,'aria-label':accessibleLabel,'aria-describedby':describedBy,...attributes}:Props=$props();
  const id=$props.id();
  const icons:Record<Action,PublicIconName>={view:'eye',edit:'pencil',delete:'trash',more:'more'};
  let control=$state<HTMLButtonElement|HTMLAnchorElement>();
  let tooltip=$state<HTMLSpanElement>();
  let hovered=$state(false),focused=$state(false),dismissed=$state(false),tooltipHovered=$state(false);
  let leaveTimer:ReturnType<typeof setTimeout>|undefined;
  let placedGeometry:string|undefined;
  const visible=$derived(!tooltipHidden&&!dismissed&&(hovered||focused||tooltipHovered));
  const description=$derived([describedBy,`${id}-tooltip`].filter(Boolean).join(' '));

  export function focus(){control?.focus({preventScroll:true});}
  export function element(){return control;}
  function dismiss(){dismissed=true;}
  function enter(event:PointerEvent){if(event.pointerType!=='touch'){clearTimeout(leaveTimer);hovered=true;dismissed=false;}}
  function leave(){clearTimeout(leaveTimer);leaveTimer=setTimeout(()=>{hovered=false;if(!focused&&!tooltipHovered)dismissed=false;},120);}
  function activate(event:MouseEvent){
    // Links keep native navigation, modified clicks and SvelteKit's delegated router.
    if(href===undefined)event.stopPropagation();dismiss();
    if(disabled){event.preventDefault();return;}
    onclick?.(event as Parameters<NonNullable<Props['onclick']>>[0]);
  }
  function position(){
    if(!control||!tooltip)return;
    placeActionSurface(control,tooltip,'center');
    placedGeometry=actionSurfaceGeometry(control);
  }
  $effect(()=>{
    if(!visible||!tooltip)return;
    const focusMode=focused;
    let active=true;
    placedGeometry=undefined;
    const reveal=()=>{
      if(!active||!tooltip?.isConnected||!control?.isConnected)return;
      const rect=control.getBoundingClientRect(),viewport=visualViewportBounds(window);
      // At pinch zoom, native focus can pan the viewport after the focus event.
      // Keep the label closed until its focused control is actually in view.
      if(focusMode&&(rect.left<viewport.left-1||rect.top<viewport.top-1||
        rect.right>viewport.left+viewport.width+1||rect.bottom>viewport.top+viewport.height+1)){
        tooltip.hidePopover?.();placedGeometry=undefined;return;
      }
      // The top layer keeps the label visible inside scrolling tables and dialogs.
      tooltip.showPopover?.();position();
    };
    void tick().then(reveal);
    const escape=(event:KeyboardEvent)=>{if(event.key==='Escape'&&!event.isComposing){event.preventDefault();event.stopPropagation();dismiss();}};
    const move=(event:Event)=>{
      if(event.target instanceof Node&&tooltip?.contains(event.target))return;
      if(!active||!control)return;
      // Keyboard focus follows native viewport panning. Pointer hover is
      // dismissed on real movement; queued unchanged-geometry events do neither.
      if(placedGeometry===undefined||placedGeometry!==actionSurfaceGeometry(control)){
        if(focusMode)reveal();else if(placedGeometry!==undefined)dismiss();
      }
    };
    document.addEventListener('keydown',escape,true);
    window.addEventListener('scroll',move,true);window.addEventListener('resize',move);
    window.visualViewport?.addEventListener('resize',move);
    window.visualViewport?.addEventListener('scroll',move);
    return ()=>{
      active=false;placedGeometry=undefined;tooltip?.hidePopover?.();
      document.removeEventListener('keydown',escape,true);
      window.removeEventListener('scroll',move,true);window.removeEventListener('resize',move);
      window.visualViewport?.removeEventListener('resize',move);
      window.visualViewport?.removeEventListener('scroll',move);
    };
  });
  $effect(()=>{label;href;action;untrack(()=>{clearTimeout(leaveTimer);hovered=false;focused=false;tooltipHovered=false;dismissed=false;});});
  onDestroy(()=>clearTimeout(leaveTimer));
</script>

{#snippet glyph()}
  {#if action==='more'}
    <svg aria-hidden="true" width="18" height="18" viewBox="0 0 20 20" fill="currentColor">
      <circle cx="10" cy="4" r="1.7"/><circle cx="10" cy="10" r="1.7"/><circle cx="10" cy="16" r="1.7"/>
    </svg>
  {:else}
    <PublicIcon name={icons[action]} size={20}/>
  {/if}
{/snippet}

{#if href!==undefined}
  <a {...attributes} bind:this={control} href={disabled?undefined:href}
    class={`lf-icon-action ${className}`} data-row-action={action}
    aria-label={accessibleLabel??label} aria-describedby={description} aria-disabled={disabled||undefined}
    role={disabled?'link':undefined} tabindex={disabled?0:attributes.tabindex}
    onpointerenter={enter} onpointerleave={leave}
    onfocus={()=>{focused=true;dismissed=false;}} onblur={()=>{focused=false;dismissed=false;}}
    onclick={activate}>{@render glyph()}</a>
{:else}
  <button {...attributes} bind:this={control} {type} class={`lf-icon-action ${className}`}
    data-row-action={action} aria-label={accessibleLabel??label} aria-describedby={description}
    aria-disabled={disabled||undefined}
    onpointerenter={enter} onpointerleave={leave}
    onfocus={()=>{focused=true;dismissed=false;}} onblur={()=>{focused=false;dismissed=false;}}
    onclick={activate}>{@render glyph()}</button>
{/if}
<span bind:this={tooltip} id={`${id}-tooltip`} role="tooltip" popover="manual"
  class="lf-action-tooltip" data-visible={visible} aria-hidden={!visible}
  onpointerenter={()=>{clearTimeout(leaveTimer);hovered=false;tooltipHovered=true;}}
  onpointerleave={()=>{tooltipHovered=false;leave();}}>{label}</span>

<style>
  .lf-icon-action{display:inline-grid;place-items:center;flex:0 0 44px;box-sizing:border-box;
    width:44px;min-width:44px;min-height:44px;height:44px;padding:0;vertical-align:middle;
    border:1px solid var(--lf-color-border,var(--admin-border));border-radius:var(--lf-radius,var(--admin-radius,4px));
    background:var(--lf-color-surface,var(--admin-surface));color:var(--lf-color-text,var(--admin-text));
    cursor:pointer;text-decoration:none;touch-action:manipulation}
  .lf-icon-action:not([aria-disabled=true]):hover{border-color:var(--lf-color-accent,var(--admin-accent));background:var(--lf-accent-wash,var(--admin-tint))}
  .lf-icon-action:focus-visible{outline:3px solid var(--lf-color-accent,var(--admin-accent));outline-offset:3px}
  .lf-icon-action[data-row-action=delete]{color:var(--admin-error-ink,var(--lf-color-text))}
  .lf-icon-action[aria-disabled=true]{opacity:.58;cursor:default}
  /* The 44px button remains the pointer and keyboard target. Only its visible
     face and glyph shrink in staff workspaces, including in narrow rosters. */
  :global(.admin-app) .lf-icon-action[data-row-action]{
    display:inline-grid;padding:0;border:0;background:transparent;outline-offset:-3px}
  :global(.admin-app) .lf-icon-action::before{
    content:'';grid-area:1/1;box-sizing:border-box;width:32px;height:32px;
    border:1px solid var(--admin-border);border-radius:var(--admin-radius);background:var(--admin-surface)}
  :global(.admin-app) .lf-icon-action > :global(svg){grid-area:1/1;width:18px;height:18px}
  :global(.admin-app) .lf-icon-action.admin-primary{color:var(--admin-accent)}
  :global(.admin-app) .lf-icon-action:not([aria-disabled=true]):hover::before,
  :global(.admin-app) .lf-icon-action:focus-visible::before{
    border-color:var(--admin-accent);background:var(--admin-tint)}
  .lf-action-tooltip{display:none;position:fixed;inset:auto;margin:0;box-sizing:border-box;
    width:max-content;max-width:min(22rem,var(--action-available-width,calc(100vw - 16px)));padding:8px 12px;
    border:1px solid var(--lf-color-border,var(--admin-border));border-radius:var(--lf-radius,var(--admin-radius,4px));
    background:var(--lf-color-surface,var(--admin-elevated));color:var(--lf-color-text,var(--admin-text));
    font:600 .8125rem/1.4 var(--club-font-body);overflow-wrap:anywhere;white-space:normal;
    box-shadow:0 8px 24px color-mix(in srgb,var(--club-ink) 45%,transparent);overflow:auto;z-index:1000}
  .lf-action-tooltip:popover-open{display:block}
</style>
