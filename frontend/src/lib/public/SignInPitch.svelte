<div class="pitch" aria-hidden="true">
  <svg viewBox="0 0 480 640" fill="none" stroke="currentColor" stroke-width="1.3">
    <path d="M22 18H458V622H22ZM22 320H458"/>
    <circle cx="240" cy="320" r="115"/>
    {#each [0,180] as angle}
      <g transform={'rotate('+angle+' 240 320)'}>
        <path d="M108 18V122H372V18M178 18V58H302V18M190 122Q240 172 290 122"/>
        <path d="M22 34A16 16 0 0 0 38 18M442 18A16 16 0 0 0 458 34"/>
        <circle cx="240" cy="88" r="3" fill="currentColor"/>
      </g>
    {/each}
  </svg>
  <img class="crest" src="/mobile/club-logo.png" width="500" height="500" alt=""/>
</div>

<style>
  .pitch {
    position:absolute; inset:0; display:grid; place-items:center; isolation:isolate;
    background:repeating-linear-gradient(0deg,#ffffff03 0 10%,transparent 10% 20%),
      radial-gradient(ellipse at center,#372b14 0%,#181610 49%,var(--club-ink) 100%);
    color:var(--club-accent);
  }
  svg,img { position:absolute; width:100%; height:100%; object-fit:contain; }
  svg { opacity:.32; }
  .pitch img.crest { position:absolute; width:52%; height:39%; }
</style>
