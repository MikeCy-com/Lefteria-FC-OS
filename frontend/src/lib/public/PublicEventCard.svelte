<script lang="ts">
  import type { CatalogCard } from '../server/public-catalog';
  import { catalogScopeLabel, eventDateTime, eventPrice, eventTypeLabel } from './PublicCatalog';
  import Icon from './PublicIcon.svelte';

  let { item, event }: { item: CatalogCard; event: NonNullable<CatalogCard['event']> } = $props();
  let failedCover = $state<string | null>(null);
  const hasCover = $derived(Boolean(item.image && failedCover !== item.image));
  const start = $derived(item.meta ? new Date(item.meta) : null);
  const hasDate = $derived(start !== null && Number.isFinite(start.getTime()));
  const zone = { timeZone: 'Asia/Nicosia' };
</script>

<a class="event-card" class:highlight={event.is_featured} href={item.href}>
  <div class="event-cover" class:date-strip={!hasCover}>
    {#if item.image && failedCover !== item.image}
      <img src={item.image} alt="" loading="lazy" decoding="async" onerror={() => failedCover = item.image} />
    {:else if !hasDate}
      <Icon name="calendar" size={32} />
    {/if}
    {#if hasDate && start}
      <div class="event-date" aria-hidden="true">
        <span>{start.toLocaleDateString('el-GR', { ...zone, month: 'short' })}</span>
        <strong>{start.toLocaleDateString('el-GR', { ...zone, day: 'numeric' })}</strong>
      </div>
    {/if}
    <div class="event-labels">
      <span>{eventTypeLabel(item.label)}</span>
      {#if event.is_featured}<span class="featured" data-testid="published-featured-event">Επιλεγμένη εκδήλωση</span>{/if}
    </div>
    <span class="event-scope">{item.scopeLabel || catalogScopeLabel(item.organization)}</span>
  </div>
  <div class="event-body">
    <h2>{item.title}</h2>
    {#if item.summary}<p class="event-summary">{item.summary}</p>{/if}
    <dl>
      {#if hasDate && item.meta}
        <div><dt><Icon name="calendar" size={15} /><span class="sr-only">Ημερομηνία</span></dt><dd><time datetime={item.meta}>{eventDateTime(item.meta)}</time> · Ώρα Κύπρου</dd></div>
      {/if}
      {#if event.location}<div><dt><Icon name="pin" size={15} /><span class="sr-only">Τοποθεσία</span></dt><dd>{event.location}</dd></div>{/if}
      {#if event.capacity != null}<div data-testid="published-event-capacity"><dt><Icon name="users" size={15} /><span class="sr-only">Θέσεις συνολικά</span></dt><dd>{event.capacity} θέσεις συνολικά</dd></div>{/if}
      {#if event.status === 'completed' || event.status === 'cancelled'}<div><dt class="sr-only">Κατάσταση</dt><dd>{event.status === 'completed' ? 'Ολοκληρώθηκε' : 'Ακυρώθηκε'}</dd></div>{/if}
    </dl>
    <div class="event-action">
      {#if event.price_eur != null}<strong>{eventPrice(event.price_eur)}</strong>{/if}
      <span>Πληροφορίες εκδήλωσης <Icon name="arrow" size={15} /></span>
    </div>
  </div>
</a>

<style>
  .event-card { display: flex; flex-direction: column; min-width: 0; overflow: hidden; border: 1px solid var(--lf-color-border); background: var(--lf-color-surface); color: var(--lf-color-text); text-decoration: none; }
  .event-card:is(:hover, :focus-visible) { border-color: var(--lf-color-accent); }
  .event-card:focus-visible { outline: 2px solid var(--lf-color-accent); outline-offset: 3px; }
  .event-cover { position: relative; isolation: isolate; display: grid; place-items: center; aspect-ratio: 4 / 3; background: var(--lf-color-bg); color: var(--lf-color-accent); }
  .event-cover img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; }
  .event-cover::after { content: ''; position: absolute; inset: 40% 0 0; background: linear-gradient(transparent, color-mix(in srgb, var(--lf-color-bg) 82%, transparent)); pointer-events: none; }
  .event-date, .event-labels, .event-scope { position: absolute; z-index: 1; }
  .event-date { top: 10px; left: 10px; display: grid; min-width: 42px; padding: 6px; background: var(--lf-color-bg); color: var(--lf-color-text); text-align: center; }
  .event-date span { color: var(--lf-color-accent); text-transform: uppercase; font-size: .72rem; }
  .event-date strong { font: 700 1.5rem/1 'Fira Sans Extra Condensed', sans-serif; }
  .event-labels { top: 10px; right: 10px; display: grid; justify-items: end; gap: 4px; max-width: calc(100% - 74px); }
  .event-labels span, .event-scope { color: var(--lf-color-text); background: var(--lf-color-bg); padding: 4px 7px; font-size: .73rem; line-height: 1.2; overflow-wrap: anywhere; }
  .event-labels .featured { color: var(--lf-color-on-accent); background: var(--lf-color-accent); }
  .event-scope { bottom: 10px; left: 10px; max-width: calc(100% - 20px); }
  .event-cover.date-strip {
    aspect-ratio:auto;display:grid;grid-template-columns:auto minmax(0,1fr);
    gap:4px 14px;padding:14px;place-items:center start;
    background:repeating-linear-gradient(110deg,transparent 0 22px,color-mix(in srgb,var(--lf-color-text) 3%,transparent) 22px 26px),var(--lf-color-bg);
    border-bottom:1px solid var(--lf-color-border)
  }
  .date-strip::after {display:none}
  .date-strip :is(.event-date,.event-labels,.event-scope) {position:static;max-width:100%;margin:0}
  .date-strip .event-date,.date-strip > :global(svg) {grid-row:1 / 3}
  .date-strip .event-date {padding:8px 14px;background:var(--lf-color-accent);color:var(--lf-color-on-accent)}
  .date-strip .event-date span {color:inherit;font-weight:700}
  .date-strip .event-date strong {font-size:30px}
  .date-strip .event-labels {justify-items:start;align-self:end}
  .date-strip .event-scope {align-self:start;color:var(--lf-color-muted)}
  .date-strip .event-labels span,.date-strip .event-scope {font-size:14px}
  .event-body { display: flex; flex: 1; flex-direction: column; gap: 10px; padding: clamp(14px, 1.5vw, 22px); overflow-wrap: anywhere; }
  .event-card h2 { margin: 0; font-size: clamp(1.2rem, 1.6vw, 1.55rem); line-height: 1.13; }
  .event-summary { display: -webkit-box; -webkit-line-clamp: 2; line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
  .event-summary, dl { margin: 0; color: var(--lf-color-muted); line-height: 1.45; }
  dl { display: grid; gap: 6px; font-size: .82rem; }
  dl div, .event-action, .event-action span { display: flex; align-items: baseline; gap: 7px; }
  dt { align-self: start; color: var(--lf-color-accent); }
  dd { margin: 0; }
  .event-action { align-items: center; flex-wrap: wrap; justify-content: space-between; margin-top: auto; border-top: 1px solid var(--lf-color-border); padding-top: 12px; font-size: .82rem; }
  .event-action span { align-items: center; margin-left: auto; color: var(--lf-color-link); }
  .event-card.highlight {border-top:3px solid var(--lf-color-accent)}
  @media(min-width:1024px) {
    .event-card.highlight {grid-column:span 2}
    .highlight .event-cover:not(.date-strip) {aspect-ratio:8/3}
    .highlight h2 {font-size:clamp(24px,2.1vw,32px)}
    .highlight .event-summary {-webkit-line-clamp:3;line-clamp:3}
  }
</style>
