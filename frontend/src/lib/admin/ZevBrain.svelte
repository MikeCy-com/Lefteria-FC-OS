<script lang="ts">
  import {onMount} from 'svelte';
  import {brainScene,paintBrain,paintSignals,type Activity} from './zev-neural.ts';
  import type {VoicePhase} from './zev-voice.ts';

  let {phase,activity='idle',mini=false}:{phase:VoicePhase;activity?:Activity;mini?:boolean}=$props();
  const scene=$derived(brainScene(phase,activity));
  let cortex:HTMLCanvasElement,signals:HTMLCanvasElement,stage:HTMLDivElement;
  let refresh: (state:ReturnType<typeof brainScene>)=>void=()=>{};
  $effect(()=>{refresh(scene);});
  onMount(()=>{
    const base=cortex.getContext('2d'),overlay=signals.getContext('2d');
    if(!base||!overlay)return;
    const motion=window.matchMedia('(prefers-reduced-motion: reduce)');
    let frame=0,last=0,visible=true,span=0;
    let hubs:ReturnType<typeof paintBrain>=[];
    const render=(now:number)=>{
      overlay.clearRect(-span,-128,span*2,256);
      if(hubs.length)paintSignals(overlay,hubs,scene,motion.matches?0:now/1000);
    };
    const animate=(now:number)=>{
      if(now-last>=40){render(now);last=now;}
      frame=requestAnimationFrame(animate);
    };
    const update=()=>{
      cancelAnimationFrame(frame);
      if(!visible||document.hidden)return;
      render(performance.now());
      // The idle illustration is static. Motion only accompanies a real local
      // request/voice lifecycle; background facts have their own DOM controls.
      if(!motion.matches&&scene!=='idle'&&scene!=='review'&&scene!=='error')frame=requestAnimationFrame(animate);
    };
    refresh=update;
    const resize=()=>{
      const ratio=Math.min(2,window.devicePixelRatio||1);
      const width=Math.round(stage.clientWidth*ratio),height=Math.round(stage.clientHeight*ratio);
      if(!width||!height)return;
      const scale=Math.min(width/286,height/232);
      span=width/(2*scale);
      for(const pen of [base,overlay]){
        pen.canvas.width=width;pen.canvas.height=height;
        pen.setTransform(scale,0,0,scale,width/2,height/2);
      }
      hubs=paintBrain(base,span);update();
    };
    const bounds=new ResizeObserver(resize);
    const view=new IntersectionObserver(([entry])=>{visible=entry.isIntersecting;update();});
    bounds.observe(stage);view.observe(stage);
    motion.addEventListener('change',update);
    document.addEventListener('visibilitychange',update);
    return ()=>{
      cancelAnimationFrame(frame);bounds.disconnect();view.disconnect();
      motion.removeEventListener('change',update);
      document.removeEventListener('visibilitychange',update);
    };
  });
</script>

<div class="field" class:mini bind:this={stage} data-phase={phase} data-scene={scene}
  data-testid={mini?'zev-mini-brain':'zev-brain'} aria-hidden="true">
  <canvas bind:this={cortex}></canvas>
  <canvas bind:this={signals}></canvas>
</div>

<style>
  .field {
    position:relative; isolation:isolate; width:100%; min-width:0; overflow:clip;
    height:clamp(195px,40dvh,530px);
    pointer-events:none;
  }
  canvas { position:absolute; inset:0; width:100%; height:100%; }
  .field.mini{width:40px;height:40px}
  @media(max-width:600px){
    .field { height:clamp(186px,min(40dvh,72vw),380px); }
  }
</style>
