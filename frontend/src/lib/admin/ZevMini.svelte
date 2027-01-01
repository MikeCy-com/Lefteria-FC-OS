<script module lang="ts">
  import {getContext,setContext} from 'svelte';
  import type {Activity} from './zev-neural.ts';
  import type {VoicePhase} from './zev-voice.ts';

  const workspace=Symbol('zev-workspace');
  // One instance per authenticated session. Only the assistant owns conversation data.
  export function provideZevDock(){
    const dock=$state({
      home:null as HTMLElement|null,button:null as HTMLButtonElement|null,
      open:false,phase:'idle' as VoicePhase,activity:'idle' as Activity,revision:0
    });
    return setContext(workspace,dock);
  }
  export function useZevDock(){
    return getContext<ReturnType<typeof provideZevDock>|undefined>(workspace);
  }
</script>

<script lang="ts">
  import {tick} from 'svelte';
  import ZevBrain from './ZevBrain.svelte';

  const dock=useZevDock();
  const status=$derived(dock?.phase==='speaking'?'Ο Zev μιλάει':dock?.phase==='listening'?'Ο Zev ακούει':
    dock?.activity==='review'?'Για έλεγχο':dock?.activity!=='idle'?'Σε εξέλιξη':'');
  const label=$derived((dock?.open?'Κλείσιμο Zev και διακοπή ακρόασης':
    'Άνοιγμα Zev με ακρόαση αν την έχεις ενεργοποιήσει')+(status?' · '+status:''));
  async function toggle(){
    if(!dock)return;
    dock.open=!dock.open;
    await tick();
    if(dock.open)document.getElementById('zev-mini-close')?.focus({preventScroll:true});
  }
</script>

{#if dock}
  <button type="button" class="mini" bind:this={dock.button} data-testid="zev-mini-toggle"
    aria-label={label} title={label} aria-expanded={dock.open} aria-controls="zev-mini-panel" onclick={toggle}>
    <ZevBrain mini phase={dock.phase} activity={dock.activity}/>
    {#if status}<span class:review={dock.activity==='review'} aria-hidden="true"></span>{/if}
  </button>
{/if}

<style>
  .mini {
    display:grid;place-items:center;position:relative;flex:none;width:44px;height:44px;padding:0;
    background:radial-gradient(ellipse,#22252a,#0c1015);border:1px solid var(--admin-border);
    border-radius:50%;cursor:pointer;
  }
  .mini:hover,.mini[aria-expanded=true]{border-color:var(--admin-gold)}
  .mini span{
    position:absolute;right:0;bottom:0;width:10px;height:10px;border-radius:50%;
    border:2px solid var(--admin-ink);background:#68e0e4;
  }
  .mini .review{background:var(--admin-gold)}
  @media(max-width:600px){
    :global(.admin-workspace):has(.mini) :global(.admin-brand span){display:none}
    :global(.admin-workspace):has(.mini) :global(.admin-brand img){display:block}
    :global(.admin-workspace):has(.mini) :global(.admin-navigation-toggle span){
      position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%);white-space:nowrap;
    }
  }
</style>
