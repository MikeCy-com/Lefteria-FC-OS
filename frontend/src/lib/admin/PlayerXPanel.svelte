<script lang="ts">
  import type {Snippet} from 'svelte';
  import type {WebAdminSession} from './controller.ts';
  import {page} from '$app/state';
  import PlayerXBrand from '../playerx/PlayerXBrand.svelte';
  import ZevMini from './ZevMini.svelte';
  import {hubOrganizationHint,trainingHubOrganizations} from './hub-workspace-access.ts';

  let {user,busy,onLogout,children}:{
    user:WebAdminSession['user'];busy:boolean;onLogout:()=>void;children:Snippet;
  }=$props();
  const owner=$derived(hubOrganizationHint(page.url.searchParams,trainingHubOrganizations(user)));
  const home=$derived('/admin/playerx'+(owner?'?organization_id='+owner:''));
</script>

<div class="playerx-admin playerx-surface" data-testid="playerx-control-panel">
  <a class="admin-skip" href="#playerx-panel">Μετάβαση στο περιεχόμενο</a>
  <header>
    <a href={home} aria-label="PlayerX · Πίνακας σχολής"><PlayerXBrand variant="header" alt=""/></a>
    <nav aria-label="Διαχείριση PlayerX">
      <ZevMini/>
      {#if user.role!=='school_manager'}
        <a href="/admin">ΛΕΥΤΕΡΙΑ FC OS</a>
      {/if}
      <a href="/admin/profile#security">Λογαριασμός</a>
      <button type="button" disabled={busy} onclick={onLogout}>Έξοδος</button>
    </nav>
  </header>
  <main class="admin-content" id="playerx-panel" tabindex="-1">{@render children()}</main>
</div>

<style>
  .playerx-admin{min-height:100dvh;color:var(--admin-text);background:var(--admin-canvas)}
  header,nav{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
  header{padding:4px clamp(16px,4vw,60px);justify-content:space-between;border-bottom:1px solid var(--admin-line);background:var(--playerx-black);row-gap:0}
  nav a:hover{color:var(--admin-gold)}
  a,button{display:inline-flex;align-items:center;min-height:44px;text-decoration:none;color:var(--admin-text);font-size:1rem}
  button{font-family:inherit;cursor:pointer;background:var(--admin-soft);border:1px solid var(--admin-border);border-radius:var(--admin-radius);padding:8px 14px}
  main.admin-content{padding:clamp(16px,2.5vw,36px) clamp(16px,4vw,60px);max-width:none;min-width:0;margin:0}
  @media(max-width:767px){nav{gap:8px}nav a,button{font-size:.875rem}}
</style>
