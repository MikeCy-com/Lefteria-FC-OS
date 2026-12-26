<script lang="ts">
  import {untrack,type Snippet} from 'svelte';
  import {on} from 'svelte/events';
  import {page} from '$app/state';
  import IconAction from './IconAction.svelte';
  import {placeActionSurface,actionSurfaceGeometry} from './action-surface.ts';

  let {label,primary,more,context='',disabled=false}:{
    label:string;primary?:Snippet;more?:Snippet;context?:string;disabled?:boolean;
  }=$props();
  const id=$props.id();
  let container=$state<HTMLDivElement>(),surface=$state<HTMLDivElement>();
  let trigger=$state<{focus:()=>void;element:()=>HTMLElement|undefined}>();
  let opened=$state(false),hasMore=$state(false);
  let previousContext:string|undefined;
  let placedGeometry:string|undefined;
  let lastMenuFocus:HTMLElement|null=null;

  function close(restore=false){
    opened=false;placedGeometry=undefined;lastMenuFocus=null;surface?.hidePopover?.();
    if(restore&&trigger?.element()?.isConnected)trigger.focus();
  }
  function focusRow(){
    const candidates=[...(container?.querySelectorAll<HTMLElement>('[data-row-action]:not([data-record-actions-trigger])')??[])];
    for(const element of candidates){
      if(!element.isConnected||element.matches(':disabled,[aria-disabled="true"]')||
        element.closest('[hidden],[inert]'))continue;
      element.focus({preventScroll:true});
      if(document.activeElement===element)return;
    }
    container?.focus({preventScroll:true});
  }
  function controls(){
    return [...(surface?.querySelectorAll<HTMLElement>('button,a[href],input,select,textarea,[tabindex="0"]')??[])]
      .filter(el=>!el.closest('[hidden]')&&!el.matches(':disabled,[aria-disabled="true"]'));
  }
  function geometry(){
    const anchor=trigger?.element();return anchor?actionSurfaceGeometry(anchor):'';
  }
  function position(){
    const anchor=trigger?.element();if(!anchor||!surface)return;
    placeActionSurface(anchor,surface);
    placedGeometry=geometry();
  }
  function toggle(last=false){
    if(opened){close(true);return;}
    if(disabled||!hasMore||!surface)return;
    // The snippet is already mounted. Open synchronously so a queued native
    // closed event cannot cancel a subsequent open while awaiting a render.
    surface.showPopover();
    opened=true;
    position();
    const options=controls();
    options[last?options.length-1:0]?.focus();
  }
  function triggerKey(event:KeyboardEvent){
    if(event.altKey||event.ctrlKey||event.metaKey||event.shiftKey||event.isComposing)return;
    if(event.key!=='ArrowDown'&&event.key!=='ArrowUp')return;
    event.preventDefault();
    if(!opened)toggle(event.key==='ArrowUp');
  }
  function key(event:KeyboardEvent){
    if(!opened||event.isComposing)return;
    if(event.key==='Escape'){event.preventDefault();event.stopPropagation();close(true);return;}
    // Ordinary labelled controls retain native Tab. Arrow keys are an optional convenience.
    if(!['ArrowDown','ArrowUp','Home','End'].includes(event.key)||event.altKey||event.ctrlKey||event.metaKey||event.shiftKey)return;
    const options=controls(),current=options.indexOf(document.activeElement as HTMLElement);
    if(current<0||!options.length||event.target instanceof HTMLInputElement||event.target instanceof HTMLTextAreaElement||event.target instanceof HTMLSelectElement)return;
    event.preventDefault();
    const index=event.key==='Home'?0:event.key==='End'?options.length-1:
      event.key==='ArrowDown'?(current+1)%options.length:(current+options.length-1)%options.length;
    options[index]?.focus();
  }
  function select(event:MouseEvent){
    const target=event.target instanceof Element?event.target.closest('button,a[href]'):null;
    if(!target||target.matches(':disabled,[aria-disabled="true"]'))return;
    // Let the caller's delegated handler finish at its own Svelte root before closing.
    // Do not stop propagation here: snippets can belong to a different component root.
    // Do not steal focus from a dialog opened by that callback.
    queueMicrotask(()=>close(surface?.contains(document.activeElement)??false));
  }
  $effect(()=>{
    if(!surface)return;
    // Delegate only from native child controls. Svelte's on() preserves child callback order.
    const offClick=on(surface,'click',select),offKey=on(surface,'keydown',key);
    const offFocus=on(surface,'focusin',event=>{
      if(event.target instanceof HTMLElement)lastMenuFocus=event.target;
    });
    return ()=>{offClick();offKey();offFocus();};
  });
  $effect(()=>{
    if(!surface)return;
    const inspect=()=>{
      const available=controls();
      const nextHasMore=available.length>0;
      // The More trigger may hold keyboard focus while its popover is closed.
      // Move focus BEFORE Svelte removes it when the final option is disabled.
      const triggerHadFocus=document.activeElement===trigger?.element();
      hasMore=nextHasMore;
      if(!opened){
        if(!nextHasMore&&triggerHadFocus)focusRow();
        return;
      }
      // A change to a *different* option must not interrupt the user while
      // the currently focused action is still allowed.
      const focused=document.activeElement;
      // A focused native button loses focus synchronously on disable/removal,
      // before this observer runs. Remember the previously focused menu control,
      // but never recapture focus after intentional navigation to another target.
      const lostFromMenu=focused===document.body&&!!lastMenuFocus&&
        (!lastMenuFocus.isConnected||
          lastMenuFocus.matches(':disabled,[aria-disabled="true"]')||
          !!lastMenuFocus.closest('[hidden],[inert]'));
      const ownsFocus=surface?.contains(focused)||lostFromMenu;
      if(!hasMore){
        close(false);
        if(ownsFocus)focusRow();
        return;
      }
      if(ownsFocus&&!available.includes(focused as HTMLElement)){
        const next=available[0];
        next?.focus({preventScroll:true});
        if(document.activeElement!==next)focusRow();
      }
    };
    inspect();
    const observer=new MutationObserver(inspect);
    observer.observe(surface,{childList:true,subtree:true,attributes:true,attributeFilter:['disabled','aria-disabled','href','hidden','tabindex']});
    return ()=>observer.disconnect();
  });
  $effect(()=>{
    const key=`${page.url.href}|${context}`;
    if(key!==previousContext){previousContext=key;untrack(()=>close(false));}
  });
  $effect(()=>{if(disabled)untrack(()=>close(false));});
  $effect(()=>{
    if(!opened)return;
    const outside=(event:Event)=>{
      if(event.target instanceof Node&&!surface?.contains(event.target)&&!trigger?.element()?.contains(event.target))close(false);
    };
    const reposition=(event:Event)=>{
      if(event.target instanceof Node&&surface?.contains(event.target))return;
      // Focusing/clicking a scrolled-into-view trigger can queue its scroll event
      // until after opening. Only movement since placement invalidates this menu.
      if(placedGeometry!==geometry())close(false);
    };
    document.addEventListener('pointerdown',outside,true);document.addEventListener('focusin',outside);
    window.addEventListener('resize',reposition);window.addEventListener('scroll',reposition,true);
    window.visualViewport?.addEventListener('resize',reposition);
    window.visualViewport?.addEventListener('scroll',reposition);
    return ()=>{
      document.removeEventListener('pointerdown',outside,true);document.removeEventListener('focusin',outside);
      window.removeEventListener('resize',reposition);window.removeEventListener('scroll',reposition,true);
      window.visualViewport?.removeEventListener('resize',reposition);
      window.visualViewport?.removeEventListener('scroll',reposition);
    };
  });
