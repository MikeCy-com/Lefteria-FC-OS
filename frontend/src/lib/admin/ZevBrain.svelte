<script lang="ts">
  import type {VoicePhase} from './zev-voice.ts';

  let {phase}:{phase:VoicePhase}=$props();
  const nodes=[[38,19],[45,31],[29,34],[37,44],[23,50],[46,54],[34,62],[44,70]];
</script>

<svg viewBox="0 0 110 90" width="110" height="90" aria-hidden="true" focusable="false"
  data-phase={phase} fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round">
  <g class="orbits">
    <ellipse cx="55" cy="45" rx="52" ry="15" transform="rotate(-15 55 45)"/>
    <ellipse cx="55" cy="45" rx="49" ry="13" transform="rotate(19 55 45)"/>
  </g>
  <g class="cortex">
    {#each [1,-1] as side}
      <g transform={side===1?undefined:'translate(110 0) scale(-1 1)'}>
        <path class="lobe" d="M53 19C53 9 40 8 36 16Q24 16 24 28Q13 33 18 44
          C10 53 18 63 26 64Q27 75 38 74C44 84 53 78 53 70Z"/>
        <path class="mesh" d="M53 19L45 31L38 19L24 28L29 34L18 44L23 50L26 64L34 62L38 74
          M38 19L29 34L45 31L37 44L29 34L23 50L34 62L37 44L46 54L34 62L44 70L53 64
          M53 38L45 31L46 54L53 49M37 44L53 38M23 50L37 44M46 54L44 70"/>
        <path class="folds" d="M36 16Q44 21 38 26M24 28Q34 25 32 35M18 44Q25 37 33 43
          M26 64Q20 54 30 51T39 38Q38 30 45 31T53 25M53 46Q43 45 45 54T38 65Q33 68 38 74"/>
        <g class="nodes">
          {#each nodes as [x,y]}
            <circle cx={x} cy={y} r="1.6"/>
          {/each}
        </g>
      </g>
    {/each}
  </g>
  <g class="signals">
    <ellipse cx="55" cy="45" rx="52" ry="15" transform="rotate(-15 55 45)" pathLength="100"/>
    <ellipse cx="55" cy="45" rx="49" ry="13" transform="rotate(19 55 45)" pathLength="100"/>
  </g>
</svg>

<style>
  svg{display:block;flex:none;max-width:100%;height:auto;color:var(--admin-info-ink);--cycle:10s;pointer-events:none}
  svg[data-phase="listening"]{color:var(--admin-success-ink);--cycle:4s}
  svg[data-phase="processing"]{color:var(--admin-gold);--cycle:1.9s}
  svg[data-phase="speaking"]{color:var(--admin-info-ink);--cycle:3s}
  svg[data-phase="review"]{color:var(--admin-warning-ink)}
  svg[data-phase="error"]{color:var(--admin-error-ink)}
  .orbits{opacity:.42;stroke-width:.8}
  .lobe{fill:var(--admin-ink);fill-opacity:.88;stroke-width:1.4}
  .mesh{opacity:.45;stroke-width:.7}
  .folds{opacity:.8;stroke-width:1.2}
  .nodes{fill:var(--admin-text);stroke-width:.7;filter:drop-shadow(0 0 2px currentColor)}
  .signals{stroke-width:2;stroke-dasharray:1 49}
  .signals ellipse:last-child{stroke-dashoffset:19}
  @media (prefers-reduced-motion:no-preference){
    svg:not([data-phase="error"],[data-phase="review"]) .signals ellipse{
      animation-name:orbit;animation-duration:var(--cycle);animation-timing-function:linear;animation-iteration-count:infinite
    }
    .signals ellipse:last-child{animation-direction:reverse;animation-delay:-.8s}
    [data-phase="listening"] .nodes{animation:pulse 1.4s ease-in-out infinite alternate}
    [data-phase="speaking"] .cortex{transform-origin:center;animation:speak .46s ease-in-out infinite alternate}
  }
  @keyframes orbit{from{stroke-dashoffset:0}to{stroke-dashoffset:-100}}
  @keyframes pulse{from{opacity:.45}to{opacity:1}}
  @keyframes speak{to{transform:scale(1.045)}}
</style>
