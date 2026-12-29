<script lang="ts">
  import Icon from './PublicIcon.svelte';
  import PublicImage from './PublicImage.svelte';
  import { academyGroupLink } from './navigation';
  import type { PublicGroup } from './types';
  import type { SectionStaff } from './sections-types';

  let { group, coaches = [] }: { group: PublicGroup; coaches?: SectionStaff[] } = $props();
</script>

<a class="academy-card" href={academyGroupLink(group)} data-testid="academy-group-card">
  {#if group.banner_url}
    <div class="card-visual"><PublicImage src={group.banner_url} alt="" /></div>
  {/if}
  <div class="card-content">
    <div class="group-card-heading"><h3>{group.name}</h3>{#if group.age_range}<span>{group.age_range}</span>{/if}</div>
    {#if group.description}<p class="card-description">{group.description}</p>{/if}
    {#if group.city || group.location_name}
      <p class="card-location">{[group.city, group.location_name].filter(Boolean).join(' · ')}</p>
    {/if}
    {#if coaches.length}
      <p class="card-coaches" data-testid="academy-public-coach"><span>{coaches.length===1?'Προπονητής':'Προπονητές'} · </span>{coaches.map(coach => coach.name).join(' · ')}</p>
    {/if}
    {#if group.training_schedule}<p class="card-training"><Icon name="clock" size={17}/><span>{group.training_schedule}</span></p>{/if}
    {#if group.season}<p class="card-season">Σεζόν {group.season}</p>{/if}
    <span class="card-action">ΓΝΩΡΙΣΕ ΤΟ ΤΜΗΜΑ <span aria-hidden="true">→</span></span>
  </div>
</a>

<style>
  .academy-card .card-content {display:flex;flex-direction:column;gap:10px;flex:1;min-width:0}
  .academy-card .card-content p {margin:0;line-height:1.5;overflow-wrap:anywhere}
  .academy-card .card-action {display:flex;align-items:center;justify-content:space-between;margin-top:auto;padding-top:14px;border-top:1px solid var(--lf-color-border);font-weight:700;color:var(--lf-color-accent)}
  .group-card-heading { display:flex;gap:12px;align-items:baseline;justify-content:space-between }
  .group-card-heading h3 { color:var(--lf-color-accent);margin:0 }
  .group-card-heading span,.card-season { color:var(--lf-color-muted);font-size:14px;overflow-wrap:anywhere }

  .card-coaches,.card-training{font-size:15px;line-height:1.55;color:var(--lf-color-muted,#cacaca);overflow-wrap:anywhere}
  .card-coaches{color:var(--lf-color-accent);font-weight:700}
  .card-training{display:grid;align-items:baseline;grid-template-columns:18px minmax(0,1fr);gap:8px;white-space:pre-line}
  .card-training :global(svg){color:var(--lf-color-accent);align-self:start;margin-top:3px}
  .academy-card .card-visual{aspect-ratio:16/9;overflow:hidden}
  .card-visual :global(img){width:100%;height:100%;object-fit:cover}
  .academy-card .card-content{border-top:3px solid var(--lf-color-accent);padding:clamp(16px,2vw,24px)}
  .group-card-heading h3{font:800 clamp(26px,3vw,40px)/1.04 var(--club-display);overflow-wrap:anywhere}
  .group-card-heading span{background:var(--lf-color-bg);padding:6px 10px;font-weight:700}
  .card-training{background:var(--lf-color-bg);padding:14px;color:var(--lf-color-text);font-variant-numeric:tabular-nums}
</style>
