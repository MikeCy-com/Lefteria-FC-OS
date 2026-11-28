<script lang="ts">
  import type { PublicGroup,PublicSite } from './types';
  import { publicImages } from './images';
  import { firstTeamHeroBanner } from './first-team-hero';
  import type { PublicIconName } from './icon-types';
  import Icon from './PublicIcon.svelte';
  import PublicImage from './PublicImage.svelte';
  let { site, groups = [] }: { site: PublicSite | null; groups?: PublicGroup[] } = $props();
  const firstTeamBanner = $derived(firstTeamHeroBanner(site?.teams));
  const icons: Record<string, PublicIconName> = { academy: 'academy', team: 'trophy', schedule: 'calendar', shop: 'bag' };
  const rows = $derived([
    ['academy','ΑΚΑΔΗΜΙΑ','Ηλικιακά τμήματα','/academy',groups.find(group => group.organization_id === 'lefteria_fc_academy' && group.banner_url)?.banner_url || publicImages.academy],
    ['team','ΠΡΩΤΗ ΟΜΑΔΑ','Αγώνες & νέα','/team',firstTeamBanner || site?.club?.stadium_image_url || publicImages.pitch],
    ['schedule','ΑΓΩΝΕΣ','Πρόγραμμα & αποτελέσματα','/team?tab=schedule',site?.club?.stadium_image_url || publicImages.pitch],
    ['shop','ΚΑΤΑΣΤΗΜΑ','Επίσημα προϊόντα','/shop?tab=merchandise',publicImages.supporter]
  ]);
</script>
<section class="public-destinations" aria-label="Εξερεύνησε τη Λευτεριά" data-testid="public-destinations">{#each rows as [id,title,text,path,image],index}<a href={path} class={`public-destination public-destination-${id}`} data-testid={`public-destination-${id}`}><PublicImage src={image} alt="" /><span class="stadium-destination-number" aria-hidden="true">0{index+1}</span><div><span class="destination-category-icon"><Icon name={icons[id]} size={28} /></span><h2 data-testid={`public-destination-heading-${id}`}>{title}</h2><p>{text}</p></div><Icon name="arrow" size={24} /></a>{/each}</section>
