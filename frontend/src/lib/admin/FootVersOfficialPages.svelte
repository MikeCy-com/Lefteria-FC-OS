<script lang="ts">
  import ExpandableText from '../ui/ExpandableText.svelte';
  import AdminListControls from './AdminListControls.svelte';
  import {orderRecords,type ListOrder} from './records-table.ts';
  import { onMount } from 'svelte';
  import { createApiClient } from '../api/client';
  import type { components } from '../api/schema';
  import type { AdminAuthController } from './controller';

  type Page = components['schemas']['FootVersOfficialPage'];
  type Match = components['schemas']['FootVersPageMatch'];
  type Share = components['schemas']['FootVersShareMatch'];
  let { auth, onDenied }: {auth: AdminAuthController; onDenied: () => void} = $props();
  const api = createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope = new AbortController();
  const sources = ['lefteria_fc','lefteria_fc_academy'];
  const labels = new Map([
    ['Scheduled','Προγραμματισμένος'],['Live','Σε εξέλιξη'],['HalfTime','Ημίχρονο'],
    ['Completed','Τελικό'],['Cancelled','Ακυρώθηκε']
  ]);
  const calendar = new Intl.DateTimeFormat('el-CY',{timeZone:'UTC',dateStyle:'medium'});
  const kickoff=(match:Match)=>match.date+'T'+match.time;
  const orders:ListOrder<Match>[]=[
    {label:'Πιο πρόσφατοι',by:kickoff,descending:true},
    {label:'Χρονολογικά',by:kickoff},
    {label:'Γηπεδούχος',by:match=>match.home},
    {label:'Φιλοξενούμενος',by:match=>match.away}
  ];
  let phase=$state('all'),order=$state(-1);
  function resetFilters(){phase='all';filter='all';}
  let pages = $state.raw<Page[] | null>(null);
  let selected = $state(sources[0]), query = $state(''), filter = $state('all');
  let busy = $state(false), error = $state(''), notice = $state('');
  const active = $derived(pages?.find(item=>item.id===selected));
  const matches = $derived(orderRecords((active?.matches??[]).filter(match=>
    (filter==='all'||match.shared===(filter==='shared'))&&
    (phase==='all'||match.status===phase||(phase==='Live'&&match.status==='HalfTime'))),
    orders[order],query,match=>[match.home,match.away,match.date,match.time,calendar.format(new Date(match.date))].join(' ')));

  function valid(page:Page) {
    return sources.includes(page.id) && typeof page.name==='string' && page.name.trim() &&
      typeof page.description==='string' && Number.isSafeInteger(page.revision) && Number(page.revision)>0 &&
      Number.isSafeInteger(page.followers) && Number(page.followers)>=0 && Array.isArray(page.matches) &&
      page.matches.length<=100 && page.matches.every(match =>
        match && typeof match.id==='string' && match.id.trim() && typeof match.home==='string' &&
        typeof match.away==='string' && typeof match.shared==='boolean' && labels.has(match.status) &&
        /^\d{4}-\d{2}-\d{2}$/.test(match.date) && Number.isFinite(Date.parse(match.date)) &&
        /^(?:[01]\d|2[0-3]):[0-5]\d$/.test(match.time) &&
        [match.home_score,match.away_score].every(score=>score==null || (Number.isSafeInteger(score)&&Number(score)>=0))) &&
      new Set(page.matches.map(match=>match.id)).size===page.matches.length;
  }

  async function load(change?:Share) {
    if (busy || scope.signal.aborted) return;
    busy=true; error=''; notice='';
    const options = {
      params:{query:{organization_id:'lefteria_fc'}},credentials:'same-origin' as const,
      redirect:'error' as const,cache:'no-store' as const,headers:{'X-Lefteria-Admin':'1'},
      signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15_000)])
    };
    try {
      const result = change
        ? await api.PUT('/api/admin/footvers/pages',{...options,body:change})
        : await api.GET('/api/admin/footvers/pages',options);
      if (scope.signal.aborted) return;
      const {status} = result.response;
      // A paused posting policy also rejects a share. Clear the private list and
      // let staff reload it to withdraw older posts if their grant is still valid.
      if (status===403 && change?.shared) {
        pages=null;
        error='Δεν επιτρέπεται η κοινοποίηση. Έλεγξε αν είναι ενεργές οι δημοσιεύσεις και ανανέωσε τη λίστα.';
        void auth.bootstrap();
        return;
      }
      if (status===401 || status===403) {
        pages=null; onDenied();
        if(status===401) auth.invalidateSession(); else void auth.bootstrap();
        return;
      }
      if(status===409) {
        pages=null; error='Η σελίδα ή ο αγώνας άλλαξε. Ανανέωσε για να δεις τις τελευταίες πληροφορίες.';
        return;
      }
      const updated = result.data?.pages;
      if(!result.response.ok || !Array.isArray(updated) || updated.length!==sources.length ||
        !updated.every(valid) || new Set(updated.map(item=>item.id)).size!==sources.length) throw Error();
      if(change) {
        const owner=updated.find(item=>item.id===change.page_id);
        const match=owner?.matches.find(item=>item.id===change.fixture_id);
        // A returned match may leave the bounded list when it is unshared.
        if(!owner || Number(owner.revision)<=Number(change.revision) ||
          (match ? match.shared!==change.shared : change.shared)) throw Error();
        notice=change.shared?'Ο αγώνας κοινοποιήθηκε στη σελίδα.':'Η κοινοποίηση αποσύρθηκε.';
      }
      pages=updated;
    } catch {
      pages=null;
      error=change?'Η αλλαγή δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα πριν δοκιμάσεις ξανά.':
        'Δεν ήταν δυνατή η φόρτωση των επίσημων σελίδων. Δοκίμασε ξανά.';
    } finally {busy=false;}
  }

  function share(match:Match) {
    if(!active || busy || !active.matches.includes(match)) return;
    const action=match.shared?'Να αποσυρθεί η κοινοποίηση από τη σελίδα':'Να κοινοποιηθεί ο αγώνας στη σελίδα';
    if(!confirm(action+' «'+active.name+'»;\n'+match.home+' – '+match.away+'\n'+calendar.format(new Date(match.date))+' · '+match.time))return;
    void load({page_id:active.id,fixture_id:match.id,revision:active.revision,shared:!match.shared});
  }

  function select(id:string) {
    if (busy || id===selected) return;
    selected=id; query=''; order=-1; resetFilters(); notice='';
  }

  onMount(()=>{void load();return ()=>scope.abort();});
