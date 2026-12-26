<script lang="ts">
  let { number }: { number: number | string } = $props();
</script>

<!-- A diagram for a published squad number when a portrait is absent. -->
<svg viewBox="0 0 220 240" class="kit" aria-hidden="true" focusable="false">
  <path class="fabric" d="M80 20 48 32 7 85 43 111 57 94 52 217Q110 228 168 217L163 94 177 111 213 85 172 32 140 20Q110 38 80 20Z"/>
  <path class="inset" d="M62 50 80 65 79 218 55 215 60 93ZM158 50 140 65 141 218 165 215 160 93Z"/>
  <path class="trim" d="M80 20Q110 38 140 20L147 23Q110 52 73 23ZM9 83 44 108 49 102 14 77ZM211 83 176 108 171 102 206 77Z"/>
  <path class="seams" d="M64 37 58 92M156 37 162 92M55 208Q110 216 165 208"/>
  <path class="trim" d="M98 58h6l-4 10h-6zm9 0h6l-4 10h-6zm9 0h6l-4 10h-6z"/>
  <text x="110" y="169" text-anchor="middle" class:wide={String(number).length > 2}>{number}</text>
</svg>

<style>
  .kit {display:block;width:88%;height:88%;margin:auto;color:var(--lf-color-accent)}
  .fabric {fill:var(--lf-color-bg);stroke:var(--lf-color-border);stroke-width:2}
  .inset {fill:var(--lf-color-surface)}
  .trim {fill:currentColor}
  .seams {fill:none;stroke:var(--lf-color-border);stroke-width:1.5}
  text {fill:currentColor;font:800 110px var(--club-display);letter-spacing:-.03em}
  text.wide {font-size:70px}
</style>
