<script lang="ts">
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
      <p class="card-coaches" data-testid="academy-public-coach">ΠΡΟΠΟΝΗΤΗΣ: {coaches.map(coach => coach.name).join(' · ')}</p>
    {/if}
    {#if group.training_schedule}<p class="card-training">{group.training_schedule}</p>{/if}
    {#if group.season}<p class="card-season">Σεζόν {group.season}</p>{/if}
    <span class="card-action">ΓΝΩΡΙΣΕ ΤΟ ΤΜΗΜΑ <span aria-hidden="true">→</span></span>
  </div>
</a>

<style>
  .group-card-heading { display:flex;gap:12px;align-items:baseline;justify-content:space-between }
  .group-card-heading h3 { color:var(--lf-color-accent);margin:0 }
  .group-card-heading span,.card-season { color:var(--lf-color-muted);font-size:.8rem }

  .card-coaches,.card-training{font-size:13px;line-height:1.55;color:var(--lf-color-muted,#cacaca);margin:16px 0;overflow-wrap:anywhere}
  .card-coaches{color:var(--lf-color-accent,#e7c47f);font-weight:700}
  .card-training{border-left:2px solid var(--lf-color-accent,#e7b644);padding-left:11px;white-space:pre-line}
</style>
