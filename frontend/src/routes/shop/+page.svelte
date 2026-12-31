<script lang="ts">
  import ChoiceSearch from '../../lib/ui/ChoiceSearch.svelte';
  import NativeRouteSections from '../../lib/public/NativeRouteSections.svelte';
  import PublicSectionHeading from "../../lib/public/PublicSectionHeading.svelte";
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import ProductPhoto from '../../lib/public/ProductPhoto.svelte';
  import Icon from '../../lib/public/PublicIcon.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import { formatShopPrice, merchandiseFilter, ticketFilter } from '../../lib/public/shop';
  import type { PublicShopData } from '../../lib/server/public-shop';

  let { data }: { data: PublicShopData & {
    editorialLead:string|null;
    ticketSelection?:ReturnType<typeof ticketFilter>|null;
    merchandise?:ReturnType<typeof merchandiseFilter>|null;
  } } = $props();
  const tickets = $derived(data.ticketSelection ?? ticketFilter(data.tickets,new URLSearchParams()));
  const ticketFilters = $derived(!!(tickets.team || tickets.type || tickets.available));
  const teamLabel = (owner:string) => owner === 'lefteria_fc_academy' ? 'Ακαδημία' : 'Λευτεριά FC';
  const typeLabel = (type:string) => type === 'seasonal' ? 'Εισιτήριο διαρκείας' : type === 'match' ? 'Εισιτήριο αγώνα' : type;
  const catalog = $derived(data.merchandise ?? merchandiseFilter(data.products,new URLSearchParams()));
  const choices = $derived([
    catalog.search && '«' + catalog.search + '»', catalog.team && teamLabel(catalog.team),
    catalog.category, catalog.size, catalog.stockOnly && 'Σε απόθεμα',
    catalog.sort && (catalog.sort === 'low' ? 'Χαμηλότερη τιμή' : 'Υψηλότερη τιμή')
  ].filter(Boolean));
  const filtered = $derived(choices.length > 0);
  const enquiry = $derived(data.tab === 'tickets' ? '/contact?topic=tickets' : '/contact');
</script>

