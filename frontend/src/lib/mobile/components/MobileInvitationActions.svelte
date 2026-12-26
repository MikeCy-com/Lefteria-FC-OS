<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileRole} from '../navigation.ts';
  import {canOpenPrivateChat} from '../invitation-actions.ts';
  let {controller,role,onOpen}:{
    controller:MobileAuthController;role:MobileRole;
    onOpen:()=>void|Promise<void>;
  }=$props();
  let count=$state<number|null>(null);
  let status=$state<'loading'|'ready'|'error'>('loading');
  let alive=false,request=0;
  async function refresh(){
    if(!alive)return;
    const marker=++request;
    count=null;status='loading';
    try{
      const result=role==='fan'?await controller.getPendingFamilyInvitationCount():
        canOpenPrivateChat(role)?await controller.getPendingPrivateInvitationCount():0;
      if(!alive||marker!==request)return;
      if(!Number.isSafeInteger(result)||result<0||result>(role==='fan'?1:100))
        throw new Error('Invalid invitation count.');
      count=result;status='ready';
    }catch{if(alive&&marker===request){count=null;status='error';}}
  }
  onMount(()=>{
    alive=true;void refresh();
    function visibility(){
      if(document.visibilityState==='hidden'){request++;count=null;status='loading';}
      else void refresh();
    }
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;request++;document.removeEventListener('visibilitychange',visibility);};
  });
</script>
{#if role==='fan'||canOpenPrivateChat(role)}
  <section class="invitation-actions" class:pending={!!count} aria-label="Εκκρεμείς προσκλήσεις" data-testid="mobile-invitation-actions">
    <header>
      <h2>{role==='fan'?'Οικογενειακές προσκλήσεις':'Προσκλήσεις συνομιλίας'}</h2>
    <ContextHint label="Πώς μετρούν οι προσκλήσεις" context={role} text="Δεν προσμετρώνται στις μη αναγνωσμένες ανακοινώσεις ή μηνύματα."/>
      <button type="button" class="refresh" aria-label="Ανανέωση προσκλήσεων" disabled={status==='loading'} onclick={()=>void refresh()}><MobileIcon name="refresh" size={17}/></button>
    </header>
    {#if status==='loading'}<p role="status">Έλεγχος προσκλήσεων…</p>
    {:else if status==='error'}<p role="alert">Οι προσκλήσεις δεν επαληθεύτηκαν.</p>
    {:else}<p class="count" role="status"><strong>{count}</strong> {count===1?'εκκρεμής πρόσκληση':'εκκρεμείς προσκλήσεις'} προς αποδοχή ή απόρριψη.</p>{/if}
    <button class="destination" type="button" onclick={()=>void onOpen()}>
      {role==='fan'?'Οικογενειακές συνδέσεις στο προφίλ':'Ιδιωτικές συνομιλίες'} <MobileIcon name="arrow" size={18}/>
    </button>
    </section>
{/if}
<style>
  .invitation-actions{padding:14px;border:1px solid var(--lf-line);border-radius:2px;background:var(--lf-surface);color:var(--lf-text);font-family:var(--lf-body)}
  .pending{border-inline-start:3px solid var(--lf-gold)}
  header,.destination,.count{display:flex;justify-content:space-between;align-items:center;gap:10px}
  header{gap:4px}
  h2{min-width:0;overflow-wrap:anywhere;flex:1;font:700 20px/1.2 var(--lf-heading);margin:0}
  p{font-size:14px;line-height:1.45;margin:10px 0}
  .count{justify-content:start}
  strong{min-width:36px;text-align:center;padding:5px;background:var(--lf-elevated);font:700 21px/1.15 var(--lf-heading);font-variant-numeric:tabular-nums}
  .pending strong{background:var(--lf-accent);color:var(--lf-on-accent)}
  button{min-height:44px;padding:8px 10px;border:1px solid var(--lf-line);background:var(--lf-elevated);color:var(--lf-text);border-radius:2px;cursor:pointer}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.5;cursor:default}
  button:focus-visible{outline:2px solid var(--lf-gold);outline-offset:2px}
  .refresh{display:grid;place-items:center;flex:0 0 44px}
  .destination{width:100%;text-align:left;font-weight:700;color:var(--lf-gold-light)}
</style>