</script>

<div bind:this={container} class="lf-record-actions" role="group" aria-label={label} tabindex="-1" data-record-actions>
  {@render primary?.()}
  {#if more}
    {#if hasMore}
      <IconAction bind:this={trigger} action="more" label="Περισσότερες ενέργειες"
        aria-label={`Περισσότερες ενέργειες: ${label}`} aria-expanded={opened} aria-controls={`${id}-more`}
        {disabled} tooltipHidden={opened} onclick={()=>void toggle()} onkeydown={triggerKey} data-record-actions-trigger/>
    {/if}
    <div bind:this={surface} id={`${id}-more`} class="lf-record-actions-more" role="group" aria-label={label}
      popover="auto" data-open={opened} data-record-actions-more
      ontoggle={()=>{opened=surface?.matches(':popover-open')??false;}}>
      {@render more()}
    </div>
  {/if}
</div>

<style>
  .lf-record-actions{display:flex;align-items:center;justify-content:flex-end;flex-wrap:wrap;gap:6px;min-width:0}
  :global(.admin-app) .lf-record-actions{gap:0}
  .lf-record-actions-more{display:none;position:fixed;inset:auto;margin:0;box-sizing:border-box;
    width:max-content;min-width:min(12rem,var(--action-available-width,calc(100vw - 16px)));max-width:min(21rem,var(--action-available-width,calc(100vw - 16px)));
    padding:4px;border:1px solid var(--admin-line,var(--lf-line,#414141));
    border-radius:var(--admin-radius,var(--lf-radius,4px));
    background:var(--admin-elevated,var(--lf-elevated,#1c1c1c));color:var(--admin-text,var(--lf-text,#fff));
    box-shadow:0 8px 24px #0005;overflow:auto;overscroll-behavior:contain;z-index:999}
  .lf-record-actions-more:popover-open{display:grid;gap:2px}
  .lf-record-actions-more :global(button),.lf-record-actions-more :global(a){display:flex;align-items:center;
    justify-content:flex-start;gap:8px;box-sizing:border-box;width:100%;min-width:0;min-height:44px;padding:8px 12px;text-align:start;white-space:normal;
    overflow-wrap:anywhere;font:500 .875rem/1.35 var(--club-font-body);text-decoration:none;
    border:1px solid transparent;border-radius:var(--lf-radius,var(--admin-radius,4px));
    background:transparent;color:inherit;cursor:pointer}
  .lf-record-actions-more :global(:is(button,a):not(:disabled):hover){border-color:var(--lf-color-border,var(--admin-border));background:var(--lf-accent-wash,var(--admin-tint))}
  .lf-record-actions-more :global(:focus-visible){outline:2px solid var(--lf-color-accent,var(--admin-accent));outline-offset:-2px}
  .lf-record-actions-more :global(:is(button,a)[data-danger]:not([data-danger=false])){
    color:var(--admin-error-ink,#ffb7b2);background:var(--admin-error-fill,#331e1e)}
  .lf-record-actions-more :global(:is(button,a):is(:disabled,[aria-disabled=true])){opacity:.55;cursor:default}
  .lf-record-actions-more :global(:is(button,a):not(:disabled):active){background:var(--admin-tint,var(--lf-accent-wash))}
  @media (prefers-reduced-motion:no-preference){
    .lf-record-actions-more:popover-open{animation:show-options .12s ease-out}
    @keyframes show-options{from{opacity:0;transform:translateY(3px)}}
  }
</style>
