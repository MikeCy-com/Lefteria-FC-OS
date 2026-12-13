<script lang="ts">
  import { getContext, onMount, tick } from 'svelte';
  import { browser } from '$app/env';
  import { goto } from '$app/navigation';
  import {page} from '$app/state';
  import {resolveWorkspaceSection} from '../../../lib/admin/workspace-sections.ts';
  import type { components } from '../../../lib/api/schema';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import { scopedAdminOrganization } from '../../../lib/admin/admin-organization.ts';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import AdminNewsEditor from '../../../lib/admin/AdminNewsEditor.svelte';
  import AdminNewsDraftWorkspace from '../../../lib/admin/AdminNewsDraftWorkspace.svelte';

  type Article = components['schemas']['PublicArticle'];
  type Result = { items: Article[]; total: number; offset: number; limit: number };
  type Organization = 'lefteria_fc' | 'lefteria_fc_academy';
  const auth = getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const pageSize = 20;
  type Section='news-published'|'news-drafts';
  const sections:readonly Section[]=['news-published','news-drafts'];
  let sectionHash=$state(browser?window.location.hash:'');
  onMount(()=>{
    const sync=()=>{sectionHash=window.location.hash;};sync();
    window.addEventListener('hashchange',sync);window.addEventListener('popstate',sync);
    return()=>{window.removeEventListener('hashchange',sync);window.removeEventListener('popstate',sync);};
  });
  $effect(()=>{void page.url.href;if(browser)sectionHash=window.location.hash;});
  const activeSection=$derived(resolveWorkspaceSection(sectionHash,sections,'news-published'));
  function selectSection(event:MouseEvent,section:Section){
    if(event.button!==0||event.ctrlKey||event.metaKey||event.altKey||event.shiftKey)return;
    event.preventDefault();if(!sections.includes(section))return;
    window.location.hash=section;sectionHash=window.location.hash;
  }
  const allowedOrganizations = $derived(
    $auth.status === 'authenticated' && $auth.session &&
    hasAdminPermission($auth.session.user.permissions, 'news:read')
      ? $auth.session.user.organizations.filter((org): org is typeof org & {id: Organization} =>
          org.id === 'lefteria_fc' || org.id === 'lefteria_fc_academy')
      : []
  );
  let organization = $state<Organization | null>(null);
  let offset = $state(0);
  let retry = $state(0);
  let articles = $state<Article[]>([]);
  let total = $state(0);
  let loading = $state(false);
  let unavailable = $state(false);
  let editingId = $state<string | null>(null);
  let search = $state('');
  let searchBox=$state<HTMLInputElement>();
  let editorPanel=$state<HTMLDivElement>();
  let returnTo:HTMLButtonElement;
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{Diacritic}/gu,'').toLocaleLowerCase('el').replaceAll('ς','σ');
  const queryText=$derived(normalize(search.trim()));
  const visibleArticles=$derived(articles.filter(item=>!queryText||
    normalize(item.title+' '+item.category+' '+item.excerpt).includes(queryText)));
  $effect(()=>{
    void organization;void offset;
    search='';
  });
  async function showArticle(id:string,button:HTMLButtonElement){
    if(!editingId){
      editingId=id;
      returnTo=button;
      await tick();
    }
    editorPanel?.focus({preventScroll:true});
    editorPanel?.scrollIntoView({block:'start'});
  }
  async function closeArticle(){
    editingId=null;
    await tick();
    (returnTo?.isConnected?returnTo:searchBox)?.focus();
  }
  const canWrite = $derived(!!organization && $auth.status === 'authenticated' && !!$auth.session &&
    hasAdminPermission($auth.session.user.permissions, 'news:write') &&
    $auth.session.user.organizations.some(org => org.id === organization));

  $effect(() => {
    if (browser && $auth.status === 'anonymous') void goto('/admin/login', { replace: true });
  });

  $effect(() => {
    // Never keep the prior organization's selection across fresh revocations.
    if (!allowedOrganizations.some(org => org.id === organization)) {
      organization = scopedAdminOrganization($auth.session?.user ?? null, allowedOrganizations.map(org => org.id));
      offset = 0;
      editingId = null;
    }
  });

  function changeContentTarget(event: Event) {
    const input = event.currentTarget as HTMLSelectElement;
    const next = input.value as Organization;
    if (next === organization) return;
    if (!allowedOrganizations.some(org => org.id === next) ||
        !window.confirm('Αλλαγή προορισμού περιεχομένου. Μη αποθηκευμένα πρόχειρα ή αλλαγές άρθρου θα χαθούν. Συνέχεια;')) {
      input.value = organization ?? '';
      return;
    }
    editingId = null;
    offset = 0;
    organization = next;
  }

  function verifiedResponse(value: unknown, owner: Organization, requestedOffset: number): value is Result {
    if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
    const data = value as Record<string, unknown>;
    return Array.isArray(data.items) && Number.isSafeInteger(data.total) && (data.total as number) >= 0 &&
      data.offset === requestedOffset && data.limit === pageSize &&
      data.items.length <= pageSize && data.items.every((item: unknown) => {
        if (!item || typeof item !== 'object' || Array.isArray(item)) return false;
        const row = item as Record<string, unknown>;
        return row.organization_id === owner && typeof row.id === 'string' && row.id.length > 0 &&
          typeof row.title === 'string' && typeof row.excerpt === 'string' &&
          typeof row.category === 'string' && (row.created_at === null || typeof row.created_at === 'string');
      });
  }

  $effect(() => {
    // Read only after the controller has a current, scoped admin session.
    // The server also revalidates cookie, role and organization on EVERY GET.
    const currentUser = $auth.session?.user.id;
    const currentPermissions = $auth.session?.user.permissions.join('|');
    const currentGrants = allowedOrganizations.map(org => org.id).join('|');
    const selected = organization;
    const requestedOffset = offset;
    const generation = retry;
    void currentUser; void currentPermissions; void currentGrants; void generation;

    articles = [];
    total = 0;
    loading = false;
    unavailable = false;

    if (!browser || $auth.status !== 'authenticated' || !$auth.session || !selected ||
        !allowedOrganizations.some(org => org.id === selected)) return;

    const controller = new AbortController();
    loading = true;
    void (async () => {
      try {
        const query = new URLSearchParams({organization_id: selected, offset: String(requestedOffset), limit: String(pageSize)});
        const response = await fetch('/api/admin/website/news?' + query.toString(), {
          method: 'GET', credentials: 'same-origin', cache: 'no-store', signal: controller.signal
        });
        if (controller.signal.aborted) return;
        if (response.status === 401) {
          auth.invalidateSession();
          return;
        }
        if (response.status === 403) {
          void auth.bootstrap();
          throw new Error('Authorization changed.');
        }
        if (!response.ok) throw new Error('News unavailable.');
        const raw: unknown = await response.json();
        if (!verifiedResponse(raw, selected, requestedOffset)) throw new Error('Unverified news.');
        if (!controller.signal.aborted) {
          articles = raw.items;
          total = raw.total;
        }
      } catch {
        if (!controller.signal.aborted) unavailable = true;
      } finally {
        if (!controller.signal.aborted) loading = false;
      }
    })();
    return () => controller.abort();
  });