</script>

<section class="official" data-testid="footvers-official-pages" aria-busy={busy}>
  <header>
    <p>Διάλεξε σελίδα και κοινοποίησε έναν ήδη δημοσιευμένο αγώνα.</p>
    <button class="admin-secondary" disabled={busy} onclick={()=>void load()}>Ανανέωση</button>
  </header>
  {#if busy}<p role="status">Ενημέρωση αγώνων…</p>{/if}
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if pages && active}
    <div class="sources" role="group" aria-label="Επίσημες σελίδες">
      {#each pages as item (item.id)}
        <button type="button" aria-pressed={selected===item.id} disabled={busy} onclick={()=>select(item.id)}>
          <img alt="" src="/mobile/club-logo.png" width="44" height="52"/>
          <span><strong>{item.name}</strong><small>Ακόλουθοι · {item.followers}</small></span>
        </button>
      {/each}
    </div>
    <section aria-labelledby="official-heading">
      <h2 id="official-heading">{active.name}</h2>
      <p><ExpandableText text={active.description} context={active.name}/></p>
      {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
      {#if active.matches.length}
        <AdminListControls label="Φίλτρα αγώνων" searchLabel="Αναζήτηση αγώνα" bind:query max={100}
          {orders} bind:order filtered={filter!=='all'||phase!=='all'} reset={resetFilters} disabled={busy}>
          <label>Προβολή<select bind:value={filter} disabled={busy}>
            <option value="all">Όλοι οι αγώνες</option>
            <option value="shared">Κοινοποιημένοι</option>
            <option value="available">Διαθέσιμοι για κοινοποίηση</option>
          </select></label>
          <label>Κατάσταση αγώνα<select bind:value={phase} disabled={busy}>
            <option value="all">Όλες</option><option value="Scheduled">Προγραμματισμένοι</option>
            <option value="Live">Σε εξέλιξη ή ημίχρονο</option><option value="Completed">Ολοκληρωμένοι</option>
            <option value="Cancelled">Ακυρωμένοι</option>
          </select></label>
        </AdminListControls>
        <p role="status">{matches.length} από {active.matches.length} · Έως 100 αγώνες ανά σελίδα · Ώρα Κύπρου</p>
        <ul aria-label="Δημοσιευμένοι αγώνες">
          {#each matches as match (active.id+'/'+match.id)}
            <li>
              <div>
                <small><time datetime={match.date+'T'+match.time}>{calendar.format(new Date(match.date))} · {match.time}</time>
                  · {labels.get(match.status)}</small>
                <h3>{match.home}
                  <span>{['Completed','Live','HalfTime'].includes(match.status) && match.home_score!=null && match.away_score!=null
                    ? match.home_score+' – '+match.away_score : '–'}</span>
                  {match.away}</h3>
                {#if match.shared}<b>Στη σελίδα</b>{/if}
              </div>
              <button type="button" class={match.shared?'admin-secondary':'admin-primary'} disabled={busy}
                aria-label={(match.shared?'Απόσυρση κοινοποίησης':'Κοινοποίηση')+' · '+match.home+' – '+match.away}
                onclick={()=>share(match)}>{match.shared?'Απόσυρση κοινοποίησης':'Κοινοποίηση'}</button>
            </li>
          {:else}
            <li role="status">Δεν βρέθηκαν αγώνες με αυτά τα φίλτρα.</li>
          {/each}
        </ul>
      {:else}
        <p class="admin-panel" role="status">Δεν υπάρχουν δημοσιευμένοι αγώνες για τη συγκεκριμένη σελίδα.</p>
      {/if}
    </section>
  {/if}
</section>

<style>
  .official{min-width:0;overflow-wrap:anywhere}
  header,li,.sources button{display:flex;align-items:center;gap:.75rem 1rem}
  header,li{flex-wrap:wrap;justify-content:space-between}
  .sources{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,18rem),1fr));gap:.75rem;margin-block:1.25rem 1.75rem}
  .sources button{padding:1rem;text-align:start;border-color:var(--admin-line)}
  .sources button[aria-pressed=true]{border-color:var(--admin-gold);background:var(--admin-tint)}
  .sources img{flex:none;object-fit:contain}
  .sources strong{display:block;font:750 1.25rem/1.2 var(--admin-display)}
  .sources small{display:block;margin-top:.25rem;font-weight:400}
  p,small{color:var(--admin-muted);font-size:.9375rem}
  h2+p{margin-top:0}
  ul{padding:0;list-style:none;margin:0}
  li{padding-block:1rem;border-top:1px solid var(--admin-line)}
  li div{flex:1 1 17rem}
  li h3{margin:.25rem 0;font-size:1.125rem}
  li span,li b,p.admin-success{color:var(--admin-gold)}
  li b{font-size:.875rem}
  @media(max-width:600px){li button{width:100%}}
</style>
