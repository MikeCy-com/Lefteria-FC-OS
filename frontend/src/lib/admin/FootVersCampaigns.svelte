<script lang="ts">
  import {deliveryFilters,deliveryLabel,type DeliveryReport} from './footvers-delivery';
  import {campaignAmount,campaignAudience,validCampaignTerms} from './footvers-business-review';
  import {category,money,promotion,stateLabel,when,type Business,type Campaign,type Review} from '../mobile/footvers/world';
  let {businesses,delivery,review,busy,campaignsOnly,clubId,paymentStatus,paidUntil,refresh,kind=$bindable(),filter=$bindable()}:{
    delivery:DeliveryReport;kind:string;filter:string;
    businesses:Business[];review:(command:Review)=>Promise<boolean>;busy:boolean;campaignsOnly:boolean;
    clubId:string;paymentStatus:string;paidUntil:string;refresh:()=>Promise<void>
  }=$props();
  const paymentReady=$derived(paymentStatus==='current' && Number.isFinite(Date.parse(paidUntil)));
  const holdReason=$derived(paymentStatus==='paused'?'Το λογιστήριο έχει διακόψει την επιβεβαίωση πληρωμών.'
    :paymentStatus==='refresh'?'Ανανέωσε τα στοιχεία για να δεις αν συνεχίζονται οι προβολές.'
    :paymentStatus==='incomplete'?'Οι καταχωρίσεις πληρωμών και επιστροφών δεν συμφωνούν με το λογιστήριο.'
    :paymentStatus==='stale'?'Η τελευταία επιβεβαίωση έληξε. Ανανέωσε τα στοιχεία.'
    :'Δεν υπάρχει επιβεβαίωση από το λογιστήριο.');
  let selected=$state(''),query=$state(''),amount=$state(''),reference=$state('');
  const stateFilters=$derived(campaignsOnly ? deliveryFilters : ['pending','approved','rejected','revoked']);
  const filtered=$derived(businesses.filter(b=>(b.name+' '+b.address).toLocaleLowerCase('el').includes(query.trim().toLocaleLowerCase('el')))
    .filter(b=>campaignsOnly ? b.campaigns.some(match) : filter==='all'||filter===b.state));
  const price=$derived(/^\d{1,6}([.,]\d{1,2})?$/.test(amount)? Math.round(Number(amount.replace(',','.'))*100) : 0);
  const validInvoice = $derived(/^INV-[A-Z0-9-]{3,60}$/.test(reference.trim()));
  function title(c:Campaign) { return c.post_id ? 'Προώθηση ανάρτησης' : promotion(c.kind); }
  function status(c:Campaign) { return delivery.states.get(c.id) ?? 'refresh'; }
  function enabled(c:Campaign) { return delivery.groups.some(group=>group.kind===c.kind && group.enabled); }
  function match(c:Campaign) { return (kind==='all'||c.kind===kind) && (filter==='all'||filter===status(c)); }
  function select(id='') { selected=id; amount='';reference=''; }
  async function act(record:Business|Campaign,decision:'approve'|'reject'|'revoke'|'quote'|'settle') {
    const target='campaigns' in record?'business':'campaign';
    const settlement=decision==='settle';
    const pricing=decision==='quote' || settlement;
    const cents=pricing && !('campaigns' in record) ? campaignAmount(record,price) : null;
    const invoice=settlement?reference.trim():null;
    if(busy || (pricing && (!paymentReady || 'campaigns' in record || !enabled(record) || record.id!==selected ||
      record.state!==(settlement?'quoted':'pending') || cents===null)) ||
      (settlement && (!paymentReady || !validInvoice))) return;
    if(!confirm(({approve:'Έγκριση της σελίδας;',reject:'Απόρριψη αυτού του αιτήματος;',
       revoke:'Απόσυρση και διακοπή της σχετικής προβολής;',quote:'Καταχώριση τιμής '+money(cents??0)+';',
       settle:'Να ξεκινήσει η προβολή μόνο αν επαληθευτεί η πληρωμή των '+money(cents??0)+' για αυτή την προσφορά;'})[decision]))return;
    // The operator can look up an independently reconciled credit. A local
    // acknowledgement is never evidence. Clear the lookup on every attempt.
    if(settlement) reference='';
    if(await review({id:record.id,revision:record.revision,target,decision,amount_cents:cents,invoice_reference:invoice}))select();
  }
