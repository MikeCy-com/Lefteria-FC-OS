<script lang="ts">
  import type {AchievementCode} from '../matchday.ts';
  let {code,size=64}:{code:AchievementCode;size?:number}=$props();
  const colors:Record<AchievementCode,string>={mvp:'#f9ce70',first_goal:'#8ee0c3',brace:'#95d8ff',hat_trick:'#ffad75',four_goals:'#e7b6ff',first_assist:'#8bd7fc',playmaker:'#c2b3ff',training_week:'#7ee2bd',training_month:'#9bc9ff',training_season:'#f8d477',match_month:'#ffb38f',match_season:'#b0dc9a'};
  const accent=$derived(colors[code]);
</script>
<svg width={size} height={size} viewBox="0 0 64 64" aria-hidden="true" fill="none" stroke-linecap="round" stroke-linejoin="round">
  <path d="M32 3 55 15v31L32 61 9 46V15Z" fill="#17191d" stroke={accent} stroke-width="2"/>
  <path d="M32 8 50 18v25L32 55 14 43V18Z" fill={accent} fill-opacity=".12" stroke={accent} stroke-opacity=".35"/>
  <g stroke={accent} stroke-width="2.4">
    {#if code==='mvp'}
      <path d="M22 18h20v12a10 10 0 0 1-20 0Zm0 3h-7v5a9 9 0 0 0 8 9m19-14h7v5a9 9 0 0 1-8 9M32 40v8m-10 3h20"/>
      <path d="m32 22 2 4 5 .8-3.5 3.5.8 5-4.3-2.4-4.3 2.4.8-5-3.5-3.5 5-.8Z" fill={accent} stroke="none"/>
    {:else if code==='first_goal'}
      <path d="M19 18h26v27H19zm0 9h26m-26 9h26m-18-18v27m10-27v27" stroke-opacity=".45"/>
      <circle cx="32" cy="32" r="12" fill="#17191d"/><path d="m32 25 6 4-2 7h-8l-2-7Z" fill={accent}/><path d="m32 25 0-5m6 9 6-2m-8 9 4 5m-12-5-4 5m2-12-6-2"/>
    {:else if code==='brace'}
      {#each [23,41] as x}<circle cx={x} cy="30" r="9" fill="#17191d"/><path d={`M${x} 25l4 3-1 5h-6l-1-5Z`} fill={accent} stroke="none"/>{/each}
      <path d="M22 46h20M23 18l4-3m10 3 4-3"/>
    {:else if code==='hat_trick'}
      <path d="M20 31 16 19l11 6 5-12 5 12 11-6-4 12Z" fill={accent} fill-opacity=".35"/>
      {#each [21,32,43] as x}<circle cx={x} cy="40" r="4.3" fill={accent}/>{/each}
      <path d="M22 49h20"/>
    {:else if code==='four_goals'}
      <path d="m32 12 17 20-17 20-17-20Z" fill={accent} fill-opacity=".2"/>
      <path d="m34 21-12 15h18m-6-15v24" stroke-width="4"/>
      <path d="m19 17 2 3m24-3-2 3m-24 27 2-3m24 3-2-3"/>
    {:else if code==='first_assist'}
      <circle cx="21" cy="40" r="7"/><path d="M27 35c1-10 8-14 18-15m-7-5 9 5-6 8M18 40h6m-3-3v6"/>
    {:else if code==='playmaker'}
      <circle cx="32" cy="32" r="5" fill={accent}/>{#each [[18,20],[46,20],[32,49]] as p}<circle cx={p[0]} cy={p[1]} r="4"/><path d={`M32 32L${p[0]} ${p[1]}`}/>{/each}
    {:else if code==='training_week'}
      <path d="M18 19h28v29H18zM18 27h28m-21-12v8m14-8v8m-16 13 6 6 12-12"/>
    {:else if code==='training_month'}
      <path d="M18 18h28v31H18zM18 26h28m-21-12v8m14-8v8"/>
      {#each [23,32,41] as x}{#each [32,40] as y}<rect x={x-1.6} y={y-1.6} width="3.2" height="3.2" rx="1" fill={accent} stroke="none"/>{/each}{/each}
    {:else if code==='training_season'}
      <path d="m23 35-5 14 10-3 4 7 4-7 10 3-5-14" fill={accent} fill-opacity=".18"/><circle cx="32" cy="26" r="13"/><path d="m32 18 2.5 5 5.5.8-4 4 .9 5.5-4.9-2.6-4.9 2.6.9-5.5-4-4 5.5-.8Z" fill={accent} stroke="none"/>
    {:else if code==='match_month'}
      <path d="M20 16h24l-4 12-8 6-8-6Zm12 18v15m-10 0h20M20 20h-5v7l9 5m20-12h5v7l-9 5"/>
      <path d="m28 24 3 3 5-6"/>
    {:else}
      <path d="M32 13c6 4 12 5 16 5v13c0 10-9 17-16 21-7-4-16-11-16-21V18c4 0 10-1 16-5Z"/>
      <path d="m23 32 6 6 13-14" stroke-width="4"/>
    {/if}
  </g>
  <circle cx="32" cy="6" r="1.5" fill={accent}/><path d="M10 11v5m-2.5-2.5h5m41 34v5m-2.5-2.5h5" stroke={accent} stroke-width="1.5"/>
</svg>
