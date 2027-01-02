<script lang="ts">
  import type {Snippet} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import type {AdminAuthController,WebAdminSession} from './controller.ts';
  import {provideAdminInbox} from './admin-inbox.svelte.ts';
  import {provideZevDock} from './ZevMini.svelte';
  import AdminAssistant from './AdminAssistant.svelte';
  import CatreenHost from './CatreenHost.svelte';

  let {auth,user,children}:{auth:AdminAuthController;user:WebAdminSession['user'];children:Snippet}=$props();
  const dock=provideZevDock();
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
    if(dock.home&&dock.voiceActive)dock.open=true;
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
</style>
