<div class="field" data-testid="launch-pitch" aria-hidden="true">
  <svg viewBox="0 0 400 680" fill="none" xmlns="http://www.w3.org/2000/svg">
    <defs>
      <pattern id="grass" patternUnits="userSpaceOnUse" width="400" height="80">
        <rect width="400" height="40" fill="#efffc8" opacity=".034"/>
      </pattern>
      <radialGradient id="turf">
        <stop stop-color="#213e27"/>
        <stop offset="1" stop-color="#101c16"/>
      </radialGradient>
      <radialGradient id="shade" cx="33%" cy="24%" r="76%">
        <stop stop-color="#fff" stop-opacity=".28"/>
        <stop offset=".5" stop-color="#fff" stop-opacity="0"/>
        <stop offset="1" stop-color="#0b1014" stop-opacity=".52"/>
      </radialGradient>
    </defs>
    <rect width="400" height="680" fill="url(#turf)"/>
    <rect width="400" height="680" fill="url(#grass)"/>
    <g class="lines" stroke="#f1deab" stroke-width="1.25">
      <path d="M18 45H382V635H18ZM18 340H382"/>
      <circle cx="200" cy="340" r="52"/>
      {#each [0,180] as angle}
        <g transform={'rotate('+angle+' 200 340)'}>
          <path d="M91 45V138H309V45M150 45V76H250V45M179 45V33H221V45M159 138A52 52 0 0 0 241 138"/>
          <path d="M18 54A9 9 0 0 0 27 45M373 45A9 9 0 0 0 382 54"/>
          <circle cx="200" cy="107" r="1.8" fill="#f1deab"/>
        </g>
      {/each}
    </g>
    <!-- Roll along the pitch independently of the unmodified club crest. -->
    <g class="travel" data-testid="launch-ball">
      <ellipse cx="1" cy="12" rx="14" ry="5" fill="#000" opacity=".48"/>
      <circle r="15" fill="#fcfcf5"/>
      <g class="spin" stroke="#14181d" fill="#14181d" stroke-linejoin="round">
        <path d="M0 -6 5.7 -1.9 3.5 4.9H-3.5L-5.7 -1.9Z"/>
        {#each [0,72,144,216,288] as angle}
          <path transform={'rotate('+angle+')'} d="M0 -6V-11M0 -11 -4 -13 -3 -14Q0 -15 3 -14L4 -13ZM4 -13 7 -10 11.1 -9.6" stroke-width=".75"/>
        {/each}
      </g>
      <circle r="15" fill="url(#shade)"/>
    </g>
  </svg>
</div>

<style>
  .field { position:absolute; inset:0; display:grid; place-items:center; background:radial-gradient(ellipse,#142218,transparent 76%); pointer-events:none; }
  svg { position:absolute; width:min(113vw,67vh); height:auto; mask-image:linear-gradient(transparent,#000 8% 92%,transparent),linear-gradient(to right,transparent,#000 7% 93%,transparent); mask-composite:intersect; }
  .lines { opacity:.48; }
  .travel { transform:translate(200px,500px); }
  @media(orientation:landscape) {
    svg { width:64vh; transform:rotate(-90deg); }
    .travel { transform:translate(100px,340px); }
  }
  @media(prefers-reduced-motion:no-preference) {
    .lines { animation:chalk 600ms ease-out both; }
    .travel { animation:pass 1.15s cubic-bezier(.16,.33,.72,1) infinite alternate; }
    .spin { animation:roll 1.15s cubic-bezier(.16,.33,.72,1) infinite alternate; }
  }
  @media(prefers-reduced-motion:no-preference) and (orientation:landscape) {
    .travel { animation-name:pass-wide; }
    .spin { animation-name:roll-wide; }
  }
  @keyframes chalk { from { opacity:0; } }
  @keyframes pass { from { transform:translate(12px,530px); } to { transform:translate(367px,480px); } }
  @keyframes roll { from { transform:rotate(0); } to { transform:rotate(1369deg); } }
  @keyframes pass-wide { from { transform:translate(72px,85px); } to { transform:translate(69px,595px); } }
  @keyframes roll-wide { from { transform:rotate(0); } to { transform:rotate(1948deg); } }
</style>
