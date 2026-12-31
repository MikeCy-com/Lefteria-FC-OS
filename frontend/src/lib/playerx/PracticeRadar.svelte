<script lang="ts">
  import type {PassingScenario} from '../mobile/football-iq-engine.ts';
  import type {FilmFrame} from '../mobile/football-iq-film.ts';
  import type {FootballCamera,FootballViewBasis} from '../mobile/football-iq-scene-types.ts';

  let {image,scenario,team,basis,camera,large,replay,live,active,target,shot,onAction,onFace}:{
    image:FilmFrame;scenario:PassingScenario;team:number[];basis:FootballViewBasis;camera:FootballCamera;
    large:boolean;replay:boolean;live:boolean;active:boolean;target?:number;shot:boolean;
    onAction:(key:string)=>void;onFace:()=>void;
  }=$props();
  const first=$derived(camera==='player');
  const owns=$derived(image.controlled===image.frame.carrier);
  const x=(value:number)=>value*100/scenario.width+'%';
  const y=(value:number)=>value*100/scenario.height+'%';
  const heading=$derived(Math.atan2(basis.forward.y,basis.forward.x));
  // Pointer input is captured on the pitch, including hold time and a second finger.
  // Synthetic clicks from the keyboard or assistive technology still get a tap.
  function activate(event:MouseEvent,key:string){if(event.detail===0)onAction(key);}
</script>

