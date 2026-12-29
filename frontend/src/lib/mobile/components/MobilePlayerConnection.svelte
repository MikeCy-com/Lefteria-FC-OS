<script lang="ts">
  import {onMount} from 'svelte';
  import {fanCreatorHref,type FanTarget} from '../fan-social.ts';
  import type {MobileAuthController} from '../controller.ts';
  import {confirmFollowChange} from '../fan-action-guards.ts';
  import type {SectionPlayer} from '../../public/sections-types';

  let {controller,player}:{controller:MobileAuthController;player:SectionPlayer}=$props();
  let current=$state<FanTarget|null>(null),loading=$state(true),failed=$state(false),busy=$state(false);
  let live=false;
  async function load(){
    loading=true;failed=false;current=null;
    try{
      const result=await controller.getFanSocialTargets('player','discover',player.name.trim().slice(0,64));
      // A display name is a search hint only. The authorized target has to match exactly.
      if(live) current=result.items.find(row=>row.kind==='player'&&row.id===player.id&&row.organization_id==='lefteria_fc')??null;
    }catch{if(live)failed=true;}
    finally{if(live)loading=false;}
  }
  async function follow(){
    if(!current||busy||!confirmFollowChange(current.relationship))return;
    busy=true;
    try{
      await controller.changeFanSocialFollow('player',current.id,current.relationship==='none'?'follow':'unfollow');
      if(live)await load();
    }catch{if(live){current=null;failed=true;}}
    finally{if(live)busy=false;}
  }
  onMount(()=>{live=true;void load();const resume=()=>{if(document.hidden)current=null;else if(!busy)void load();};
    document.addEventListener('visibilitychange',resume);
    return()=>{live=false;document.removeEventListener('visibilitychange',resume);};});
</script>

{#if current}
  <nav aria-label="Δημόσιο προφίλ παίκτη">
    {#if current.can_follow||current.relationship!=='none'}
      <button type="button" disabled={busy} aria-pressed={current.relationship==='active'} onclick={()=>void follow()}>
        {current.relationship==='active'?'Ακολουθείς ✓':current.relationship==='pending'?'Ακύρωση αιτήματος':'Ακολούθησε'}
      </button>
    {/if}
    {#if current.member_id}<a href={fanCreatorHref(current.member_id)}>Δημοσιεύσεις παίκτη</a>{/if}
  </nav>
{:else if failed}
  <button type="button" onclick={()=>void load()}>Επαναφόρτωση επιλογών κοινότητας</button>
{:else if loading}<p role="status">Φόρτωση επιλογών κοινότητας…</p>{/if}
<style>
  nav{display:flex;flex-wrap:wrap;gap:8px}
  button,a{display:inline-flex;align-items:center;min-height:44px;background:var(--lf-accent);color:var(--lf-on-accent);border:1px solid var(--lf-accent);border-radius:var(--lf-radius);padding:8px 16px;font-weight:700;text-decoration:none}
  button[aria-pressed=true],a{background:var(--lf-bg);color:var(--lf-accent)}
  p{color:var(--lf-muted)}
</style>