</script>

<svelte:head><title>Άρθρα & νέα | Διαχείριση Λευτεριά FC</title></svelte:head>

{#if $auth.status === 'authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="news" busy={$auth.busy} onLogout={() => void auth.logout()}>
    {#if allowedOrganizations.length}
      <div class="admin-news" data-testid="admin-news-readonly">
        <header class="admin-news-heading admin-page-heading">
          <div>
            <p class="admin-eyebrow">ΙΣΤΟΣΕΛΙΔΑ · ΔΗΜΟΣΙΕΥΜΕΝΟ ΠΕΡΙΕΧΟΜΕΝΟ</p>
            <h1>Άρθρα & νέα</h1>
            <p class="admin-muted">Επεξεργασία άρθρων και ιδιωτικά πρόχειρα. Η νέα δημοσίευση και ο προγραμματισμός δεν είναι διαθέσιμα.</p>
          </div>
          <a class="admin-news-public admin-secondary" href="/news">Δημόσια νέα <span aria-hidden="true">↗</span></a>
        </header>
        <section class="admin-panel admin-news-target" aria-label="Προορισμός περιεχομένου">
          {#if allowedOrganizations.length > 1}
            <label for="news-content-target">Οργανισμός άρθρων & προχείρων
              <select id="news-content-target" data-testid="admin-news-content-target"
                aria-label="Επιλέξτε πού θα προορίζεται το περιεχόμενο"
                value={organization ?? ''} onchange={changeContentTarget}>
                {#each allowedOrganizations as org (org.id)}
                  <option value={org.id}>{org.id === 'lefteria_fc' ? 'Λευτεριά FC · Πρώτη ομάδα' : 'Λευτεριά FC Academy'}</option>
                {/each}
              </select>
            </label>
          {:else}
            <span class="admin-organization-context-label" data-testid="admin-news-organization">{allowedOrganizations[0]?.name ?? 'Δεν υπάρχει πρόσβαση σε περιεχόμενο'}</span>
          {/if}
        </section>
        <nav class="admin-workspace-tabs" aria-label="Εργασίες άρθρων" data-testid="admin-news-workspace-navigation">
          <a href="#news-published" aria-current={activeSection==='news-published'?'page':undefined} onclick={event=>selectSection(event,'news-published')}>Δημοσιευμένα άρθρα</a>
          <a href="#news-drafts" aria-current={activeSection==='news-drafts'?'page':undefined} onclick={event=>selectSection(event,'news-drafts')}>Πρόχειρα & δημιουργία</a>
        </nav>
        <div id="news-drafts" data-workspace-panel hidden={activeSection!=='news-drafts'}>
          {#if organization}
            <AdminNewsDraftWorkspace owner={organization} {canWrite} />
          {/if}
        </div>
        <div id="news-published" data-workspace-panel hidden={activeSection!=='news-published'}>
        {#if editingId && organization}
          <div class="news-editor-panel" tabindex="-1" bind:this={editorPanel}>
            <AdminNewsEditor owner={organization} articleId={editingId} {canWrite}
              onClose={closeArticle} onSaved={() => retry++} />
          </div>
        {/if}
        {#if loading}
          <div class="admin-panel admin-news-state" role="status" data-testid="admin-news-loading">Φόρτωση επαληθευμένων άρθρων…</div>
        {:else if unavailable}
          <div class="admin-panel admin-news-state" role="alert" data-testid="admin-news-unavailable">
            <p>Τα άρθρα δεν είναι διαθέσιμα. Δεν εμφανίζουμε αποθηκευμένα ή μη επαληθευμένα δεδομένα.</p>
            <button type="button" class="admin-secondary" onclick={() => retry++}>Δοκιμή ξανά</button>
          </div>
        {:else if articles.length === 0}
          <div class="admin-panel admin-news-state" role="status" data-testid="admin-news-empty">
            {#if total === 0}Δεν υπάρχουν δημοσιευμένα άρθρα για αυτόν τον οργανισμό.
            {:else}Δεν υπάρχουν άρθρα σε αυτή τη σελίδα.{/if}
          </div>
        {:else}
          <section class="admin-panel" aria-label="Λίστα δημοσιευμένων άρθρων" data-testid="admin-news-list">
            <div class="admin-news-list-heading">
              <h2>Δημοσιεύσεις</h2>
              <span>Σύνολο · {total}</span>
            </div>
            <div class="news-filter" data-testid="admin-news-filter">
              <label>Αναζήτηση στην τρέχουσα σελίδα
                <input type="search" bind:value={search} bind:this={searchBox} placeholder="Τίτλος, κατηγορία ή περίληψη" maxlength="160"/>
              </label>
              {#if search}
                <button class="admin-secondary" type="button" onclick={()=>{search='';searchBox?.focus();}}>Καθαρισμός</button>
              {/if}
            </div>
            {#if queryText}
              <p class="admin-muted" role="status">{visibleArticles.length
                ? visibleArticles.length+' από '+articles.length+' στη σελίδα'
                : 'Δεν βρέθηκαν άρθρα σε αυτή τη σελίδα.'}</p>
            {/if}
            {#if editingId}
              <p class="admin-muted" role="status">Κλείστε το ανοιχτό άρθρο πριν επιλέξετε άλλο.</p>
            {/if}
            <ul class="admin-news-list">
              {#each visibleArticles as item (item.id)}
                {@const action=editingId===item.id?'Επιστροφή στο άρθρο':canWrite?'Προβολή & επεξεργασία':'Προβολή άρθρου'}
                <li class="admin-news-article">
                  <div>
                    <span class="admin-news-category">{item.category}</span>
                    <h3>{item.title}</h3>
                    <p>{item.excerpt}</p>
                    {#if item.created_at && !Number.isNaN(Date.parse(item.created_at))}
                      <time datetime={item.created_at}>{new Intl.DateTimeFormat('el-GR', {dateStyle: 'medium', timeZone: 'Asia/Nicosia'}).format(new Date(item.created_at))}</time>
                    {/if}
                  </div>
                  <div class="admin-news-article-actions">
                    <button type="button" class="admin-secondary"
                      disabled={!!editingId&&editingId!==item.id}
                      aria-label={action+' · '+item.title}
                      onclick={event=>void showArticle(item.id,event.currentTarget)}>{action} <span aria-hidden="true">→</span></button>
                  </div>
                </li>
              {/each}
            </ul>
          </section>
        {/if}
        {#if !unavailable && !loading && total > pageSize}
          <nav class="admin-news-pagination" aria-label="Σελίδες άρθρων">
            <button type="button" class="admin-secondary" disabled={offset === 0 || $auth.busy}
              onclick={() => { offset = Math.max(0, offset - pageSize); }}>Προηγούμενη</button>
            <span>Σελίδα {Math.floor(offset / pageSize) + 1} / {Math.ceil(total / pageSize)}</span>
            <button type="button" class="admin-secondary" disabled={offset + pageSize >= total || $auth.busy}
              onclick={() => { offset += pageSize; }}>Επόμενη</button>
          </nav>
        {/if}
        </div>
      </div>
    {:else}
      <section class="admin-panel" data-testid="admin-news-denied">
        <h1>Δεν έχετε πρόσβαση στα άρθρα ιστοσελίδας.</h1>
        <a href="/admin">Επιστροφή στη διαχείριση</a>
      </section>
    {/if}
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status === 'unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={() => void auth.bootstrap()} onLogout={() => void auth.logout()} />
{/if}

<style>
  .admin-news{width:100%;max-width:none;min-width:0}
  .admin-news-heading{display:flex;justify-content:space-between;align-items:flex-end;flex-wrap:wrap;gap:16px;margin-bottom:20px}
  .admin-news-heading h1{margin:0 0 12px}
  .admin-news-heading .admin-muted{max-width:67ch;margin:0;font-size:.875rem}
  .admin-news-public{min-height:44px;display:inline-flex;align-items:center;gap:9px}
  .admin-news .admin-panel{margin:0 0 14px}
  .admin-news label{display:block;margin:0 0 7px;font-size:12px}
  .admin-news select{max-width:340px}
  .admin-news-target{display:flex;align-items:end;flex-wrap:wrap;gap:8px 20px;padding:12px 14px}
  .admin-news-target label{display:grid;flex:0 1 21rem;gap:6px;min-width:0;margin:0;font-size:.875rem}
  .admin-news-target select{min-height:44px;padding:9px 12px;background:var(--admin-surface);color:var(--admin-text);border:1px solid var(--admin-line);font:800 15px/1.2 'Fira Sans Extra Condensed',sans-serif}
  .news-filter{display:flex;flex-wrap:wrap;align-items:end;gap:8px;margin-top:12px}
  .news-filter label{display:grid;gap:6px;flex:1 1 15rem;min-width:0;max-width:38rem;margin:0;font-size:.875rem}
  .news-editor-panel{scroll-margin-block-start:calc(var(--admin-header-height) + 16px)}
  .admin-news .admin-workspace-tabs a{flex:1 1 0;min-width:0;text-align:center}
  .admin-news .admin-workspace-tabs{align-items:stretch}
  .admin-news-list-heading{display:flex;align-items:center;justify-content:space-between;gap:15px}
  .admin-news-list-heading h2{margin:0}
  .admin-news-list-heading span{color:var(--admin-muted);font-size:12px}
  .admin-news-list{list-style:none;margin:16px 0 0;padding:0}
  .admin-news-article{display:flex;align-items:start;justify-content:space-between;gap:16px;padding:18px 0;border-top:1px solid var(--admin-line)}
  .admin-news-article>div{min-width:0}
  .admin-news-category{font-size:11px;color:var(--admin-accent)}
  .admin-news-article h3{font-size:19px;margin:6px 0 8px;overflow-wrap:anywhere}
  .admin-news-article p{margin:0 0 8px;font-size:13px;color:var(--admin-muted);overflow-wrap:anywhere}
  .admin-news-article time{font-size:11px;color:var(--admin-muted)}
  .admin-news-article-actions{display:flex;align-items:center;flex-wrap:wrap;justify-content:flex-end;gap:10px}
  .admin-news-article-actions button{min-height:44px;white-space:normal;font:700 .95rem/1.2 var(--admin-display)}
  .admin-news-article-actions button span{margin-inline-start:6px;color:var(--admin-gold)}
  @media(min-width:721px){.admin-news-article-actions{flex:0 0 14rem}}
  @media(max-width:720px){
    .admin-news-article-actions,.admin-news-article-actions button{width:100%}
    .admin-news-heading{gap:10px;margin-bottom:12px}
    .admin-news-heading h1{margin-bottom:5px}
    .admin-news .admin-workspace-tabs a{padding:7px 5px}
  }
  .admin-news-state{padding:23px;color:var(--admin-muted)}
  .admin-news-pagination{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:12px}
  .admin-news-pagination span{color:var(--admin-muted);font-size:12px}
  @media(max-width:720px){.admin-news-article{flex-direction:column;gap:8px}.admin-news select{max-width:100%}.admin-news-heading{align-items:flex-start}}
</style>