<div class="radar" class:first class:large class:replay class:resting={!live&&!replay}
  role="group" aria-label="Χάρτης γηπέδου" data-testid="practice-radar">
  <div class="map">
    <svg viewBox="0 0 3200 2100" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="20">
      <path d="M10 10H3190V2090H10Z M1600 10V2090 M10 470H530V1630H10 M3190 470H2670V1630H3190
        M10 700H218V1400H10 M3190 700H2982V1400H3190 M530 813a300 300 0 0 1 0 474 M2670 813a300 300 0 0 0 0 474"/>
      <circle cx="1600" cy="1050" r="290"/>
      <path stroke-width="42" stroke-linecap="round" d="M1600 1050h1 M380 1050h1 M2820 1050h1"/>
    </svg>
    <div class="home" aria-hidden="true"></div>
    <button class="goal" class:shot disabled={!active||!owns} data-radar-target={active&&owns?'goal':undefined}
      aria-label="Σουτ στην εστία" title="Σουτ στην εστία" onclick={e=>activate(e,'goal')}></button>
    {#each image.frame.actors as actor (actor.id)}
      {@const mine=actor.id===image.controlled}
      {@const hasBall=actor.id===image.frame.carrier}
      {@const label=mine?'Κοίτα την εστία':owns?'Πάσα στον #'+actor.id:hasBall?'Ζήτα πάσα':'Επίλεξε τον #'+actor.id}
      {#if team.includes(actor.id)}
        <button class="player" class:mine class:selected={!mine&&actor.id===target}
          style:left={x(actor.position.x)} style:top={y(actor.position.y)}
          disabled={mine?!first||!live:!active} data-radar-target={!mine&&active?actor.id:undefined}
          aria-label={mine&&(!first||!live)?'Παίκτης #'+actor.id:label} title={mine&&(!first||!live)?undefined:label}
          onclick={e=>{if(mine)onFace();else activate(e,String(actor.id));}}>
          {#if mine&&first}
            <i class="heading" aria-hidden="true" style:transform={'rotate('+heading+'rad)'}></i>
          {/if}
          <b class:hasBall>{actor.id}</b>
        </button>
      {:else}
        <i class="rival" aria-hidden="true" style:left={x(actor.position.x)} style:top={y(actor.position.y)}></i>
      {/if}
    {/each}
    {#if image.frame.carrier===null}
      <i class="ball" aria-hidden="true" style:left={x(image.frame.ball.x)} style:top={y(image.frame.ball.y)}></i>
    {/if}
  </div>
</div>

<style>
  .radar{
    --marker:17px;--hit:29px;
    position:absolute;right:14px;bottom:14px;padding:12px 17px;
    background:linear-gradient(125deg,#0d271dbf,#071d13a8);border:1px solid #ffffff47;
    border-radius:12px;box-shadow:0 2px 12px #0003;touch-action:none;user-select:none;
    color:#ffffffa8;overflow:hidden;
  }
  .map{width:clamp(170px,14.5vw,228px);aspect-ratio:32/21;position:relative;
    background:repeating-linear-gradient(90deg,#ffffff07 0 10%,transparent 10% 20%)}
  svg{position:absolute;inset:0;width:100%;height:100%;pointer-events:none}
  button{position:absolute;transform:translate(-50%,-50%);padding:0;margin:0;display:grid;place-items:center;
    border:none;outline-offset:0;border-radius:50%;box-sizing:border-box;background:none;
    color:var(--lf-on-accent);touch-action:none;opacity:1;cursor:pointer;-webkit-tap-highlight-color:transparent}
  button:disabled{opacity:1;cursor:default;pointer-events:none}
  button:focus-visible{outline:2px solid white}
  .home,.goal:before{display:block;width:6px;border:2px solid;border-radius:2px;box-sizing:border-box}
  .home{position:absolute;right:100%;height:25%;top:37.5%;border-right:none}
  .goal{left:100%;top:50%;height:max(25%,29px);width:28px;border-radius:4px;color:var(--lf-accent)}
  .goal:before{content:'';height:100%;width:9px;margin-left:7px;background:#3ffc1040;box-shadow:0 0 5px #1cff1c55}
  .goal.shot:before,.goal:enabled:hover:before{background:var(--lf-accent);color:white}
  .player{width:var(--hit);height:var(--hit)}
  b,.rival,.ball,.hasBall:after{border-radius:50%;box-sizing:border-box;box-shadow:0 1px 3px #0009;pointer-events:none}
  b{display:grid;place-items:center;position:relative;font:800 11px/1 var(--lf-body);background:#ffd33e;
    width:var(--marker);height:var(--marker);border:1px solid #362807}
  .mine b{background:var(--lf-accent);border-color:#06290a;box-shadow:0 0 0 1px #fff,0 1px 4px #000a}
  .selected b,.player:enabled:hover b{box-shadow:0 0 0 2px white,0 0 0 4px #0005}
  .rival,.ball{position:absolute;transform:translate(-50%,-50%)}
  .rival{width:calc(var(--marker) * .63);aspect-ratio:1;border:1px solid #fff9;background:#f64246}
  .heading{position:absolute;pointer-events:none;width:0;height:0}
  .heading:before,.heading:after{content:'';position:absolute;top:0;transform:translateY(-50%)}
  .heading:before{width:46px;height:53px;clip-path:polygon(0 50%,100% 0,100% 100%);background:linear-gradient(90deg,#d9ffbd99,transparent)}
  .heading:after{left:calc(var(--marker) * .65);border-block:4px solid transparent;border-left:7px solid white}
  .ball,.hasBall:after{width:8px;height:8px;background:white;border:1.5px solid #131f16}
  .hasBall:after{content:'';position:absolute;top:-4px;left:-4px}
  @container(max-width:740px){
    .radar{right:7px;bottom:7px;--marker:14px;--hit:24px;padding:10px 14px}
    .map{width:clamp(116px,32vw,150px)}
    b{font-size:10px}
    .radar:not(.first,.large),.resting{display:none}
  }
  @media(max-height:520px) and (orientation:landscape){
    .radar{right:8px;bottom:7px;--marker:14px;--hit:24px;padding:9px 14px}
    .map{width:clamp(112px,33dvh,154px)}
    b{font-size:10px}
    .radar:not(.large,.replay){bottom:54px}
    .radar:not(.first,.large),.resting{display:none}
  }
</style>
