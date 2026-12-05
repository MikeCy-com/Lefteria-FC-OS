<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import { formatShopPrice } from '../../lib/public/shop';
  import type { PublicShopData } from '../../lib/server/public-shop';

  let { data }: { data: PublicShopData & {editorialLead:string|null} } = $props();
</script>

<svelte:head>
  <title>ΕΠΙΣΗΜΟ ΚΑΤΑΣΤΗΜΑ | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Επίσημα προϊόντα και εισιτήρια της Λευτεριάς FC και της Ακαδημίας." />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc" navigationGroups={data.navigationGroups}>
  <div class="club-store" data-testid="shop-page">
    <header class="store-masthead" aria-labelledby="shop-title">
      <div class="store-masthead-copy">
        <h1 id="shop-title" data-testid="shop-title">Επίσημο κατάστημα</h1>
        <p>{data.editorialLead ?? 'Εισιτήρια αγώνων και επίσημα προϊόντα ΛΕΥΤΕΡΙΑ FC.'}</p>
      </div>
      {#if data.tab === 'merchandise'}
        <img src="/club/wear-the-colors.png" alt="" decoding="async" />
      {/if}
    </header>

    <div class="store-content">
      <nav class="store-tabs" aria-label="Κατηγορίες καταστήματος">
        <a href="/shop" aria-current={data.tab === 'tickets' ? 'page' : undefined}
          class:active={data.tab === 'tickets'} data-testid="tab-tickets">Εισιτήρια</a>
        <a href="/shop?tab=merchandise" aria-current={data.tab === 'merchandise' ? 'page' : undefined}
          class:active={data.tab === 'merchandise'} data-testid="tab-merchandise">Ρουχισμός και προϊόντα</a>
      </nav>

      {#if !data.catalogAvailable}
        <Unavailable />
      {:else}
        <div class="store-notice" role="status" data-testid="shop-checkout-status">
          <strong>Under Developments</strong>
          <p>Το ηλεκτρονικό καλάθι και οι πληρωμές δεν έχουν ενεργοποιηθεί ακόμη. Για πληροφορίες αγοράς, <a href="/contact">επικοινωνήστε με τον σύλλογο</a>.</p>
        </div>

        {#if data.tab === 'tickets'}
          <section class="store-section" aria-labelledby="shop-tickets-heading" data-testid="tickets-section">
            <h2 id="shop-tickets-heading">Εισιτήρια</h2>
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
            <h2 id="shop-products-heading">Επίσημα προϊόντα</h2>
            {#if data.products.length === 0}
              <p class="store-empty">Δεν υπάρχουν δημοσιευμένα προϊόντα αυτή τη στιγμή.</p>
            {:else}
              <div class="store-products">
                {#each data.products as product (product.id)}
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
                {/each}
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
    display:grid;
    gap:clamp(28px,5vw,68px);
    width:min(100%,var(--lf-layout-page-max-width,1520px));
    margin-inline:auto;
    padding:clamp(20px,4vw,48px) var(--lf-layout-page-side-padding,clamp(16px,5vw,64px)) clamp(40px,7vw,100px);
    color:var(--store-text);
  }
  .store-masthead { display:grid; overflow:hidden; min-width:0; border-top:3px solid var(--store-accent); border-bottom:1px solid var(--store-line); background:var(--store-surface); }
  .store-masthead:has(img) { grid-template-columns:minmax(0,1.3fr) minmax(0,1fr); }
  .store-masthead-copy { display:grid; align-content:center; min-height:clamp(180px,23vw,300px); padding:clamp(18px,4vw,56px); }
  .store-masthead h1 { margin:0; max-width:15ch; font:850 clamp(36px,6.6vw,84px)/.98 var(--lf-h1-family,'Fira Sans Extra Condensed',sans-serif); overflow-wrap:anywhere; }
  .store-masthead p { margin:14px 0 0; color:var(--store-muted); font-size:clamp(15px,2vw,20px); }
  .store-masthead img { width:100%; height:100%; max-height:430px; object-fit:cover; }
  .store-content { min-width:0; }
  .store-tabs { display:flex; flex-wrap:wrap; gap:0 12px; margin-bottom:18px; border-bottom:1px solid var(--store-line); }
  .store-tabs a { display:inline-flex; align-items:center; min-height:48px; padding:8px 10px; border-bottom:3px solid transparent; color:var(--store-muted); font-weight:700; text-decoration:none; }
  .store-tabs a.active,.store-tabs a:hover { border-bottom-color:var(--store-accent); color:var(--store-text); }
  .store-notice { display:grid; gap:4px; padding:12px 15px; border-inline-start:3px solid var(--store-accent); background:var(--store-surface); }
  .store-notice strong,.store-notice a { color:var(--store-accent); }
  .store-notice p,.store-empty { margin:0; color:var(--store-muted); }
  .store-section { margin-top:clamp(22px,4vw,44px); }
  .store-section h2 { margin:0 0 11px; font-size:clamp(24px,3vw,34px); }
  .store-ticket-list,.store-products { display:grid; gap:14px; }
  .store-ticket-list { grid-template-columns:repeat(auto-fit,minmax(min(100%,420px),1fr)); }
  .store-ticket,.store-product { overflow:hidden; min-width:0; border:1px solid var(--store-line); border-radius:12px; background:var(--store-surface); }
  .store-ticket { display:grid; grid-template-columns:minmax(0,1fr) minmax(110px,.33fr); }
  .store-ticket-copy,.store-ticket-value,.store-product-copy { min-width:0; padding:clamp(14px,2.4vw,23px); }
  .store-ticket-value { display:grid; align-content:center; justify-items:start; gap:8px; border-inline-start:1px dashed var(--store-line); background:var(--store-ink); }
  .store-ticket h3,.store-product h3 { margin:4px 0; font-size:clamp(23px,3vw,31px); line-height:1.12; }
  .store-ticket p,.store-product p { margin:5px 0 0; overflow-wrap:anywhere; }
  .store-sizes { color:var(--store-muted); }
  .store-ticket .store-meta,.store-product .store-meta { margin:0; color:var(--store-accent); font-size:13px; font-weight:700; }
  .store-products { grid-template-columns:repeat(auto-fill,minmax(min(100%,248px),1fr)); }
  .store-product { display:grid; grid-template-rows:auto 1fr; }
  .store-product-image { aspect-ratio:4/3; overflow:hidden; border-bottom:1px solid var(--store-line); background:var(--store-ink); }
  .store-product-image :global(img) { display:block; width:100%; height:100%; object-fit:contain; }
  .store-product-copy { display:flex; flex-direction:column; }
  .store-product-value { display:flex; align-items:center; justify-content:space-between; gap:8px; flex-wrap:wrap; margin-top:auto; padding-top:12px; }
  :is(.store-ticket-value,.store-product-value) strong { color:var(--store-accent); font-size:clamp(18px,2vw,26px); font-variant-numeric:tabular-nums; white-space:nowrap; }
  :is(.store-ticket-value,.store-product-value) span { padding:3px 6px; border:1px solid var(--store-line); border-radius:5px; font-size:12px; color:var(--store-text); }
  :is(.store-ticket-value,.store-product-value) .unavailable { color:var(--store-muted); }
  @media(max-width:650px) {
    .store-masthead:has(img) { grid-template-columns:1fr; }
    .store-masthead img { aspect-ratio:2/1; }
    .store-ticket { grid-template-columns:1fr; }
    .store-ticket-value { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; border-inline-start:0; border-top:1px dashed var(--store-line); }
  }
</style>

