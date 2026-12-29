<script lang="ts">
  import type { PublicOrganization } from '../public/types';
  import type { WebsitePageRecord } from '../public/website-pages';
  import type { WebAdminSession } from './controller';
  import { hasAdminPermission } from './permissions';
  import { adminSectionsFor } from './module-catalog';
  import { visibleGroupIds } from './website-group-links';
  import { websiteHealth, type WebsiteHealthReport } from './website-health';

  let { organization, records, user, onOpen }: {
    organization: PublicOrganization;
    records: WebsitePageRecord[];
    user: WebAdminSession['user'];
    onOpen?: (page: WebsitePageRecord) => void;
  } = $props();

  let report = $state.raw<WebsiteHealthReport | null>(null);
  let requested = $state(false);
  let groupIds=$state.raw<Set<string>|null>(null);
  let shown=$state(3);
  let refresh = $state(0);
  let problem = $state(false);
  const granted = $derived(user.organizations.some(org => org.id === organization) &&
    hasAdminPermission(user.permissions,'news:read'));
  const groups = $derived(granted &&
    hasAdminPermission(user.permissions, organization === 'lefteria_fc' ? 'teams:read' : 'academy:read') &&
    adminSectionsFor(user).some(section => section.modules.some(item => item.id === 'groups' && item.status === 'live')));
  const visible = $derived(granted && report?.owner === organization ? report : null);
  const count = $derived(visible ? visible.media.length + visible.expired.length +
    (visible.fixtures?.count ?? 0) + (visible.season?.notes.length ?? 0) : 0);
  const partial = $derived(visible && (!visible.season || !visible.today || !visible.fixtures ||
    visible.fixtures.uncertain || visible.uncertain || visible.skipped));

  $effect(() => {
    const owner = organization;
    void refresh;
    report = null;
    problem = false;
    if (!requested || !granted) return;
    const controller = new AbortController();
    const timeout = AbortSignal.any([controller.signal, AbortSignal.timeout(8000)]);
    void websiteHealth(owner, records, timeout, window.location.origin)
      .then(result => { if (!controller.signal.aborted) report = result; })
      .catch(() => { if (!controller.signal.aborted) problem = true; });
    return () => controller.abort();
  });

  $effect(()=>{
    const owner=organization;
    const matches=visible?.fixtures?.records;
    void user.id;
    void user.role;
    groupIds=null;
    shown=3;
    if(!groups || !matches?.some(row=>row.groupId))return;
    const request=new AbortController();
    const signal=AbortSignal.any([request.signal,AbortSignal.timeout(6000)]);
    void visibleGroupIds(owner,signal).then(ids=>{
      if(!signal.aborted)groupIds=ids;
    }).catch(()=>{ /* The public record remains usable without a staff shortcut. */ });
    return ()=>request.abort();
  });

  function review(slug: string) {
    const page = records.find(row => row.organization_id === organization && row.slug === slug && !!row.published);
    if (granted && page && hasAdminPermission(user.permissions,'news:write')) onOpen?.(page);
  }
</script>

