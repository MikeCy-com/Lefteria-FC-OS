<script lang="ts">
  import {onMount} from 'svelte';
  import {goto} from '$app/navigation';
  import type {MobileAuthController} from '../controller.ts';
  import {publishedPlayerHref} from '../published-player.ts';
  import RecordActions from '../../public/RecordActions.svelte';
  import IconAction from '../../public/IconAction.svelte';
  let {controller}:{controller:MobileAuthController}=$props();
  type Link={player_id:string;name:string;linked:boolean};
  let links=$state<Link[]>([]),alive=false,busy=$state(false),error=$state(''),loading=$state(true);
  async function load(){
    loading=true;error='';
    try{
      const data=await controller.getFanSocialPlayerLinks();
      if(alive)links=data;
    }catch{if(alive){links=[];error='Οι συνδέσεις παικτών δεν φορτώθηκαν.';}}
    finally{if(alive)loading=false;}
  }
  async function view(row:Link){
    if(busy||loading)return;
    busy=true;error='';
    try{
      const href=await publishedPlayerHref(row.player_id);
      if(alive)await goto(href);
    }catch{if(alive)error='Το προφίλ δεν είναι διαθέσιμο αυτή τη στιγμή.';}
    finally{if(alive)busy=false;}
  }
  async function linkPlayer(row:Link){
    if(busy||loading||!links.includes(row))return;
    if(!window.confirm(row.linked?'Να αφαιρεθεί η σύνδεση του παίκτη με τις δημοσιεύσεις σου;':
      'Να συνδεθούν οι αναρτήσεις σου με το δημόσιο προφίλ παίκτη; Το κοινό κάθε ανάρτησης παραμένει όπως το επέλεξες.'))return;
    busy=true;error='';
    try{
      await controller.setFanSocialPlayerLink(row.player_id,!row.linked);
      if(alive)await load();
    }catch{if(alive){links=[];error='Η αλλαγή δεν επιβεβαιώθηκε. Ανανέωσε το προφίλ.';}}
    finally{if(alive)busy=false;}
  }
  onMount(()=>{alive=true;void load();return()=>{alive=false;};});
</script>

{#if links.length}
  <section class="player-link" aria-label="Σύνδεση προφίλ παίκτη">
    <h3>Το προφίλ μου ως παίκτης</h3>
    <p>Επίλεξε αν θέλεις να φαίνονται οι δημοσιεύσεις σου και από το επίσημο προφίλ σου στην πρώτη ομάδα.</p>
    {#each links as row (row.player_id)}
      <div>
        <span><strong>{row.name}</strong><small>{row.linked?'Συνδεδεμένο προφίλ':'Χωρίς σύνδεση δημοσιεύσεων'}</small></span>
        <RecordActions label={'Παίκτης '+row.name} context={JSON.stringify([$controller.user?.id,$controller.user?.role,row.player_id,row.linked])} disabled={busy||loading}>
          {#snippet primary()}
            <IconAction action="view" label="Προβολή προφίλ" disabled={busy||loading} onclick={()=>void view(row)}/>
          {/snippet}
          {#snippet more()}
            <button type="button" disabled={busy||loading} data-danger={row.linked||undefined} onclick={()=>void linkPlayer(row)}>
              {row.linked?'Αφαίρεση σύνδεσης':'Σύνδεση δημοσιεύσεων'}
            </button>
          {/snippet}
        </RecordActions>
      </div>
    {/each}
  </section>
{:else if loading}
  <p role="status">Φόρτωση συνδέσεων…</p>
{/if}
{#if error}<p role="status">{error}</p><button class="retry" disabled={busy||loading} onclick={()=>void load()}>Ανανέωση</button>{/if}
<style>
  .player-link{border-inline-start:3px solid var(--lf-accent);padding:16px;background:var(--lf-accent-wash);margin-block:12px}
  .player-link>div{display:flex;align-items:center;justify-content:space-between;gap:12px;padding-block:12px;border-top:1px solid var(--lf-line)}
  .player-link span{min-width:0;overflow-wrap:anywhere}
  h3,strong{font:700 22px/1.1 var(--lf-heading);margin:0}
  small{display:block;color:var(--lf-accent);margin-top:4px}
  p{color:var(--lf-muted);line-height:1.55;font-size:14px}
  .retry{min-height:44px;background:var(--lf-surface);border:1px solid var(--lf-line);color:var(--lf-accent)}
</style>