</script>

<section>
  <h2>{campaignsOnly?'Διαφημίσεις και χάρτης':'Επαλήθευση επιχειρήσεων'}</h2>
  {#if campaignsOnly}
    <div class="finance">
      <div role="status">
        <strong>{paymentReady?'Ενημερωμένα στοιχεία πληρωμών':paymentStatus==='refresh'?'Χρειάζεται ανανέωση':'Οι πληρωμένες προβολές έχουν σταματήσει'}</strong>
        {#if paymentReady}
          <p>Η επιβεβαίωση ισχύει έως
            <time datetime={paidUntil}>{new Date(paidUntil).toLocaleTimeString('el-CY',{hour12:false})}</time>.
            Κάθε τιμολόγιο ελέγχεται χωριστά.</p>
        {:else}
          <p>{holdReason} Οι αποσύρσεις παραμένουν διαθέσιμες. Οι νέες προσφορές απαιτούν ενημερωμένα στοιχεία πληρωμών.</p>
        {/if}
      </div>
      <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void refresh()}>Ανανέωση πληρωμών</button>
    </div>
  {/if}
  {#if campaignsOnly}
    <p>Η προβολή ξεκινά μόνο αφού επιβεβαιωθεί η εξόφληση της συγκεκριμένης προσφοράς. Εδώ δεν γίνεται χρέωση.</p>
    <p>Στις διαφημίσεις και στις προωθημένες αναρτήσεις, μεγαλύτερο εξοφλημένο ποσό ανά ημέρα αυξάνει την πιθανότητα εμφάνισης στη ροή. Οι κανόνες ελέγχου περιεχομένου συνεχίζουν να ισχύουν.</p>
  {:else}
    <p>Έλεγξε το όνομα, τη διεύθυνση και τα στοιχεία της σελίδας. Η έγκριση δεν ενεργοποιεί πληρωμένη προβολή.</p>
  {/if}
  <div class="tools">
    <label>Αναζήτηση<input type="search" bind:value={query} oninput={()=>select()} placeholder="Όνομα ή διεύθυνση"/></label>
    {#if campaignsOnly}
      <label>Είδος προβολής<select bind:value={kind} onchange={()=>select()}>
        <option value="all">Όλα</option>
        {#each delivery.groups as group}<option value={group.kind}>{group.title}</option>{/each}
      </select></label>
    {/if}
    <label>Κατάσταση<select bind:value={filter} onchange={()=>select()}><option value="all">Όλες</option>
      {#each stateFilters as key}<option value={key}>{deliveryLabel(key)}</option>{/each}</select></label>
  </div>
  {#if campaignsOnly}
    <p role="status">Προβολές που ταιριάζουν στα φίλτρα · {filtered.reduce((n,b)=>n+b.campaigns.filter(match).length,0)}</p>
    <small>Η αναζήτηση καλύπτει μόνο τις σελίδες που φορτώθηκαν, έως 200 σελίδες και 30 προβολές ανά σελίδα.</small>
  {/if}
  {#each filtered as b (b.id)}
    <article>
      <header><span>{category(b.category)}</span><b>{stateLabel(b.state)}</b></header>
      <h3>{b.name}</h3><p>{b.address}</p>
      {#if !campaignsOnly}
        <p>{b.description}</p><small>Δημόσιο σημείο · {Number(b.latitude).toFixed(5)}, {Number(b.longitude).toFixed(5)}</small>
        <div class="actions">
          {#if b.state==='pending'}
            <button disabled={busy} class="admin-primary" onclick={()=>void act(b,'approve')}>Έγκριση σελίδας</button>
            <button disabled={busy} class="admin-secondary" onclick={()=>void act(b,'reject')}>Απόρριψη</button>
          {:else if b.state==='approved'}
            <button class="admin-secondary" disabled={busy} onclick={()=>void act(b,'revoke')}>Απόσυρση σελίδας</button>
          {/if}
        </div>
      {:else}
        {#each b.campaigns.filter(match) as c (c.id+':'+c.revision)}
          {@const validTerms=validCampaignTerms(c)}
          {@const audience=campaignAudience(c)}
          <div class="placement">
            <header><strong>{title(c)} · {c.days} ημέρες</strong>
              <b>{deliveryLabel(status(c))}</b>
            </header>
            <p>{c.copy}</p>
            {#if c.kind==='ad' && c.owner_paused && status(c)==='paused'}
              <p><strong>Παύση από την επιχείρηση</strong> · Μόνο η επιχείρηση μπορεί να συνεχίσει την προβολή. Η ημερομηνία λήξης παραμένει ίδια.</p>
            {/if}
            {#if c.post_id}
              <small>Ανάρτηση <code>{c.post_id}</code> · Έκδοση {c.post_revision}</small>
            {/if}
            {#if c.kind==='ad' && audience}
              <div class="audience">
                <strong>{audience.targeted?'Επιλεγμένο κοινό · με συγκατάθεση':'Ενήλικοι χωρίς πρόσθετα φίλτρα'}</strong>
                {#if audience.targeted}
                  <dl>
                    <dt>Επαρχίες</dt><dd>{audience.areas}</dd>
                    <dt>Ηλικίες</dt><dd>{audience.ages}</dd>
                    <dt>Ενδιαφέροντα</dt><dd>{audience.topics}</dd>
                  </dl>
                  <small>Αρκεί μία επιλογή από κάθε κατηγορία που έχει φίλτρο. Απαιτούνται τουλάχιστον 50 επιλέξιμοι ενήλικες για την προσφορά και την έναρξη.</small>
                {/if}
              </div>
            {:else if c.audience!=null}
              <p class="admin-error" role="alert">Δεν αναγνωρίστηκαν οι επιλογές του κοινού. Ανανέωσε τη λίστα πριν εγκρίνεις την προβολή.</p>
            {/if}
            {#if validTerms}
              {#if c.budget_cents!=null}<p>Συνολικός προϋπολογισμός · <strong>{money(c.budget_cents)}</strong></p>{/if}
              <small>{c.amount_cents?'Τιμή · '+money(c.amount_cents):'Χωρίς τιμή'}{c.expires_at?' · Λήξη '+when(c.expires_at):''}</small>
            {:else}
              <p class="admin-error" role="alert">Δεν επαληθεύτηκαν τα στοιχεία της προβολής ή το ποσό. Ανανέωσε τη λίστα πριν συνεχίσεις.</p>
            {/if}
            {#if b.state==='approved'}
              <div class="actions">
                {#if c.state==='pending'||c.state==='quoted'}
                  {#if validTerms && enabled(c)}
                    <button class="admin-primary" disabled={busy || (!paymentReady && c.state==='pending')} onclick={()=>select(c.id)}>
                      {c.state==='quoted'?'Έλεγχος πληρωμής':c.budget_cents==null?'Ορισμός τιμής':'Έλεγχος ποσού'}
                    </button>
                  {:else if !enabled(c)}
                    <span>Η συγκεκριμένη κατηγορία προβολής έχει απενεργοποιηθεί.</span>
                  {/if}
                  <button class="admin-secondary" disabled={busy} onclick={()=>void act(c,'reject')}>Απόρριψη</button>
                {:else if c.state==='active'}
                  <button class="admin-secondary" disabled={busy} onclick={()=>void act(c,'revoke')}>Διακοπή προβολής</button>
                {/if}
              </div>
              {#if validTerms && enabled(c) && c.id===selected && (c.state==='pending'||c.state==='quoted')}
                <form onsubmit={e=>{e.preventDefault(); void act(c,c.state==='pending'?'quote':'settle');}}>
                  {#if c.state==='pending' && c.budget_cents!=null}
                    <p>Η τιμή της προσφοράς πρέπει να συμφωνεί με τον προϋπολογισμό των <strong>{money(c.budget_cents)}</strong> για όλη τη διάρκεια.</p>
                  {:else if c.state==='pending'}
                    <label>Συνολική τιμή σε ευρώ<input inputmode="decimal" bind:value={amount} maxlength="9" required placeholder="0,00" disabled={busy}/></label>
                  {:else}
                    <details>
                      <summary>Στοιχεία προσφοράς</summary>
                      <dl>
                        <dt>Σύλλογος</dt><dd>{clubId}</dd>
                        <dt>Επιχείρηση</dt><dd>{b.id}</dd>
                        <dt>Προβολή</dt><dd>{c.id}</dd>
                        <dt>Τύπος</dt><dd>{title(c)} ({c.kind})</dd>
                        <dt>Έκδοση</dt><dd>{c.revision}</dd>
                        <dt>Αξία</dt><dd>{money(c.amount_cents??0)} · {c.days} ημέρες</dd>
                        <dt>Λεπτά ευρώ</dt><dd>{c.amount_cents} (EUR)</dd>
                      </dl>
                    </details>
                    {#if paymentReady}
                      <label>Κωδικός παραστατικού
                        <input bind:value={reference} required maxlength="64" autocomplete="off" autocapitalize="characters"
                          spellcheck="false" disabled={busy} placeholder="INV-…" aria-describedby={'payment-'+c.id}/>
                      </label>
                      <p id={'payment-'+c.id}>Το σύστημα ελέγχει την επιχείρηση, την προσφορά και το ποσό των {money(c.amount_cents??0)}
                        με βάση την επιβεβαίωση από το λογιστήριο. Συμπλήρωσε μόνο τον κωδικό του παραστατικού.</p>
                    {:else}<p>{holdReason}</p>{/if}
                  {/if}
                  <div class="actions">
                    <button class="admin-primary" disabled={busy || !paymentReady || campaignAmount(c,price)===null || (c.state==='quoted' && !validInvoice)}>
                      {c.state==='pending'?'Αποθήκευση τιμής':'Επαλήθευση και έναρξη'}
                    </button>
                    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>select()}>Άκυρο</button>
                  </div>
                </form>
              {/if}
            {/if}
          </div>
        {/each}
      {/if}
    </article>
  {:else}
    <p role="status">Δεν υπάρχουν αποτελέσματα για αυτή την επιλογή.</p>
  {/each}
</section>
<style>
  .finance{display:flex;align-items:center;gap:1rem;flex-wrap:wrap;padding:1rem;margin:1rem 0;
    background:var(--admin-soft);border-inline-start:3px solid var(--admin-gold)}
  .finance div{flex:1 1 17rem}
  .finance p{margin-bottom:0}
  .finance time{font-variant-numeric:tabular-nums;color:var(--admin-text)}
  article{padding:1.2rem;border:1px solid var(--admin-line);border-radius:var(--admin-radius);margin-top:1rem;background:var(--admin-surface);overflow-wrap:anywhere}
  h3{margin:.5rem 0;font:700 1.45rem var(--admin-display)}
  p,small{color:var(--admin-muted);line-height:1.5;margin:.45rem 0}
  .tools,.actions,header{display:flex;align-items:center;gap:.7rem;flex-wrap:wrap}
  .actions,.tools,form{margin-top:1rem}.tools label{flex:1 1 13rem}
  header{justify-content:space-between} b{color:var(--admin-gold)}
  .audience{padding:.8rem;margin:.75rem 0;background:var(--admin-soft);border-inline-start:3px solid var(--admin-gold)}
  .audience dl{margin:.5rem 0}
  .placement{margin-top:1rem;border-top:1px solid var(--admin-line);padding:1rem 0}
  label{display:grid;gap:.3rem;min-width:0;font-size:.95rem}
  label input,select{min-width:0;min-height:44px;background:var(--admin-rail);color:var(--admin-text);border:1px solid var(--admin-border);border-radius:.5rem;padding:.5rem}
  details{margin-bottom:.75rem}
  summary{cursor:pointer;min-height:44px;padding-block:.625rem;color:var(--admin-gold)}
  dl{display:grid;grid-template-columns:auto minmax(0,1fr);gap:.5rem 1rem;margin:.5rem 0 1rem}
  dt{color:var(--admin-muted)}dd{margin:0;user-select:all}
  form{padding:1rem;border-radius:.5rem;background:var(--admin-soft)}
</style>
