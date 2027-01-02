<script lang="ts">
  import type {Snippet} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import {page} from '$app/state';
  import type {AdminAuthController,WebAdminSession} from './controller.ts';
  import {provideAdminInbox} from './admin-inbox.svelte.ts';
  import {provideZevDock} from './ZevMini.svelte';
  import AdminAssistant from './AdminAssistant.svelte';
  import CatreenHost from './CatreenHost.svelte';

  let {auth,user,children}:{auth:AdminAuthController;user:WebAdminSession['user'];children:Snippet}=$props();
  const dock=provideZevDock();
  const immersive=$derived(page.url.pathname==='/admin/zev');
  $effect(()=>{
    dock.immersive=immersive;
    if(immersive)dock.open=false;
    document.body.classList.toggle('catreen-immersive',immersive);
    return()=>document.body.classList.remove('catreen-immersive');
  });
  provideAdminInbox(()=>user);
  let surface:HTMLDivElement;
  let avatarSurface:HTMLDivElement;

  // Move the existing conversation into the full-page slot. Leaving the slot
  // returns it here without destroying pending tasks or reissuing commands.
  $effect(()=>{
    const target=dock.home;
    const origin=surface.parentElement;
    if(!target||!origin)return;
    target.append(surface);
    return ()=>{origin.append(surface);};
  });
  $effect(()=>{
    const target=dock.avatarHome,origin=avatarSurface.parentElement;
    if(!target||!origin)return;
    target.append(avatarSurface);
    return ()=>{origin.append(avatarSurface);};
  });
  function dismiss(){dock.open=false;}
  function close(){
    dismiss();
    dock.button?.focus({preventScroll:true});
  }
  function escape(event:KeyboardEvent){
    if(dock.open&&event.key==='Escape'&&!event.defaultPrevented&&!document.querySelector('dialog[open]'))close();
  }
  function focusChanged(event:FocusEvent){
    const target=event.target;
    if(!dock.open||!(target instanceof Element)||target===dock.button||surface.contains(target))return;
    // An unrelated dialog or header popover must not cover an active mic.
    if(target.closest('dialog[open]:not(.admin-drawer),.admin-actions'))dismiss();
  }
  beforeNavigate(navigation=>{
    const path=navigation.to?.url.pathname;
    if(navigation.willUnload||!path?.startsWith('/admin')||/^\/admin\/(?:login|pos\/terminal|social)\/?$/.test(path??'')){
      dismiss();return;
    }
    // Keep an existing authorized conversation through an internal page change.
    // Navigation itself never starts recording, dispatches or repeats a greeting.
    if(path!=='/admin/zev'&&(dock.home||dock.immersive)&&dock.voiceActive)dock.open=true;
  });
</script>

<svelte:document onvisibilitychange={()=>{if(document.hidden)dismiss();}}/>
<svelte:window onpagehide={dismiss} onkeydown={escape} onfocusin={focusChanged}/>
{@render children()}
<div class="avatar-origin" hidden={!dock.avatarHome}><div bind:this={avatarSurface}><CatreenHost/></div></div>
<aside id="zev-mini-panel" data-testid="zev-mini-panel" aria-label="Συνομιλία με την Catreen"
  style:--catreen-dock-height={dock.height+'px'}
  hidden={!!dock.home||!dock.open}>
  <div bind:this={surface}>
    <AdminAssistant {user} zevAuth={auth} onChange={()=>dock.revision++} onDenied={()=>void auth.bootstrap()}
      onClose={close}/>
  </div>
</aside>

<style>
  aside {
    position:fixed;inset-block-end:12px;inset-inline-start:calc(var(--admin-nav-width) + 12px);
    width:min(440px,calc(100vw - 20px));max-height:calc(100dvh - var(--admin-header-height) - 20px);
    overflow:auto;overscroll-behavior:contain;z-index:45;border-radius:20px;
    box-shadow:0 12px 42px #0009;background:var(--admin-ink);
  }
  aside[hidden]{display:none}
  .avatar-origin[hidden]{display:none}
  @media(max-width:1023px){aside{inset-inline-start:10px;inset-block-end:calc(var(--catreen-dock-height) + 24px);
    max-height:calc(100dvh - var(--admin-header-height) - var(--catreen-dock-height) - 40px)}}
  @media print{aside{display:none}}

  :global(body.catreen-immersive) { overflow:hidden; }
  :global(body.catreen-immersive .admin-brand),
  :global(body.catreen-immersive .admin-header),
  :global(body.catreen-immersive .admin-content),
  :global(body.catreen-immersive .admin-skip) { display:none !important; }
  :global(body.catreen-immersive .admin-workspace-body) { display:block !important; min-height:100dvh; }
  :global(body.catreen-immersive .admin-navigation-rail) {
    position:fixed !important; inset:0 !important; width:100vw !important; height:100dvh !important;
    padding:0 !important; margin:0 !important; border:0 !important; background:#090a0b !important;
    z-index:20 !important; display:block !important;
  }
  :global(body.catreen-immersive .admin-navigation-rail > nav) { display:none !important; }
  :global(body.catreen-immersive .admin-navigation-rail > .catreen-slot) {
    position:absolute !important; inset:0 !important; width:100% !important; height:100% !important;
    min-height:100dvh !important; padding:0 !important; border:0 !important; border-radius:0 !important;
    box-shadow:none !important; background:#090a0b !important;
  }
  :global(body.catreen-immersive .catreen) {
    position:absolute !important; inset:0 !important; display:block !important; width:100% !important;
    height:100% !important; padding:0 !important; border:0 !important; border-radius:0 !important;
    background:radial-gradient(ellipse at 50% 80%,#24221d 0%,#101112 48%,#08090a 100%) !important;
  }
  :global(body.catreen-immersive .catreen .stage),
  :global(body.catreen-immersive .catreen.ready .stage) { width:100% !important; height:100% !important; border-radius:0 !important; }
  :global(body.catreen-immersive .catreen canvas) { width:100% !important; height:100% !important; }
  :global(body.catreen-immersive .catreen .content),
  :global(body.catreen-immersive .catreen .identity),
  :global(body.catreen-immersive .catreen .model-status),
  :global(body.catreen-immersive .catreen .team-link),
  :global(body.catreen-immersive .catreen .retry),
  :global(body.catreen-immersive .catreen .unload),
  :global(body.catreen-immersive .catreen .talk) { display:none !important; }
  :global(body.catreen-immersive .catreen-text-fallback) {
    position:fixed; z-index:80; top:16px; right:18px; width:42px; height:42px;
    display:grid; place-items:center; border:1px solid #ffffff35; border-radius:50%;
    color:#fff; background:#17191dcc; backdrop-filter:blur(12px); cursor:pointer;
  }
  :global(body.catreen-immersive #zev-mini-panel) {
    z-index:90; top:68px; right:18px; bottom:auto; left:auto; width:min(440px,calc(100vw - 28px));
    max-height:calc(100dvh - 90px);
  }
  :global(body.catreen-immersive #zev-mini-panel[hidden]) { display:none !important; }
  @media(max-width:1023px) {
    :global(body.catreen-immersive .admin-navigation-rail > .catreen-slot) { min-height:100dvh !important; }
    :global(body.catreen-immersive .catreen-text-fallback) { top:12px; right:12px; }
    :global(body.catreen-immersive #zev-mini-panel) { top:62px; right:10px; left:10px; width:auto; }
  }

</style>