{#snippet teamChoice(teams:string[], selected:string)}
  {#if teams.length > 1 || selected}
    <ChoiceSearch title="Ομάδα">
      <label>Ομάδα
        <select name="team" value={selected}>
          <option value="">Όλες</option>
          {#each teams as team}<option value={team}>{teamLabel(team)}</option>{/each}
        </select>
      </label>
    </ChoiceSearch>
  {/if}
{/snippet}

<svelte:head>
  <title>ΕΠΙΣΗΜΟ ΚΑΤΑΣΤΗΜΑ | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Επίσημα προϊόντα και εισιτήρια της Λευτεριάς FC και της Ακαδημίας." />
</svelte:head>

<PublicShell inlineSections site={data.site} branding={data.branding} organization="lefteria_fc" navigationGroups={data.navigationGroups}>
  <div class="club-store" data-testid="shop-page">
    <header class="store-masthead" aria-labelledby="shop-title">
      <a class="store-back" href="/"><Icon name="back" size={16} /> Αρχική</a>
      <h1 id="shop-title" data-testid="shop-title">Επίσημο <em>κατάστημα</em></h1>
      {#if data.editorialLead}<p>{data.editorialLead}</p>{/if}
      <nav class="store-tabs" aria-label="Κατηγορίες καταστήματος">
        <a href="/shop" aria-current={data.tab === 'tickets' ? 'page' : undefined}
          class:active={data.tab === 'tickets'} data-testid="tab-tickets"><Icon name="calendar" size={18} />Εισιτήρια</a>
        <a href="/shop?tab=merchandise" aria-current={data.tab === 'merchandise' ? 'page' : undefined}
          class:active={data.tab === 'merchandise'} data-testid="tab-merchandise"><Icon name="bag" size={18} />Ρουχισμός και προϊόντα</a>
      </nav>
    </header>

  <NativeRouteSections region="canonical-shop-sections" owner="lefteria_fc">
    <div class="store-content" data-collection={data.tab}>
      {#if !data.catalogAvailable}
        <Unavailable />
        <a class="store-enquiry" href={enquiry}>Επικοινωνία με τον σύλλογο <Icon name="arrow" size={16}/></a>
      {:else}
        {#if data.tab === 'tickets'}
          <section class="store-section" aria-labelledby="shop-tickets-heading" data-testid="tickets-section">
            <div class="store-section-heading">
              <PublicSectionHeading id="shop-tickets-heading" eyebrow="{tickets.items.length} {ticketFilters ? 'από ' + data.tickets.length : ''} {data.tickets.length === 1 ? 'καταχώριση' : 'καταχωρίσεις'}" title="Εισιτήρια" />
            </div>
            {#if data.tickets.length === 0}
              <div class="store-empty" data-testid="shop-empty-tickets">
                <p>Δεν υπάρχουν δημοσιευμένα εισιτήρια αυτή τη στιγμή.</p>
                <a class="store-enquiry" href="/team?tab=schedule">Πρόγραμμα αγώνων <Icon name="arrow" size={16}/></a>
              </div>
            {:else}
              {#if data.tickets.length > 1 || ticketFilters}
                <form action="/shop" method="GET" class="store-filters ticket-filters" aria-label="Φίλτρα εισιτηρίων">
                  {@render teamChoice(tickets.teams,tickets.team)}
                  {#if tickets.types.length > 1 || tickets.type}
                    <label>Τύπος
                      <select name="type" value={tickets.type}>
                        <option value="">Όλοι</option>
                        {#each tickets.types as type}<option value={type}>{typeLabel(type)}</option>{/each}
                      </select>
                    </label>
                  {/if}
                  <label class="store-stock">
                    <input type="checkbox" name="availability" value="available" checked={tickets.available}/>
                    Μόνο διαθέσιμα
                  </label>
                  <button class="public-button" type="submit">Εφαρμογή φίλτρων</button>
                  {#if ticketFilters}<a href="/shop"><Icon name="close" size={16}/>Καθαρισμός φίλτρων</a>{/if}
                </form>
              {/if}
              <div class="store-ticket-list">
                {#each tickets.items as ticket (ticket.id)}
                  <article class="store-ticket" data-testid={'ticket-' + ticket.id} class:sold={ticket.available === false}>
                    <div class="store-ticket-copy">
                      <div class="ticket-mark"><Icon name={ticket.ticket_type === 'seasonal' ? 'star' : 'calendar'} size={22}/></div>
                      <div>
                        <p class="store-meta">{typeLabel(ticket.ticket_type)} · {teamLabel(ticket.organization_id)}</p>
                        <h3>{ticket.name}</h3>
                        {#if ticket.description}<p>{ticket.description}</p>{/if}
                      </div>
                    </div>
                    <div class="store-ticket-value">
                      <strong>{formatShopPrice(ticket.price)}</strong>
                      {#if typeof ticket.available === 'boolean'}
                        <span class:unavailable={!ticket.available}>{ticket.available ? 'Διαθέσιμο' : 'Μη διαθέσιμο'}</span>
                      {/if}
                      <a class="store-enquiry" aria-label={'Πληροφορίες εισιτηρίου · ' + ticket.name} href={'/contact?topic=tickets&organization_id=' + ticket.organization_id + '&ticket_id=' + encodeURIComponent(ticket.id) + '#contact-compose'}>Πληροφορίες εισιτηρίου <Icon name="arrow" size={15} /></a>
                    </div>
                  </article>
                {:else}
                  <div class="store-empty" role="status" data-testid="tickets-no-results">
                    <p>Δεν βρέθηκαν εισιτήρια για τα επιλεγμένα φίλτρα.</p>
                    <a class="store-enquiry" href="/shop">Όλα τα εισιτήρια <Icon name="arrow" size={16}/></a>
                  </div>
                {/each}
              </div>
            {/if}
          </section>
        {:else}
          <section class="store-section" aria-labelledby="shop-products-heading" data-testid="merchandise-section">
            <div class="store-section-heading">
              <PublicSectionHeading id="shop-products-heading" eyebrow="{catalog.items.length} {filtered ? 'από ' + data.products.length : ''} {data.products.length === 1 ? 'προϊόν' : 'προϊόντα'}" title="Επίσημα προϊόντα" />
            </div>
            {#if !data.products.length}
              <div class="store-empty" data-testid="shop-empty-products">
                <p>Δεν υπάρχουν δημοσιευμένα προϊόντα αυτή τη στιγμή.</p>
                {#if data.tickets.length}
                  <a class="store-enquiry" href="/shop">Προβολή εισιτηρίων <Icon name="arrow" size={16}/></a>
                {/if}
              </div>
            {:else}
              <div class="store-merchandising">
                {#key data.merchandise}
                  <details class="product-search">
                    <summary data-testid="shop-filter-toggle">
                      <Icon name="search" size={18}/>Αναζήτηση, φίλτρα και ταξινόμηση
                      <Icon name="chevron" size={16}/>
                    </summary>
                    <form action="/shop" method="GET" class="store-filters" aria-label="Φίλτρα προϊόντων">
                      <input type="hidden" name="tab" value="merchandise" />
                      <label class="store-search">Αναζήτηση προϊόντων
                        <span>
                          <Icon name="search" size={17}/>
                          <input type="search" name="q" value={catalog.search} maxlength="80"
                            data-testid="shop-search" placeholder="Όνομα ή κατηγορία" />
                        </span>
                      </label>
                      {@render teamChoice(catalog.teams,catalog.team)}
                      {#if catalog.categories.length > 1 || catalog.category}
                        <ChoiceSearch title="Κατηγορία">
                          <label>Κατηγορία
                            <select name="category" value={catalog.category}>
                              <option value="">Όλες</option>
                              {#each catalog.categories as category (category)}<option value={category}>{category}</option>{/each}
                            </select>
                          </label>
                        </ChoiceSearch>
                      {/if}
                      {#if catalog.sizes.length > 1 || catalog.size}
                        <ChoiceSearch title="Μέγεθος">
                          <label>Μέγεθος
                            <select name="size" value={catalog.size}>
                              <option value="">Όλα</option>
                              {#each catalog.sizes as size (size)}<option value={size}>{size}</option>{/each}
                            </select>
                          </label>
                        </ChoiceSearch>
                      {/if}
                      <label>Ταξινόμηση
                        <select name="sort" value={catalog.sort}>
                          <option value="">Προεπιλογή</option>
                          <option value="low">Χαμηλότερη τιμή</option>
                          <option value="high">Υψηλότερη τιμή</option>
                        </select>
                      </label>
                      <label class="store-stock">
                        <input type="checkbox" name="stock" value="available" checked={catalog.stockOnly} data-testid="shop-stock" />
                        Μόνο σε απόθεμα
                      </label>
                      <button class="public-button" type="submit" data-testid="shop-apply">Εφαρμογή φίλτρων</button>
                    </form>
                  </details>
                {/key}
                {#if filtered}
                  <div class="applied">
                    <ul aria-label="Επιλεγμένα φίλτρα">
                      {#each choices as item}<li>{item}</li>{/each}
                    </ul>
                    <a href="/shop?tab=merchandise" data-testid="shop-clear"><Icon name="close" size={16}/>Καθαρισμός φίλτρων</a>
                  </div>
                {/if}
                <div class="store-products">
                {#each catalog.items as product (product.id)}
                  <article class="store-product" data-testid={'product-' + product.id}>
                    {#if product.image_url}
                      <div class="store-product-image">
                        {#key product.image_url}<ProductPhoto src={product.image_url} name={product.name}/>{/key}
                      </div>
                    {:else}
                      <div class="no-photo"><Icon name="bag" size={32}/>Χωρίς φωτογραφία</div>
                    {/if}
                    <div class="store-product-copy">
                      <p class="store-meta">{product.category} · {teamLabel(product.organization_id)}</p>
                      <h3>{product.name}</h3>
                      <div class="store-product-value">
                        <strong>{formatShopPrice(product.price)}</strong>
                        {#if typeof product.in_stock === 'boolean'}
                          <span class:unavailable={!product.in_stock}>{product.in_stock ? 'ΣΕ ΑΠΟΘΕΜΑ' : 'ΕΞΑΝΤΛΗΘΗΚΕ'}</span>
                        {/if}
                      </div>
                      {#if product.sizes.length}
                        <ul class="store-sizes" aria-label="Διαθέσιμα μεγέθη">
                          {#each product.sizes as size}<li class:matched={size===catalog.size}>{size}</li>{/each}
                        </ul>
                      {/if}
                      {#if product.description || product.delivery_options.length}
                        <details class="store-product-details">
                          <summary>Λεπτομέρειες προϊόντος</summary>
                          {#if product.description}<p>{product.description}</p>{/if}
                          {#if product.delivery_options.length}<p>Τρόποι παράδοσης</p><ul>{#each product.delivery_options as option}<li>{option}</li>{/each}</ul>{/if}
                        </details>
                      {/if}
                      <a class="store-enquiry" href={'/contact?organization_id='+product.organization_id+'&product_id='+encodeURIComponent(product.id)+'#contact-compose'}
                        aria-label={'Πληροφορίες προϊόντος · ' + product.name}>Πληροφορίες προϊόντος <Icon name="arrow" size={16}/></a>
                    </div>
                  </article>
                {:else}
                  <div class="store-empty" data-testid="shop-no-results" role="status">
                    <p>Δεν βρέθηκαν προϊόντα για τα επιλεγμένα φίλτρα.</p>
                    <a class="store-enquiry" href="/shop?tab=merchandise">Όλα τα προϊόντα <Icon name="arrow" size={16}/></a>
                  </div>
                {/each}
                </div>
              </div>
            {/if}
          </section>
        {/if}
        <div class="store-notice" role="status" data-testid="shop-checkout-status">
          <div>
            <p>Οι ηλεκτρονικές αγορές δεν είναι ακόμη διαθέσιμες.</p>
          </div>
          <a href={enquiry}>Πληροφορίες αγοράς <Icon name="arrow" size={17} /></a>
        </div>
      {/if}
    </div>
  </NativeRouteSections>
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
    max-width:var(--lf-layout-page-max-width,100%);
    margin-inline:auto;
    padding:clamp(12px,2.4vw,32px) var(--club-page-padding) clamp(40px,7vw,100px);
    color:var(--store-text);
  }
  .store-masthead { display:grid;grid-template-columns:minmax(0,1fr);gap:12px; }
  .store-back,.store-enquiry { display:inline-flex;align-items:center;gap:7px;min-height:44px;width:fit-content;color:var(--store-muted); }
  .store-back:hover,.store-enquiry { color:var(--store-accent); }
  .store-enquiry { max-width:100%;font-weight:650;text-underline-offset:4px; }
  .store-enquiry:hover { color:var(--store-text); }
  .club-store :is(a,input,select,button,summary):focus-visible {
    outline:2px solid var(--store-accent);outline-offset:3px;
  }
  .store-masthead h1 { text-transform:uppercase; }
  .store-masthead h1 em { font-style:normal;color:var(--store-accent); }
  .store-masthead h1 { margin:0;font:800 clamp(38px,6.6vw,80px)/1 var(--lf-h1-family,'Fira Sans Extra Condensed',sans-serif);overflow-wrap:anywhere; }
  .store-masthead p { margin:0;max-width:60ch;color:var(--store-muted); }
  .store-tabs { display:grid;grid-template-columns:auto auto;justify-content:start;gap:6px;margin-top:8px; }
  .store-tabs a {
    display:flex;align-items:center;justify-content:center;gap:8px;min-width:0;min-height:48px;
    padding:9px 18px;border:1px solid var(--store-line);text-decoration:none;text-align:center;
    font:700 1.125rem/1.15 var(--club-font-display);color:var(--store-text);background:var(--store-surface);
  }
  .store-tabs a :global(svg),.store-enquiry :global(svg) { flex:none; }
  .store-tabs a:hover { border-color:var(--store-accent);color:var(--store-accent); }
  .store-tabs a.active {
    background:var(--store-accent);border-color:var(--store-accent);color:var(--lf-color-on-accent,var(--store-ink));
  }
  .store-content { min-width:0;margin-block-start:22px; }
  .store-notice { display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;column-gap:24px;
    margin-top:32px;padding:11px 15px;border-inline-start:2px solid var(--store-accent);background:var(--store-surface); }
  .store-notice a { color:var(--store-accent); }
  .store-notice a { display:inline-flex;align-items:center;gap:8px;min-height:44px;font-weight:700;text-underline-offset:4px; }
  .store-notice p,.store-empty { margin:0;color:var(--store-muted); }
  .store-section { margin-top:clamp(18px,2.4vw,32px); }
  .store-section-heading { display:flex;align-items:baseline;justify-content:space-between;flex-wrap:wrap;gap:5px 15px;
    border-bottom:1px solid var(--store-line);padding-bottom:10px; }
  .store-empty {
    display:flex;align-items:center;justify-content:space-between;gap:8px 24px;flex-wrap:wrap;
    padding:16px 20px;background:var(--store-surface);border-inline-start:3px solid var(--store-accent);
    grid-column:1/-1;
  }
  .store-empty p { margin:0; }
  .store-section > .store-empty { margin-top:16px; }
  .store-ticket-list,.store-products { display:grid; }
  .store-ticket,.store-product { min-width:0;overflow-wrap:anywhere;border:1px solid var(--store-line); }
  .store-ticket-list { gap:10px;margin-top:14px; }
  .store-ticket { display:grid;grid-template-columns:minmax(0,1fr) auto;gap:16px;padding:0 clamp(12px,2vw,24px);background:var(--store-surface);border-inline-start:3px solid var(--store-accent); }
  .ticket-filters {margin-top:16px}
  .store-ticket-copy {display:grid;grid-template-columns:44px minmax(0,1fr);align-items:center;gap:14px}
  .ticket-mark {display:grid;place-items:center;aspect-ratio:1;border:1px solid var(--store-line);color:var(--store-accent);background:var(--store-ink);border-radius:50%}
  .store-ticket.sold {border-inline-start-color:var(--store-line)}
  .sold .ticket-mark {color:var(--store-muted)}
  .store-ticket-copy,.store-ticket-value,.store-product-copy { min-width:0;padding:clamp(13px,2.4vw,20px) 0; }
  .store-ticket-value {
    display:grid;align-content:center;justify-items:end;gap:3px;
    border-inline-start:1px dashed var(--store-line);padding-inline-start:clamp(14px,2vw,28px);
  }
  .store-ticket h3,.store-product h3 { margin:4px 0;font-size:clamp(22px,3vw,30px);line-height:1.12; }
  .store-ticket p,.store-product p { margin:5px 0 0;overflow-wrap:anywhere; }
  .store-sizes { display:flex;flex-wrap:wrap;list-style:none;padding:0;margin:10px 0 0;gap:4px; }
  .store-sizes li { color:var(--store-text);font-size:.8rem;border:1px solid var(--store-line);padding:3px 8px; }
  .store-sizes li.matched { color:var(--store-accent);border-color:currentColor;font-weight:700; }
  .store-ticket .store-meta,.store-product .store-meta { margin:0;color:var(--store-muted);font-size:.82rem;font-weight:600; }
  .store-merchandising { display:grid;grid-template-columns:minmax(0,1fr);gap:20px;margin-block-start:16px; }
  .store-filters { display:flex;flex-wrap:wrap;align-items:end;gap:12px;padding:16px;background:var(--store-surface); }
  .store-filters label { display:grid;flex:1 1 9rem;gap:6px;min-width:0;font-size:.875rem;font-weight:700; }
  .store-filters .store-search { flex:2 1 14rem; }
  .product-search {background:var(--store-surface);border:1px solid var(--store-line);min-width:0}
  .product-search summary,.applied,.applied ul,.applied a {display:flex;align-items:center;gap:10px}
  .product-search summary {min-height:44px;padding:8px 12px;cursor:pointer;font-weight:700;list-style:none}
  .product-search summary::-webkit-details-marker {display:none}
  .product-search summary :global(svg) {flex:none;color:var(--store-accent)}
  .product-search summary :global(svg:last-child) {margin-inline-start:auto;transform:rotate(90deg)}
  .product-search[open] summary {border-bottom:1px solid var(--store-line)}
  .product-search[open] summary :global(svg:last-child) {transform:rotate(-90deg)}
  .applied,.applied ul {flex-wrap:wrap}
  .applied ul {padding:0;list-style:none;margin:0;gap:6px;min-width:0}
  .applied li {padding:6px 12px;border:1px solid var(--store-line);background:var(--store-surface);overflow-wrap:anywhere}
  .applied a {color:var(--store-accent);margin-inline-start:auto;min-height:44px;text-underline-offset:4px}
  @media(min-width:768px){
    .product-search .store-filters {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,170px),1fr))}
    .product-search .store-search {grid-column:1/-1}
    .product-search .public-button {width:100%;white-space:normal;min-height:44px}
  }
  .store-search span { display:flex;align-items:center;position:relative;min-width:0; }
  .store-search :global(svg) { position:absolute;inset-inline-start:12px;color:var(--store-muted);pointer-events:none; }
  .store-filters select,.store-search input {
    width:100%;min-width:0;min-height:44px;background:var(--store-ink);color:var(--store-text);
    border:1px solid color-mix(in srgb,var(--store-muted) 50%,var(--store-line));
    padding:8px;font:400 1rem/1.25 var(--club-font-body);
  }
  .store-search input { padding-inline-start:38px; }
  .store-search input::placeholder { color:var(--store-muted);opacity:1; }
  .store-filters .store-stock,.store-filters a {
    display:flex;align-items:center;gap:8px;min-height:44px;cursor:pointer;flex:none;
  }
  .store-stock input { width:18px;height:18px;margin:0;accent-color:var(--store-accent); }
  .store-filters a { color:var(--store-text);text-underline-offset:4px; }
  .store-filters a:hover { color:var(--store-accent); }
  .store-products { grid-template-columns:repeat(auto-fill,minmax(min(100%,17rem),1fr));gap:var(--lf-layout-card-gap,16px); }
  .store-product { display:flex;flex-direction:column;background:var(--store-surface); }
  .store-product:focus-within { border-color:var(--store-accent); }
  .no-photo {display:grid;place-content:center;justify-items:center;gap:12px;aspect-ratio:1;color:var(--store-muted);background:linear-gradient(112deg,transparent 58%,var(--store-line) 58% 60%,transparent 60% 62%,var(--store-line) 62% 64%,transparent 64%),var(--store-ink)}
  .no-photo :global(svg) {color:var(--store-accent)}
  .store-product-image { aspect-ratio:1;overflow:hidden;background:var(--store-text); }
  .store-product:focus-within,.store-product:hover {border-color:var(--store-accent)}
  .store-product-image {flex:none;width:100%;}
  @media(min-width:1200px) {
    .store-masthead {grid-template-columns:minmax(0,1fr) auto;column-gap:24px;align-items:center;}
    .store-masthead h1 {grid-column:1;}
    .store-masthead p {grid-column:1 / -1;}
    .store-tabs {grid-area:2/2;margin:0;}
  }
  .store-product-copy { display:flex;flex-direction:column;flex:1;padding:clamp(14px,1.5vw,22px); }
  .store-product-copy .store-enquiry { margin-block-start:auto;border-top:1px solid var(--store-line);width:100%;justify-content:space-between; }
  .store-product-copy > :nth-last-child(2) { margin-block-end:10px; }
  .store-product-details { border-top:1px solid var(--store-line);margin-top:12px; }
  .store-product-details summary { padding:12px 0;min-height:44px;color:var(--store-accent);cursor:pointer;font-weight:700; }
  .store-product-details ul { padding-inline-start:18px;list-style:disc; }
  .store-product-value { display:flex;align-items:center;justify-content:space-between;gap:5px 10px;flex-wrap:wrap;padding-top:12px; }
  :is(.store-ticket-value,.store-product-value) strong { color:var(--store-accent);font-size:clamp(18px,2vw,24px);font-variant-numeric:tabular-nums;white-space:nowrap; }
  :is(.store-ticket-value,.store-product-value) span { display:inline-flex;align-items:center;gap:6px;color:var(--store-text);font-size:.8125rem;font-weight:600; }
  :is(.store-ticket-value,.store-product-value) span::before { content:'';width:7px;height:7px;background:var(--store-accent);border-radius:50%; }
  :is(.store-ticket-value,.store-product-value) .unavailable { color:var(--store-muted); }
  :is(.store-ticket-value,.store-product-value) .unavailable::before { background:transparent;border:1px solid currentColor; }
  @media(max-width:767px) {
    .store-tabs { grid-template-columns:minmax(0,2fr) minmax(0,3fr); }
    .store-tabs a { padding-inline:8px;gap:6px;font-size:1rem;overflow-wrap:anywhere; }
    .store-masthead { gap:8px; }
    .store-filters { display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;padding:12px; }
    .store-filters .store-search,.store-filters a { grid-column:1/-1; }
    .ticket-filters label:first-child:has(select):has(+ .store-stock),
    .store-merchandising label:nth-of-type(even):has(select):has(+ .store-stock) { grid-column:1/-1; }
    .store-filters a { justify-content:center; }
    .store-filters .store-stock { font-size:.875rem; }
    .store-filters .public-button { white-space:normal;min-width:0; }
    .store-stock input { flex:none; }
  }
  @media(max-width:580px) {
    .store-ticket-copy {grid-template-columns:34px minmax(0,1fr);gap:10px}
    .no-photo {aspect-ratio:auto;min-height:110px}
    .store-ticket { grid-template-columns:minmax(0,1fr);gap:0; }
    .store-ticket-value { display:flex;flex-wrap:wrap;gap:8px;align-items:center;justify-content:space-between;border-inline-start:0;border-top:1px dashed var(--store-line);padding-inline-start:0; }
    .store-ticket-value .store-enquiry { width:100%;justify-content:space-between; }
  }
</style>

