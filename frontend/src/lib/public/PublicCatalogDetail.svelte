<script lang="ts">
  import PublicDetailActions from './PublicDetailActions.svelte';
  import PublicShell from './PublicShell.svelte';
  import PublicSectionHeading from './PublicSectionHeading.svelte';
  import PublicImage from './PublicImage.svelte';
  import Icon from './PublicIcon.svelte';
  import MarkdownContent from './MarkdownContent.svelte';
  import ArchiveSeasonSummary from './ArchiveSeasonSummary.svelte';
  import { greekDate, safePublicHref } from './content';
  import { catalogTitles, catalogScopeLabel, catalogListHref, catalogCanonicalDetailLink, partnerTypeLabel, eventTypeLabel } from './PublicCatalog';
  import type { CatalogDetailData } from '../server/public-catalog';
  import { publicCanonicalHref, publicSocialImage } from './public-urls';
  let { data }: { data: CatalogDetailData } = $props();
  const safe = (value: string | null) => value ? safePublicHref(value) : null;
  const dateTime = (value: string) => new Intl.DateTimeFormat('el-GR', { timeZone: 'Asia/Nicosia', day: 'numeric', month: 'long', year: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(new Date(value));
  const price = (value: number | string) => new Intl.NumberFormat('el-GR', { style: 'currency', currency: 'EUR' }).format(Number(value));
  const back = $derived(data.backHref ?? catalogListHref(data.kind, data.scope));
  const canonicalPath = $derived(data.event
    ? catalogCanonicalDetailLink('events',data.event,data.event.title)
    : data.sponsor ? catalogCanonicalDetailLink('sponsors',data.sponsor,data.sponsor.name)
    : data.partner ? catalogCanonicalDetailLink('partners',data.partner,data.partner.name,data.partner.slug)
    : data.archives[0] ? catalogCanonicalDetailLink('seasons',data.archives[0],data.archives[0].season_name)
    : undefined);
  const image = $derived(data.event?.cover_image_url ?? data.partner?.hero_image_url ?? data.sponsor?.banner_url ?? null);
  const socialImage = $derived(publicSocialImage(image));
  const partnerWords = $derived(data.partner?.name.trim().split(/\s+/) ?? []);
  const socialUrl = $derived(canonicalPath ? publicCanonicalHref(canonicalPath) : null);
</script>
{#snippet link(url: string | null, label: string | null)}{#if safe(url)}<a href={safe(url)!} rel="noreferrer" target={safe(url)?.startsWith('https:') ? '_blank' : undefined} class="public-button public-button-outline">{label || 'ΠΕΡΙΣΣΟΤΕΡΑ'} ↗</a>{/if}{/snippet}
<svelte:head>
  <title>{data.title} | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content={data.event?.description?.slice(0,180) ?? data.partner?.tagline ?? data.sponsor?.description?.slice(0,180) ?? data.title} />
  <meta property="og:type" content="website" />
  <meta property="og:title" content={data.title+' | ΛΕΥΤΕΡΙΑ FC'} />
  <meta property="og:description" content={data.event?.description?.slice(0,180) ?? data.partner?.tagline ?? data.sponsor?.description?.slice(0,180) ?? data.title} />
  {#if socialUrl}<meta property="og:url" content={socialUrl} />{/if}
  <meta name="twitter:card" content={socialImage ? 'summary_large_image' : 'summary'} />
  {#if socialImage}<meta property="og:image" content={socialImage} />{/if}
</svelte:head>
<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups} {canonicalPath}>
  <article class="catalog catalog-detail club-directory-profile" data-kind={data.kind} data-testid={`public-${data.kind}-detail`}>
    <div class="directory-masthead" class:with-image={!!image}>
      <header class="catalog-heading directory-profile-heading">
        <a class="directory-back" href={back}><Icon name="back" size={18}/>{catalogTitles[data.kind]}</a>
        <div>
          {#if data.partner}
            <span class="partner-profile-type">{partnerTypeLabel(data.partner.partner_type)}</span>
            <h1>{partnerWords.slice(0,-1).join(' ')} <em>{partnerWords.at(-1)}</em></h1>
          {:else if data.kind==='seasons'}
            <span class="partner-profile-type">Αρχειοθετημένη σεζόν</span>
            <h1>Σεζόν <em>{data.title}</em></h1>
          {:else}
            <h1>{data.title}</h1>
          {/if}
          {#if data.event}<p>{eventTypeLabel(data.event.event_type)} · {catalogScopeLabel(data.event.organization_id)}</p>{/if}
          {#if data.partner?.tagline}<p>{data.partner.tagline}</p>{/if}
        </div>
      </header>
      {#if image}<div class="catalog-detail-image" class:partner-cover={!!data.partner?.hero_image_url}><PublicImage src={image} alt="" eager /></div>{/if}
    </div>
    {#if data.event}{@const event = data.event}<div class="catalog-detail-columns"><section class="catalog-prose"><p class="public-eyebrow" data-section-eyebrow>{eventTypeLabel(event.event_type)} · {catalogScopeLabel(event.organization_id)}</p><h2 data-section-title>Η ΕΚΔΗΛΩΣΗ</h2>{#if event.description}<MarkdownContent content={event.description} />{/if}</section><aside class="catalog-facts"><p data-section-eyebrow>{eventTypeLabel(event.event_type)}</p><h2 data-section-title>ΜΕ ΜΙΑ ΜΑΤΙΑ</h2><dl><dt>Έναρξη</dt><dd><time datetime={event.start_at}>{dateTime(event.start_at)}</time></dd>{#if event.end_at}<dt>Λήξη</dt><dd><time datetime={event.end_at}>{dateTime(event.end_at)}</time></dd>{/if}<dt>Ζώνη ώρας</dt><dd>Κύπρος · Asia/Nicosia</dd>{#if event.location}<dt>Τοποθεσία</dt><dd>{event.location}</dd>{/if}{#if event.price_eur !== null}<dt>Τιμή</dt><dd>{Number(event.price_eur) === 0 ? 'Δωρεάν' : price(event.price_eur)}</dd>{/if}{#if event.capacity !== null}<dt>Χωρητικότητα</dt><dd>{event.capacity}</dd>{/if}<dt>Κατάσταση</dt><dd>{event.status === 'cancelled' ? 'Ακυρώθηκε' : event.status === 'completed' ? 'Ολοκληρώθηκε' : 'Δημοσιευμένη'}</dd></dl>{#if event.status === 'live'}
    {#if safe(event.registration_url)}
      {@render link(event.registration_url, 'ΠΛΗΡΟΦΟΡΙΕΣ & ΕΓΓΡΑΦΗ')}
    {:else}
      <p class="event-registration-status" data-testid="event-no-rsvp-backend">Δεν έχει ενεργοποιηθεί η ηλεκτρονική δήλωση συμμετοχής για αυτή την εκδήλωση. Για πληροφορίες, επικοινώνησε με τον σύλλογο.</p>
      <a class="public-button public-button-outline" href={event.organization_id === 'lefteria_fc_academy' ? '/contact?organization_id=lefteria_fc_academy' : '/contact?organization_id=lefteria_fc'} data-testid="event-contact-inquiry">ΕΠΙΚΟΙΝΩΝΙΑ ΓΙΑ ΤΗΝ ΕΚΔΗΛΩΣΗ ↗</a>
    {/if}
  {/if}</aside></div>{/if}
    {#if data.partner}{@const partner = data.partner}<div class="catalog-detail-columns"><section class="catalog-prose"><p class="public-eyebrow">{partnerTypeLabel(partner.partner_type)} · {catalogScopeLabel(partner.organization_id)}</p>{#if partner.bio}<MarkdownContent content={partner.bio} />{/if}{#if partner.bio_bullets.length}<ul>{#each partner.bio_bullets as bullet}<li>{bullet}</li>{/each}</ul>{/if}</section><aside class="catalog-facts">{#if partner.headshot_url}<PublicImage src={partner.headshot_url} alt={partner.executive_name || partner.name} />{/if}{#if partner.executive_name}<p data-section-eyebrow>{partner.executive_role || partner.name}</p><h2 data-section-title>{partner.executive_name}</h2>{/if}{@render link(partner.website_url, 'ΕΠΙΣΗΜΗ ΙΣΤΟΣΕΛΙΔΑ')}<div class="catalog-socials">{#each partner.socials as social}{@render link(social.url, social.platform)}{/each}</div></aside></div>
      {#if partner.benefits.length}<section class="catalog-block"><p data-section-eyebrow>{partner.name}</p><h2 data-section-title>Η ΣΥΝΕΡΓΑΣΙΑ ΜΑΣ</h2><div class="catalog-feature-grid">{#each partner.benefits as benefit}<article><h3>{benefit.title}</h3>{#if benefit.description}<MarkdownContent content={benefit.description} />{/if}</article>{/each}</div></section>{/if}
      {#if partner.staff_members.length}<section class="catalog-block"><p data-section-eyebrow>{partner.name}</p><h2 data-section-title>ΟΙ ΑΝΘΡΩΠΟΙ</h2><div class="catalog-feature-grid">{#each partner.staff_members as member}<article>{#if member.photo_url}<PublicImage src={member.photo_url} alt={member.name} />{/if}<h3>{member.name}</h3>{#if member.role}<p class="public-eyebrow">{member.role}</p>{/if}{#if member.bio}<MarkdownContent content={member.bio} />{/if}</article>{/each}</div></section>{/if}
      {#if partner.cta_title || partner.cta_text || safe(partner.cta_button1_url) || safe(partner.cta_button2_url)}<section class="catalog-cta">{#if partner.cta_title}<p data-section-eyebrow>{partner.name}</p><h2 data-section-title>{partner.cta_title}</h2>{/if}{#if partner.cta_text}<MarkdownContent content={partner.cta_text} />{/if}<div>{@render link(partner.cta_button1_url, partner.cta_button1_label)}{@render link(partner.cta_button2_url, partner.cta_button2_label)}</div></section>{/if}
    {/if}
    {#if data.sponsor}{@const sponsor = data.sponsor}<div class="catalog-detail-columns"><section class="catalog-prose"><p class="public-eyebrow">{sponsor.level} · {catalogScopeLabel(sponsor.organization_id)}</p>{#if sponsor.description}<MarkdownContent content={sponsor.description} />{/if}</section><aside class="catalog-facts">{#if sponsor.logo_url}<PublicImage src={sponsor.logo_url} alt={sponsor.name} />{/if}{@render link(sponsor.website, 'ΕΠΙΣΗΜΗ ΙΣΤΟΣΕΛΙΔΑ')}<div class="catalog-socials">{@render link(sponsor.facebook, 'Facebook')}{@render link(sponsor.instagram, 'Instagram')}{@render link(sponsor.twitter, 'X / Twitter')}{@render link(sponsor.youtube, 'YouTube')}{@render link(sponsor.linkedin, 'LinkedIn')}</div></aside></div>
      {#each sponsor.content_blocks as block}<section class="catalog-block">{#if block.title}<h2 data-section-title>{block.title}</h2>{/if}{#if block.content}<MarkdownContent content={block.content} />{/if}{#if block.image_url}<PublicImage src={block.image_url} alt={block.title || ''} />{/if}{#if block.images.length}<div class="catalog-image-grid">{#each block.images as imageUrl}<PublicImage src={imageUrl} alt="" />{/each}</div>{/if}{#if block.items.length}<dl class="catalog-highlights">{#each block.items as item}<div>{#if item.label}<dt>{item.label}</dt>{/if}{#if item.value}<dd>{item.value}</dd>{/if}</div>{/each}</dl>{/if}{@render link(block.link_url, block.link_text)}</section>{/each}
    {/if}
    {#each data.archives as archive (`${archive.organization_id}:${archive.id}`)}<section class="catalog-archive"><div class="catalog-results-heading"><PublicSectionHeading eyebrow={archive.season_name} title={catalogScopeLabel(archive.organization_id)} />{#if archive.archived_at}<p>Αρχειοθετήθηκε {greekDate(archive.archived_at)}</p>{/if}</div>
      {#if archive.fixtures.length || archive.player_stats.length || archive.top_scorer_name}
        <ArchiveSeasonSummary {archive} clubName={data.branding?.organization_id===archive.organization_id ? data.branding.name : null}/>
      {/if}
      {#if archive.standings.length}<section class="catalog-block"><p data-section-eyebrow>{archive.season_name} · {catalogScopeLabel(archive.organization_id)}</p><h2 data-section-title>ΒΑΘΜΟΛΟΓΙΑ</h2><!-- svelte-ignore a11y_no_noninteractive_tabindex (A labelled horizontal scroll region must be focusable so keyboard users can scroll the wide table.) --><div class="catalog-table-scroll" tabindex="0" role="region" aria-label="Βαθμολογία σεζόν"><table><thead><tr><th scope="col">Ομάδα</th><th scope="col">Αγ.</th><th scope="col">Ν</th><th scope="col">Ι</th><th scope="col">Η</th><th scope="col">Γκολ</th><th scope="col">Βαθμοί</th></tr></thead><tbody>{#each archive.standings as standing}<tr><th scope="row">{standing.team_name}<small>{standing.competition}</small></th><td>{standing.played}</td><td>{standing.won}</td><td>{standing.drawn}</td><td>{standing.lost}</td><td>{standing.goals_for} : {standing.goals_against}</td><td>{standing.points}</td></tr>{/each}</tbody></table></div></section>{/if}
      {#if archive.player_stats.length}<section class="catalog-block"><p data-section-eyebrow>{archive.season_name} · {catalogScopeLabel(archive.organization_id)}</p><h2 data-section-title>ΣΤΑΤΙΣΤΙΚΑ ΠΑΙΚΤΩΝ</h2><!-- svelte-ignore a11y_no_noninteractive_tabindex (A labelled horizontal scroll region must be focusable so keyboard users can scroll the wide table.) --><div class="catalog-table-scroll" tabindex="0" role="region" aria-label="Στατιστικά παικτών σεζόν"><table><thead><tr><th scope="col">Παίκτης</th><th scope="col">Συμμετοχές</th><th scope="col">Γκολ</th><th scope="col">Ασίστ</th><th scope="col">Λεπτά</th></tr></thead><tbody>{#each archive.player_stats as player}<tr><th scope="row">{player.name}</th><td>{player.statistics.appearances ?? '—'}</td><td>{player.statistics.goals ?? '—'}</td><td>{player.statistics.assists ?? '—'}</td><td>{player.statistics.minutes_played ?? '—'}</td></tr>{/each}</tbody></table></div></section>{/if}
      {#if !archive.fixtures.length && !archive.standings.length && !archive.player_stats.length}<p class="catalog-empty">Δεν έχουν δημοσιευτεί αναλυτικά στοιχεία για αυτή τη σεζόν.</p>{/if}
    </section>{/each}
    <PublicDetailActions {back} label={catalogTitles[data.kind]} canonical={canonicalPath} />
  </article>
</PublicShell>

<style>
  .directory-masthead {
    display:grid;border-block-start:3px solid var(--lf-color-accent);
    border-block-end:1px solid var(--lf-color-border);margin-block-end:clamp(20px,4vw,48px);
  }
  .directory-masthead.with-image { grid-template-columns:minmax(0,1.08fr) minmax(0,1fr);background:var(--lf-color-surface); }
  :global(.public-site[data-experience="club"]) .club-directory-profile .directory-profile-heading {
    display:grid;
    align-content:center;
    justify-items:start;
    gap:16px;
    padding:clamp(24px,5vw,56px) 0;
    margin:0;
    border:none;
    background:transparent;
  }
  :global(.public-site[data-experience="club"]) .directory-masthead.with-image .directory-profile-heading { padding-inline:clamp(16px,4vw,48px); }
  .directory-profile-heading h1 { margin:0;text-wrap:balance;overflow-wrap:anywhere; }
  .directory-profile-heading p { max-width:42ch;margin:9px 0 0;color:var(--lf-color-muted); }
  .directory-back {
    display:inline-flex;align-items:center;gap:6px;min-height:44px;
    color:var(--lf-color-link);font-weight:700;
  }
  .club-directory-profile .catalog-detail-image { position:relative;width:100%;min-width:0;aspect-ratio:auto;min-block-size:clamp(185px,24vw,355px);margin:0;border:0;border-radius:0;overflow:hidden; }
  .club-directory-profile .catalog-detail-image :global(img) { inset:0;position:absolute;display:block;width:100%;height:100%;object-fit:cover; }
  .club-directory-profile:is([data-kind="sponsors"],[data-kind="partners"]) .catalog-detail-image :global(img) {
    object-fit:contain;padding:clamp(14px,3vw,34px);
  }
  .club-directory-profile .catalog-detail-columns {
    gap:var(--lf-layout-section-gap,32px);
  }
  .club-directory-profile :is(.catalog-facts,.catalog-feature-grid article,.catalog-archive-highlight) {
    border:0;border-block-start:1px solid var(--lf-color-border);
    border-radius:var(--lf-layout-card-radius,0);background:var(--lf-color-surface);
  }
  .club-directory-profile[data-kind="events"] .catalog-facts {
    align-self:start;
    border-block-start:3px solid var(--lf-color-accent);
  }
  .club-directory-profile[data-kind="sponsors"] .catalog-facts :global(img) {
    object-fit:contain;max-height:150px;width:100%;
  }
  .club-directory-profile[data-kind="seasons"] .catalog-archive-fixtures article {
    border-block-end:1px solid var(--lf-color-border);
  }
  .club-directory-profile :is(.catalog-prose,.catalog-facts,.catalog-archive) {
    min-width:0;
    overflow-wrap:anywhere;
  }
  .club-directory-profile[data-kind="partners"] .directory-masthead { display:block;border:0;background:transparent; }
  :global(.public-site[data-experience="club"]) .club-directory-profile[data-kind="partners"] .directory-profile-heading {
    padding:clamp(20px,3vw,44px) 0;gap:clamp(16px,2vw,28px);
  }
  .club-directory-profile[data-kind="partners"] .directory-profile-heading h1 {
    margin-top:12px;font-size:clamp(38px,4.2vw,64px);line-height:1.04;
  }
  .directory-profile-heading h1 em { font-style:normal;color:var(--lf-color-accent); }
  .partner-profile-type { display:inline-block;padding:5px 10px;border:1px solid var(--lf-color-border);background:var(--lf-color-surface);color:var(--lf-color-accent);font:700 .78rem/1.1 var(--club-display);text-transform:uppercase; }
  .club-directory-profile[data-kind="partners"] .directory-profile-heading p { max-width:66ch;margin-top:18px;line-height:1.6; }
  .club-directory-profile[data-kind="partners"] .catalog-detail-image { min-block-size:0;height:clamp(190px,29vw,384px);background:var(--lf-color-surface); }
  .club-directory-profile[data-kind="partners"] .partner-cover :global(img) { object-fit:cover;padding:0; }
  .club-directory-profile[data-kind="partners"] .catalog-detail-image :global(img[data-fallback="true"]) { visibility:hidden; }
  @media(max-width:767px){
    .directory-masthead.with-image { grid-template-columns:minmax(0,1fr); }
    .club-directory-profile .catalog-detail-image { min-block-size:clamp(158px,55vw,250px); }
    .club-directory-profile[data-kind="events"] .catalog-facts { grid-row:1; }
  }
  /* Event posters can contain dates, prices and other artwork at the edges.
     Keep the whole published image visible without changing other catalogs. */
  .club-directory-profile[data-kind="events"] .catalog-detail-image {
    display:grid;place-items:center;align-self:center;min-block-size:0;
  }
  .club-directory-profile[data-kind="events"] .catalog-detail-image :global(img) {
    position:static;width:100%;height:auto;max-height:min(680px,85svh);object-fit:contain;
  }
  .club-directory-profile[data-kind="events"] .catalog-detail-image :global(img[data-fallback="true"]) {
    width:min(144px,100%);margin-block:clamp(16px,4vw,32px);
  }
  .event-registration-status{font-size:14px;color:var(--lf-color-text,#dddddd);line-height:1.65;border-left:3px solid var(--public-gold);padding:10px 0 10px 14px;margin:20px 0}
</style>
