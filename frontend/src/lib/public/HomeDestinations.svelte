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
    ['team', 'Ομάδα', 'Ρόστερ και νέα', '/team', 'users', firstTeamBanner, '/club/logo512.png'],
    ['schedule', 'Αγώνες', 'Πρόγραμμα και αποτελέσματα', '/team?tab=schedule', 'calendar', stadium, publicImages.pitch],
    ['shop', 'Κατάστημα', 'Επίσημα προϊόντα', '/shop?tab=merchandise', 'bag', shopImage, publicImages.shop]
  ]);
</script>

<nav class="club-quicklinks" aria-label="Γρήγοροι σύνδεσμοι" data-testid="public-destinations">
  {#each rows as [id, title, text, path, icon, image, fallback] (id)}
    <a href={path} class="club-quicklink" data-destination={id} data-testid={`public-destination-${id}`}>
      <span class="club-quicklink-photo" aria-hidden="true">
        {#if id === 'schedule'}
          <svg class="club-pitch-art" viewBox="0 0 320 210" preserveAspectRatio="xMidYMid slice" fill="none" stroke="currentColor" stroke-width="1.5">
            <g transform="rotate(-16 160 105)">
              <path d="M-50 13H370V197H-50ZM160 13V197M35 55H84V155H35ZM285 55H236V155H285Z" />
              <circle cx="160" cy="105" r="32" />
              <path d="M80 120Q160 -30 223 97M213 94L223 97L224 86" stroke-dasharray="6 4" />
              <path d="M105 48l14 14m0 -14l-14 14M186 92l14 14m0 -14l-14 14" stroke-width="4" />
              <circle cx="80" cy="120" r="7" stroke-width="4" />
              <circle cx="160" cy="105" r="6" fill="currentColor" />
            </g>
          </svg>
        {/if}
        {#if id !== 'schedule' || image}<EditorialPhoto src={image} {fallback} />{/if}
      </span>
      <span class="club-quicklink-copy">
        <span class="club-quicklink-icon"><Icon name={icon} size={21} /></span>
        <span><strong class="public-card-title" data-testid={`public-destination-heading-${id}`}>{title}</strong><small>{text}</small></span>
        <span class="club-quicklink-arrow"><Icon name="external" size={17} /></span>
      </span>
    </a>
  {/each}
</nav>
