<script lang="ts">
  import type {DrillAnimation,ObjectKind} from './drill-animation.ts';

  let {animation,title,compact=false}:{animation?:DrillAnimation;title:string;compact?:boolean}=$props();
  const first=$derived(animation?.frames[0]);
  const next=$derived(animation?.frames[1]);
  const colors:Record<ObjectKind,string>={
    player:'var(--admin-gold)',opponent:'var(--admin-error-ink)',keeper:'var(--admin-info-ink)',
    ball:'var(--admin-text)',cone:'var(--admin-warning-ink)',mannequin:'var(--admin-muted)',goal:'var(--admin-text)'
  };
</script>

<figure class="drill-preview" class:compact data-testid="drill-pitch-preview" data-has-diagram={!!first}>
  {#if animation&&first}
    <svg viewBox="-18 -18 636 436" role="img" aria-label={`${title} · αποθηκευμένο διάγραμμα`}>
      <rect x="-18" y="-18" width="636" height="436" class="turf"/>
      {#each [0,2,4,6,8] as stripe}
        <rect x={stripe*60} width="60" height="400" class="stripe"/>
      {/each}
      <g class="markings" fill="none" stroke-width="2">
        <rect x="12" y="12" width="576" height="376"/>
        <path d="M300 12V388 M12 100H100V300H12 M588 100H500V300H588 M12 155H44V245H12 M588 155H556V245H588"/>
        <circle cx="300" cy="200" r="52"/>
      </g>
      {#if next}
        {#each first.positions as position,index}
          {@const destination=next.positions[index]}
          {#if position.x!==destination.x||position.y!==destination.y}
            <path d={`M${position.x*6} ${position.y*4} L${destination.x*6} ${destination.y*4}`}
              fill="none" stroke={colors[animation.objects[index]]} stroke-width="3" stroke-dasharray="7 6" opacity=".8"/>
            <circle cx={destination.x*6} cy={destination.y*4} r="4" fill={colors[animation.objects[index]]}/>
          {/if}
        {/each}
      {/if}
      {#each first.positions as position,index}
        {@const kind=animation.objects[index]}
        <g transform={`translate(${position.x*6} ${position.y*4})`} data-drill-object={kind}>
          {#if kind==='cone'}
            <path d="M0 -10 L9 8 L-9 8 Z" fill={colors[kind]} class="object-edge"/>
          {:else if kind==='goal'}
            <rect x="-15" y="-10" width="30" height="20" fill="none" stroke={colors[kind]} stroke-width="3"/>
          {:else if kind==='mannequin'}
            <rect x="-7" y="-12" width="14" height="24" rx="3" fill={colors[kind]} class="object-edge"/>
          {:else}
            <circle r={kind==='ball'?6:12} fill={colors[kind]} class="object-edge"/>
            {#if kind!=='ball'}<text text-anchor="middle" y="4" font-size="12" font-weight="700">{index+1}</text>{/if}
          {/if}
        </g>
      {/each}
    </svg>
    <figcaption><span>Αρχική διάταξη</span><span>{animation.frames.length} {animation.frames.length===1?'βήμα':'βήματα'}</span></figcaption>
  {:else}
    <div class="no-diagram"><span aria-hidden="true">—</span><strong>Χωρίς προεπισκόπηση</strong>
      {#if !compact}<small>Δείτε τον στόχο και τις οδηγίες της άσκησης.</small>{/if}
    </div>
    <figcaption><span>Οδηγίες διαθέσιμες</span><span>—</span></figcaption>
  {/if}
</figure>

<style>
  .drill-preview{margin:0;min-width:0;overflow:hidden;border-radius:var(--admin-radius);background:var(--admin-success-fill);color:var(--admin-text)}
  svg{display:block;width:100%;height:auto;aspect-ratio:636/436}
  .turf{fill:var(--admin-success-fill)}.stripe{fill:var(--admin-success-border);opacity:.12}
  .markings{stroke:var(--admin-success-ink);opacity:.7}.object-edge{stroke:var(--admin-ink);stroke-width:1.5}
  text{fill:var(--admin-ink)}
  figcaption{display:flex;justify-content:space-between;flex-wrap:wrap;gap:4px;padding:6px 10px;background:var(--admin-soft);color:var(--admin-muted);font-size:.75rem;line-height:1.4}
  .no-diagram{aspect-ratio:636/436;display:flex;flex-direction:column;justify-content:center;align-items:center;text-align:center;gap:8px;padding:16px;box-sizing:border-box;background:var(--admin-soft);color:var(--admin-muted)}
  .no-diagram>span{font-size:2rem;color:var(--admin-border)}.no-diagram strong{font-size:.875rem}.no-diagram small{font-size:.75rem;max-width:28ch}
  .compact figcaption{font-size:.6875rem;padding:4px 6px}.compact figcaption span:first-child{display:none}
  .compact .no-diagram{padding:8px;gap:4px}.compact .no-diagram>span{font-size:1.25rem}.compact .no-diagram strong{font-size:.75rem}
</style>
