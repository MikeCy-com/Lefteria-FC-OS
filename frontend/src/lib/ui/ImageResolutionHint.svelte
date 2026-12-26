<script lang="ts">
  import { imageRecommendations, recommendationLabel, type ImageRecommendation } from './image-recommendations.ts';
  let {kind,uploadDetails,id}: {kind:ImageRecommendation;uploadDetails?:string;id?:string}=$props();
</script>
<small class="image-guidance" {id} data-testid="image-resolution-hint" data-kind={kind}>
  <span><strong>Προτεινόμενη ανάλυση:</strong> {recommendationLabel(kind)}</span>
  <span>{imageRecommendations[kind].detail} Οι διαστάσεις είναι ενδεικτικές.</span>
  {#if uploadDetails}<span>{uploadDetails}</span>{/if}
</small>
<style>
  .image-guidance{display:grid;gap:4px;min-width:0;font:inherit;font-size:.8125rem;line-height:1.45;color:var(--lf-muted,var(--admin-muted,currentColor));overflow-wrap:anywhere}
  .image-guidance strong{font-weight:700;color:var(--lf-text,var(--admin-text,currentColor))}
</style>