{#if granted}
  <details class="website-health" data-testid="website-health"
    ontoggle={event => { if (event.currentTarget.open) requested = true; }}>
    <summary>Έλεγχος ιστοσελίδας
      <span>{#if visible && partial && !count}Μερικός έλεγχος
        {:else if visible}Προς έλεγχο · {count}{partial ? ' · Μερικός έλεγχος' : ''}
        {:else if problem}Μη διαθέσιμος
        {:else if requested}Φόρτωση…
        {:else}Περίοδος, αγώνες, εικόνες και καμπάνιες{/if}</span>
    </summary>
    {#if visible}
      <div class="health-grid">
        <section>
          <h3>Τρέχουσα περίοδος</h3>
          {#if visible.season}
            <p>{visible.season.label}</p>
            {#each visible.season.notes as note}<p class="attention">{note}</p>{/each}
          {:else}<p>Τα στοιχεία περιόδου δεν επαληθεύτηκαν.</p>{/if}
        </section>
        <section>
          <h3>Αγώνες που παραμένουν προγραμματισμένοι</h3>
          {#if visible.fixtures}
            <p>Μετά την προγραμματισμένη έναρξη · {visible.fixtures.count}</p>
            {#each visible.fixtures.records.slice(0,shown) as match}
              <div class="fixture-issue">
                <p>{match.label}</p>
                {#if match.href}
                  <a href={match.href} aria-label={'Δημοσιευμένος αγώνας ' + match.label}>Δημοσιευμένος αγώνας ↗</a>
                {/if}
                {#if groups && match.groupId && groupIds?.has(match.groupId)}
                  <a href={'/admin/groups?'+new URLSearchParams({organization_id:organization,group_id:match.groupId})+'#admin-group-workspace'}
                    aria-label={'Άνοιγμα ομάδας για ' + match.label}>Άνοιγμα ομάδας ↗</a>
                {/if}
              </div>
            {/each}
            {#if shown<visible.fixtures.count}
              <button type="button" class="admin-secondary" onclick={()=>shown+=5}>
                Περισσότεροι αγώνες · {visible.fixtures.count-shown}
              </button>
            {/if}
            {#if visible.fixtures.uncertain}<p>Χωρίς επιβεβαιωμένη ώρα · {visible.fixtures.uncertain}</p>{/if}
            {#if groups && visible.fixtures.count}
              <a href={'/admin/groups?organization_id=' + organization}>Ομάδες και αγώνες</a>
            {/if}
          {:else}<p>Το πρόγραμμα ή η ώρα του διακομιστή δεν επαληθεύτηκαν.</p>{/if}
        </section>
        <section>
          <h3>Προγραμματισμένες προβολές</h3>
          {#if !visible.today}<p>Δεν επαληθεύτηκε η ημερομηνία Κύπρου.</p>
          {:else if !visible.scheduled.length}<p>Δεν υπάρχουν μελλοντικές προβολές.</p>
          {:else}{@render issues(visible.scheduled)}{/if}
        </section>
        <section>
          <h3>Ληγμένες καμπάνιες</h3>
          {#if !visible.today}<p>Δεν επαληθεύτηκε η ημερομηνία Κύπρου.</p>
          {:else if !visible.expired.length}<p>Δεν βρέθηκε ληγμένη καμπάνια.</p>
          {:else}{@render issues(visible.expired)}{/if}
        </section>
        <section>
          <h3>Εικόνες δημοσιευμένων σελίδων</h3>
          <p>Έλεγχοι διαθεσιμότητας · {visible.checked}</p>
          {#if visible.uncertain}<p>Χωρίς επιβεβαίωση · {visible.uncertain}</p>{/if}
          {#if visible.skipped}<p>Εκτός ελέγχου συνδέσμων · {visible.skipped}</p>{/if}
          {#if visible.media.length}{@render issues(visible.media)}{/if}
        </section>
      </div>
      <p class="health-meta" role="status">Δημοσιευμένες σελίδες · {visible.pages}
        {#if visible.today} · {visible.today} (Κύπρος){/if} · Δεν ελέγχονται εξωτερικοί σύνδεσμοι.</p>
    {:else if problem}
      <p role="status">Ο έλεγχος δεν ολοκληρώθηκε. Δοκιμάστε ξανά.</p>
    {:else if requested}
      <p role="status">Ανάγνωση δημοσιευμένων στοιχείων…</p>
    {/if}
    {#if visible || problem}
      <button type="button" class="admin-secondary" onclick={() => refresh++}>Επανέλεγχος</button>
    {/if}
  </details>
{/if}

{#snippet issues(rows: WebsiteHealthReport['media'])}
  <ul>
    {#each rows as row}
      <li><strong>{row.title}</strong> · {row.reason}
        {#if onOpen && hasAdminPermission(user.permissions,'news:write')}
          <button type="button" class="admin-secondary" onclick={() => review(row.slug)}
            aria-label={'Άνοιγμα σελίδας ' + row.title}>Άνοιγμα</button>
        {/if}
      </li>
    {/each}
  </ul>
{/snippet}

<style>
  .website-health {border:1px solid var(--admin-line);padding:0 12px;margin:0 0 12px;color:var(--admin-text);overflow-wrap:anywhere}
  .website-health[open] {padding-block-end:12px}
  summary {cursor:pointer;min-height:44px;padding:12px 0;font-weight:700}
  summary span,.health-meta {font-size:.875rem;color:var(--admin-muted);font-weight:400}
  summary span {display:inline-block;margin-inline-start:8px}
  .health-grid {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,225px),1fr));gap:16px}
  .fixture-issue {padding:6px 0;border-bottom:1px solid var(--admin-line)}
  .fixture-issue a {margin-inline-end:12px;font-size:.875rem}
  .health-grid section {min-width:0;border-top:1px solid var(--admin-line);padding-top:12px}
  h3 {font:700 .95rem/1.35 'Fira Sans',sans-serif;margin:0 0 8px}
  p,ul {margin:6px 0;font-size:.875rem;line-height:1.55}
  ul {padding-inline-start:18px;max-height:230px;overflow:auto}
  li {margin-bottom:8px}
  button,a {display:inline-flex;align-items:center;min-height:44px}
  a,.attention {color:var(--admin-gold)}
  :is(summary,button,a):focus-visible {outline:2px solid var(--admin-accent-border);outline-offset:2px}
</style>
