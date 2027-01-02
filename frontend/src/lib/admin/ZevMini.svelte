<script module lang="ts">
  import {getContext,setContext} from 'svelte';
  import type {Activity} from './zev-neural.ts';
  import type {VoicePhase} from './zev-voice.ts';
  import type {CatreenPlayback} from './catreen-speech.ts';
  import type {CatreenStatus} from './catreen-runtime.ts';

  const workspace=Symbol('zev-workspace');
  // One instance per authenticated session. Only the assistant owns conversation data.
  export function provideZevDock(){
    const dock=$state({
      home:null as HTMLElement|null,avatarHome:null as HTMLElement|null,button:null as HTMLButtonElement|null,
      open:false,immersive:false,phase:'idle' as VoicePhase,activity:'idle' as Activity,revision:0,
      rendererStatus:'waiting' as CatreenStatus,rendererMessage:'',retryRenderer:undefined as (()=>void)|undefined,
      playback:{speaking:false,jaw:0} as CatreenPlayback,voiceActive:false,height:116,
      beforeOpen:undefined as (()=>void)|undefined
    });
    return setContext(workspace,dock);
  }
  export function useZevDock(){
    return getContext<ReturnType<typeof provideZevDock>|undefined>(workspace);
  }
</script>

<script lang="ts">
  let {beforeOpen}:{beforeOpen?:()=>void}=$props();
  const dock=useZevDock();
  $effect(()=>{if(!dock)return;dock.beforeOpen=beforeOpen;return()=>{if(dock.beforeOpen===beforeOpen)dock.beforeOpen=undefined;};});
</script>

{#if dock}
  <!-- The slot is replaced during navigation; the Unity renderer is owned by
       the authenticated layout and is moved here without being recreated. -->
  <div class="catreen-slot" bind:this={dock.avatarHome} data-testid="catreen-sidebar-slot"></div>
{/if}

<style>
  .catreen-slot{min-width:0;width:100%;min-height:110px}
  @media(max-width:1023px){.catreen-slot{min-height:76px}}
</style>
