<script lang="ts">
  import type { PublicIconName } from './icon-types';
  import type { PublicGroup, PublicSite } from './types';
  import { firstTeamHeroBanner } from './first-team-hero';
  import Icon from './PublicIcon.svelte';
  import EditorialPhoto from './EditorialPhoto.svelte';
  import { publicImages } from './images';
  let { site, groups = [], shopImage = null }: {site: PublicSite | null; groups?: PublicGroup[]; shopImage?: string | null} = $props();
  const firstTeamBanner = $derived(firstTeamHeroBanner(site?.teams));
  const academyBanner = $derived(groups.find(group =>
    group.organization_id === 'lefteria_fc_academy' && group.banner_url)?.banner_url);
  const stadium = $derived(site?.club?.stadium_image_url);
  type Destination = [id: string, title: string, description: string, path: string, icon: PublicIconName, image: string | null | undefined, fallback: string];
  const rows = $derived<Destination[]>([
    ['academy', 'Ακαδημία', 'Τμήματα και εγγραφές', '/academy', 'academy', academyBanner, publicImages.academy],
    ['team', 'Ομάδα', 'Ρόστερ και νέα', '/team', 'users', firstTeamBanner || stadium, publicImages.pitch],
    ['schedule', 'Αγώνες', 'Πρόγραμμα και αποτελέσματα', '/team?tab=schedule', 'calendar', stadium, publicImages.academy],
    ['shop', 'Κατάστημα', 'Επίσημα προϊόντα', '/shop?tab=merchandise', 'bag', shopImage, publicImages.shop]
  ]);
</script>

<nav class="club-quicklinks" aria-label="Γρήγοροι σύνδεσμοι" data-testid="public-destinations">
  {#each rows as [id, title, text, path, icon, image, fallback] (id)}
    <a href={path} class="club-quicklink" data-destination={id} data-testid={`public-destination-${id}`}>
      <span class="club-quicklink-photo" aria-hidden="true"><EditorialPhoto src={image} {fallback} /></span>
      <span class="club-quicklink-copy">
        <span class="club-quicklink-icon"><Icon name={icon} size={21} /></span>
        <span><strong class="public-card-title" data-testid={`public-destination-heading-${id}`}>{title}</strong><small>{text}</small></span>
        <span class="club-quicklink-arrow"><Icon name="external" size={17} /></span>
      </span>
    </a>
  {/each}
</nav>
