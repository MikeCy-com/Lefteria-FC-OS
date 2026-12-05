<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import { formatShopPrice, merchandiseFilter } from '../../lib/public/shop';
  import type { PublicShopData } from '../../lib/server/public-shop';

  let { data }: { data: PublicShopData & {
    editorialLead:string|null;
    merchandise?:ReturnType<typeof merchandiseFilter>|null;
  } } = $props();
  const catalog = $derived(data.merchandise ?? merchandiseFilter(data.products,new URLSearchParams()));
</script>

<svelte:head>
  <title>ΕΠΙΣΗΜΟ ΚΑΤΑΣΤΗΜΑ | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Επίσημα προϊόντα και εισιτήρια της Λευτεριάς FC και της Ακαδημίας." />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc" navigationGroups={data.navigationGroups}>
  <div class="club-store" data-testid="shop-page">
    <header class="store-masthead" aria-labelledby="shop-title">
      <h1 id="shop-title" data-testid="shop-title">Επίσημο κατάστημα</h1>
      {#if data.editorialLead}<p>{data.editorialLead}</p>{/if}
      <nav class="store-tabs" aria-label="Κατηγορίες καταστήματος">
        <a href="/shop" aria-current={data.tab === 'tickets' ? 'page' : undefined}
          class:active={data.tab === 'tickets'} data-testid="tab-tickets">Εισιτήρια</a>
        <a href="/shop?tab=merchandise" aria-current={data.tab === 'merchandise' ? 'page' : undefined}
          class:active={data.tab === 'merchandise'} data-testid="tab-merchandise">Ρουχισμός και προϊόντα</a>
      </nav>
    </header>

    <div class="store-content" data-collection={data.tab}>
      {#if !data.catalogAvailable}
        <Unavailable />
      {:else}
        <div class="store-notice" role="status" data-testid="shop-checkout-status">
          <div>
            <strong>Under Developments</strong>
            <p>Οι ηλεκτρονικές αγορές δεν είναι ακόμη διαθέσιμες.</p>
          </div>
          <a href="/contact">Πληροφορίες αγοράς <span aria-hidden="true">→</span></a>
        </div>

        {#if data.tab === 'tickets'}
          <section class="store-section" aria-labelledby="shop-tickets-heading" data-testid="tickets-section">
            <div class="store-section-heading">
              <h2 id="shop-tickets-heading">Εισιτήρια</h2>
              <span>{data.tickets.length} {data.tickets.length === 1 ? 'καταχώριση' : 'καταχωρίσεις'}</span>
            </div>
            {#if data.tickets.length === 0}
              <p class="store-empty">Δεν υπάρχουν δημοσιευμένα εισιτήρια αυτή τη στιγμή.</p>
            {:else}
              <div class="store-ticket-list">
                {#each data.tickets as ticket (ticket.id)}
                  <article class="store-ticket" data-testid={'ticket-' + ticket.id}>
                    <div class="store-ticket-copy">
                      <p class="store-meta">{ticket.ticket_type === 'seasonal' ? 'Εισιτήριο διαρκείας' : ticket.ticket_type === 'match' ? 'Εισιτήριο αγώνα' : ticket.ticket_type} · {ticket.organization_id === 'lefteria_fc_academy' ? 'Ακαδημία' : 'Λευτεριά FC'}</p>
                      <h3>{ticket.name}</h3>
                      {#if ticket.description}<p>{ticket.description}</p>{/if}
                    </div>
                    <div class="store-ticket-value">
                      <strong>{formatShopPrice(ticket.price)}</strong>
                      <span class:unavailable={!ticket.available}>{ticket.available ? 'Διαθέσιμο' : 'Μη διαθέσιμο'}</span>
                    </div>
                  </article>
                {/each}
              </div>
            {/if}
          </section>
        {:else}
          <section class="store-section" aria-labelledby="shop-products-heading" data-testid="merchandise-section">
            <div class="store-section-heading">
              <h2 id="shop-products-heading">Επίσημα προϊόντα</h2>
              <span>{catalog.items.length} {catalog.items.length === 1 ? 'προϊόν' : 'προϊόντα'}</span>
            </div>
            {#if !data.products.length}
              <p class="store-empty">Δεν υπάρχουν δημοσιευμένα προϊόντα αυτή τη στιγμή.</p>
            {:else}
              <div class="store-merchandising" class:with-filters={catalog.categories.length > 1 || catalog.sizes.length > 1}>
                {#if catalog.categories.length > 1 || catalog.sizes.length > 1}
                  <form action="/shop" method="GET" class="store-filters" aria-label="Φίλτρα προϊόντων">
                    <input type="hidden" name="tab" value="merchandise" />
                    {#if catalog.categories.length > 1}
                      <label>Κατηγορία
                        <select name="category" value={catalog.category}>
                          <option value="">Όλες οι κατηγορίες</option>
                          {#each catalog.categories as category (category)}<option value={category}>{category}</option>{/each}
                        </select>
                      </label>
                    {/if}
                    {#if catalog.sizes.length > 1}
                      <label>Μέγεθος
                        <select name="size" value={catalog.size}>
                          <option value="">Όλα τα μεγέθη</option>
                          {#each catalog.sizes as size (size)}<option value={size}>{size}</option>{/each}
                        </select>
                      </label>
                    {/if}
                    <button class="public-button" type="submit">Εφαρμογή φίλτρων</button>
                    {#if catalog.category || catalog.size}<a href="/shop?tab=merchandise">Καθαρισμός φίλτρων</a>{/if}
                  </form>
                {/if}
                <div class="store-products">
                {#each catalog.items as product (product.id)}
                  <article class="store-product" data-testid={'product-' + product.id}>
                    <div class="store-product-image"><PublicImage src={product.image_url} alt={product.name} /></div>
                    <div class="store-product-copy">
                      <p class="store-meta">{product.category} · {product.organization_id === 'lefteria_fc_academy' ? 'Ακαδημία' : 'Λευτεριά FC'}</p>
                      <h3>{product.name}</h3>
                      {#if product.description}<p>{product.description}</p>{/if}
                      {#if product.sizes.length}<p class="store-sizes">Μεγέθη: {product.sizes.join(' · ')}</p>{/if}
                      <div class="store-product-value">
                        <strong>{formatShopPrice(product.price)}</strong>
                        <span class:unavailable={!product.in_stock}>{product.in_stock ? 'ΣΕ ΑΠΟΘΕΜΑ' : 'ΕΞΑΝΤΛΗΘΗΚΕ'}</span>
                      </div>
                    </div>
                  </article>
                {:else}
                  <p class="store-empty">Δεν βρέθηκαν προϊόντα για τα επιλεγμένα φίλτρα.</p>
                {/each}
                </div>
              </div>
            {/if}
          </section>
        {/if}
      {/if}
    </div>
  </div>
</PublicShell>

<style>
  .club-store {
    --store-ink:var(--lf-color-bg,#080808);
    --store-text:var(--lf-color-text,#ffffff);
    --store-accent:var(--lf-color-accent,#f6bb38);
    --store-surface:var(--lf-color-surface,#171717);
    --store-line:var(--lf-color-border,#393939);
    --store-muted:var(--lf-color-muted,#c7c7c7);
    max-width:var(--lf-layout-page-max-width,92rem);
    margin-inline:auto;
    padding:clamp(20px,4vw,48px) var(--lf-layout-page-side-padding,clamp(16px,5vw,64px)) clamp(40px,7vw,100px);
    color:var(--store-text);
  }
  .store-masthead { display:grid;gap:12px;border-block-start:3px solid var(--store-accent);padding-block:26px 0; }
  .store-masthead h1 { margin:0;font:800 clamp(38px,6.6vw,80px)/1 var(--lf-h1-family,'Fira Sans Extra Condensed',sans-serif);overflow-wrap:anywhere; }
  .store-masthead p { margin:0;max-width:60ch;color:var(--store-muted); }
  .store-tabs { display:flex;flex-wrap:wrap;gap:0 20px;margin-top:8px;border-block-end:1px solid var(--store-line); }
  .store-tabs a { display:inline-flex;align-items:center;min-height:48px;padding:8px 0;border-bottom:3px solid transparent;
    color:var(--store-muted);font-weight:700;text-decoration:none; }
  .store-tabs a.active,.store-tabs a:hover { border-bottom-color:var(--store-accent);color:var(--store-text); }
  .store-content { min-width:0;margin-block-start:22px; }
  .store-notice { display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;column-gap:24px;
    padding:11px 15px;border-inline-start:2px solid var(--store-accent);background:var(--store-surface); }
  .store-notice strong,.store-notice a { color:var(--store-accent); }
  .store-notice a { display:inline-flex;align-items:center;gap:8px;min-height:44px;font-weight:700;text-underline-offset:4px; }
  .store-notice p,.store-empty { margin:0;color:var(--store-muted); }
  .store-section { margin-top:clamp(22px,4vw,44px); }
  .store-section-heading { display:flex;align-items:baseline;justify-content:space-between;flex-wrap:wrap;gap:5px 15px;
    border-bottom:1px solid var(--store-line);padding-bottom:10px; }
  .store-section-heading h2 { margin:0; }
  .store-section-heading span { color:var(--store-muted);font-size:.85rem; }
  .store-empty { padding-block:16px; }
  .store-ticket-list,.store-products { display:grid; }
  .store-ticket,.store-product { overflow:hidden;min-width:0;border-bottom:1px solid var(--store-line); }
  .store-ticket { display:grid;grid-template-columns:minmax(0,1fr) minmax(112px,.2fr); }
  .store-ticket-copy,.store-ticket-value,.store-product-copy { min-width:0;padding:clamp(13px,2.4vw,20px) 0; }
  .store-ticket-value { display:grid;align-content:center;justify-items:end;gap:3px; }
  .store-ticket h3,.store-product h3 { margin:4px 0;font-size:clamp(22px,3vw,30px);line-height:1.12; }
  .store-ticket p,.store-product p { margin:5px 0 0;overflow-wrap:anywhere; }
  .store-sizes { color:var(--store-muted); }
  .store-ticket .store-meta,.store-product .store-meta { margin:0;color:var(--store-muted);font-size:.82rem;font-weight:600; }
  .store-merchandising { display:grid;gap:22px;margin-block-start:16px; }
  .store-merchandising.with-filters { grid-template-columns:minmax(155px,.22fr) minmax(0,1fr); }
  .store-filters { display:grid;align-content:start;gap:10px;padding:13px;border-inline-start:2px solid var(--store-accent);background:var(--store-surface); }
  .store-filters label { display:grid;gap:6px;min-width:0;font-size:.85rem;font-weight:700; }
  .store-filters select { width:100%;min-height:44px;background:var(--store-ink);color:var(--store-text);border:1px solid var(--store-line);padding:7px; }
  .store-filters a { color:var(--lf-color-link);display:flex;align-items:center;min-height:44px; }
  .store-products { align-content:start;grid-template-columns:repeat(auto-fill,minmax(min(100%,210px),1fr));gap:18px; }
  .store-product { display:grid;grid-template-rows:auto 1fr; }
  .store-product-image { aspect-ratio:4/3;overflow:hidden;background:var(--store-surface); }
  .store-product-image :global(img) { display:block;width:100%;height:100%;object-fit:contain; }
  .store-product-copy { display:flex;flex-direction:column; }
  .store-product-value { display:flex;align-items:center;justify-content:space-between;gap:5px 10px;flex-wrap:wrap;margin-top:auto;padding-top:12px; }
  :is(.store-ticket-value,.store-product-value) strong { color:var(--store-accent);font-size:clamp(18px,2vw,24px);font-variant-numeric:tabular-nums;white-space:nowrap; }
  :is(.store-ticket-value,.store-product-value) span { color:var(--store-text);font-size:.72rem; }
  :is(.store-ticket-value,.store-product-value) .unavailable { color:var(--store-muted); }
  @media(max-width:699px) {
    .store-merchandising.with-filters { grid-template-columns:minmax(0,1fr);gap:14px; }
    .store-filters { grid-template-columns:repeat(auto-fit,minmax(min(135px,100%),1fr));align-items:end; }
  }
  @media(max-width:440px) {
    .store-ticket { grid-template-columns:minmax(0,1fr); }
    .store-ticket-value { display:flex;align-items:center;justify-content:space-between;padding-top:0; }
  }
</style>

