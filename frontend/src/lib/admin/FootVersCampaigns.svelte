<script lang="ts">
  import {deliveryFilters,deliveryLabel,type DeliveryReport} from './footvers-delivery';
  import {adFunds,campaignAmount,campaignAudience,meteredAd,pageCredit,validCampaignTerms,validCents,validInvoiceReference} from './footvers-business-review';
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
  const validInvoice = $derived(validInvoiceReference(reference));
  function title(c:Campaign) { return c.post_id ? 'Προώθηση ανάρτησης' : promotion(c.kind); }
  function status(c:Campaign) { return delivery.states.get(c.id) ?? 'refresh'; }
  function enabled(c:Campaign) { return delivery.groups.some(group=>group.kind===c.kind && group.enabled); }
  function match(c:Campaign) {
    return (kind==='all'||c.kind===kind) && (filter==='funding'?delivery.invoices.has(c.id):filter==='all'||filter===status(c));
  }
  function select(id='') { selected=id; amount='';reference=''; }

  type Decision='approve'|'reject'|'revoke'|'quote'|'settle';
  function closed(c:Campaign) { return ['expired','revoked','rejected'].includes(status(c)); }
  function reviewStage(b:Business,c:Campaign):'quote'|'settle'|null {
    if (b.state!=='approved' || !enabled(c) || !validCampaignTerms(c)) return null;
    if (meteredAd(c) && (!paymentReady || b.funds_held!==false || pageCredit(b)===null)) return null;
    if (c.state==='pending') return 'quote';
    return delivery.invoices.has(c.id) ? 'settle' : null;
  }

  function question(c:Campaign|null,decision:Decision,cents:number|null) {
    const funds=c && adFunds(c);
    if (funds) {
      if (decision==='quote') {
        const coverage=funds.due===0
          ? 'Η πίστωση της σελίδας καλύπτει το όριο. Η έγκριση μπορεί να ενεργοποιήσει την προβολή χωρίς νέο παραστατικό.'
          : 'Η διαφορά των '+money(funds.due)+' χρειάζεται ξεχωριστή επαλήθευση.';
        return 'Να εγκριθεί το συνολικό όριο των '+money(funds.cap)+';\nΣταθερή τιμή ανά εμφάνιση '+money(funds.rate)+'.\n'+coverage;
      }
      if (decision==='settle') {
        if (c && closed(c))
          return 'Να ελεγχθεί το παραστατικό των '+money(funds.due)+' για πίστωση μόνο στη σελίδα;\nΗ προβολή δεν θα ξεκινήσει ξανά.';
        return 'Να ελεγχθεί το παραστατικό μόνο για τη διαφορά των '+money(funds.due)+';\nΤο συνολικό όριο παραμένει '+money(funds.cap)+'.';
      }
      if (decision==='revoke' || (decision==='reject' && funds.reserved>0)) {
        const action=decision==='revoke'?'Να διακοπεί οριστικά η προβολή;':'Να απορριφθεί το αίτημα;';
        return action+'\nΤο αδιάθετο ποσό γίνεται πίστωση μόνο για διαφημίσεις της ίδιας σελίδας. Δεν επιστρέφεται σε χρήματα.';
      }
    }
    return {approve:'Έγκριση της σελίδας;',reject:'Απόρριψη αυτού του αιτήματος;',
       revoke:'Απόσυρση και διακοπή της σχετικής προβολής;',quote:'Καταχώριση τιμής '+money(cents??0)+';',
       settle:'Να ξεκινήσει η προβολή μόνο αν επαληθευτεί η πληρωμή των '+money(cents??0)+' για αυτή την προσφορά;'}[decision];
  }

  async function act(b:Business,c:Campaign|null,decision:Decision) {
    const record=c??b;
    const target=c?'campaign':'business';
    const settlement=decision==='settle';
    const pricing=decision==='quote' || settlement;
    const cents=pricing && c ? campaignAmount(c,price) : null;
    const invoice=settlement?reference.trim():null;
    if(busy || (pricing && (!paymentReady || !c || c.id!==selected || reviewStage(b,c)!==decision || cents===null)) ||
      (settlement && !validInvoice)) return;
    if (!confirm(question(c,decision,cents))) return;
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
    <p>Οι προβολές χρησιμοποιούν μόνο επαληθευμένα ποσά. Εδώ δεν γίνεται χρέωση.</p>
    <p>Στις διαφημίσεις και στις προωθημένες αναρτήσεις, μεγαλύτερη χρηματοδότηση ανά ημέρα αυξάνει την πιθανότητα εμφάνισης στη ροή. Οι κανόνες ελέγχου περιεχομένου συνεχίζουν να ισχύουν.</p>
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
    {@const credit=pageCredit(b)}
    <article>
      <header><span>{category(b.category)}</span><b>{stateLabel(b.state)}</b></header>
      <h3>{b.name}</h3><p>{b.address}</p>
      {#if !campaignsOnly || (kind!=='listing' && b.campaigns.some(c=>c.kind==='ad' && match(c)))}
        {#if credit!==null}
          <p>{b.funds_held===false && paymentReady?'Διαθέσιμη πίστωση':'Πίστωση'} για διαφημίσεις αυτής της σελίδας · <strong>{money(credit)}</strong></p>
        {/if}
        {#if validCents(b.unit_cost_cents)}
          <small>Νέες διαφημίσεις · {money(b.unit_cost_cents)} ανά επιβεβαιωμένη εμφάνιση</small>
        {/if}
        {#if b.funds_held===true}
          <p class="admin-error" role="status">Η πίστωση παραμένει σε αναμονή μέχρι να συμφωνήσουν οι κινήσεις με το λογιστήριο. Η διακοπή προβολής παραμένει διαθέσιμη.</p>
        {:else if (credit===null || b.funds_held!==false) && b.campaigns.some(meteredAd)}
          <p class="admin-error" role="alert">Δεν επιβεβαιώθηκε το υπόλοιπο της σελίδας. Ανανέωσε τα στοιχεία.</p>
        {/if}
      {/if}
      {#if !campaignsOnly}
        <p>{b.description}</p><small>Δημόσιο σημείο · {Number(b.latitude).toFixed(5)}, {Number(b.longitude).toFixed(5)}</small>
        <div class="actions">
          {#if b.state==='pending'}
            <button disabled={busy} class="admin-primary" onclick={()=>void act(b,null,'approve')}>Έγκριση σελίδας</button>
            <button disabled={busy} class="admin-secondary" onclick={()=>void act(b,null,'reject')}>Απόρριψη</button>
          {:else if b.state==='approved'}
            <button class="admin-secondary" disabled={busy} onclick={()=>void act(b,null,'revoke')}>Απόσυρση σελίδας</button>
          {/if}
        </div>
      {:else}
        {#each b.campaigns.filter(match) as c (c.id+':'+c.revision)}
          {@const validTerms=validCampaignTerms(c)}
          {@const audience=campaignAudience(c)}
          {@const funds=adFunds(c)}
          {@const stage=reviewStage(b,c)}
          {@const invoice=stage==='settle'?campaignAmount(c,0):null}
          <div class="placement">
            <header><strong>{title(c)} · {c.days} ημέρες</strong>
              <b>{deliveryLabel(status(c))}</b>
            </header>
            <p>{c.copy}</p>
            {#if c.kind==='ad' && c.owner_paused && status(c)==='paused'}
              <p><strong>Παύση από την επιχείρηση</strong> · Μόνο η επιχείρηση μπορεί να συνεχίσει την προβολή. Η ημερομηνία λήξης παραμένει ίδια.</p>
              {#if funds}<p>Η παύση διατηρεί το δεσμευμένο ποσό και σταματά τη δαπάνη. Η συνέχιση δεν χρεώνει αναδρομικά εμφανίσεις.</p>{/if}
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
            {#if validTerms && funds}
              <dl class="funds">
                <div><dt>Συνολικό όριο</dt><dd>{money(funds.cap)}</dd></div>
                <div><dt>Συνολική δαπάνη</dt><dd>{money(funds.spent)}</dd></div>
                <div><dt>Δεσμευμένο υπόλοιπο</dt><dd>{money(funds.reserved)}</dd></div>
                <div><dt>{funds.received?'Προς έλεγχο':'Πρόσθετο ποσό'}</dt><dd>{money(funds.due)}</dd></div>
              </dl>
              <p>Σταθερή τιμή αυτής της διαφήμισης · <strong>{money(funds.rate)}</strong> ανά επιβεβαιωμένη χορηγούμενη εμφάνιση</p>
              <small>Χωρίς επιπλέον χρέωση για αλληλεπιδράσεις{c.expires_at?' · Λήξη '+when(c.expires_at):''}</small>
              {#if funds.remainder>0}
                {#if closed(c)}
                  <p>Από το συνολικό όριο, τα {money(funds.remainder)} δεν αντιστοιχούσαν σε ολόκληρη εμφάνιση και δεν χρεώθηκαν.</p>
                {:else if c.state==='active' && funds.due===0 && funds.spent+funds.reserved+funds.remainder===funds.cap}
                  <p>Τα {money(funds.remainder)} που δεν καλύπτουν ολόκληρη εμφάνιση αποδεσμεύτηκαν στην πίστωση της σελίδας.</p>
                {:else}
                  <p>Με πλήρη χρηματοδότηση, τα {money(funds.remainder)} που περισσεύουν από το όριο μένουν στην πίστωση της σελίδας. Χρεώνονται μόνο ολόκληρες εμφανίσεις.</p>
                {/if}
              {/if}
              {#if c.state==='pending' && funds.due===0 && stage==='quote'}
                <p>Η πίστωση της σελίδας καλύπτει όλο το όριο. Η έγκριση μπορεί να ενεργοποιήσει την προβολή χωρίς νέο παραστατικό.</p>
              {:else if status(c)==='exhausted'}
                <p>Το όριο δεν καλύπτει άλλη εμφάνιση. Η επιχείρηση μπορεί να το αυξήσει πριν από τη λήξη.</p>
              {:else if closed(c) && funds.received && funds.due>0}
                <p>Το παραστατικό των {money(funds.due)} εκκρεμεί από πριν τη διακοπή ή τη λήξη. Η επαλήθευση προσθέτει πίστωση μόνο σε αυτή τη σελίδα. Η προβολή δεν ξεκινά ξανά.</p>
              {:else if (c.state==='quoted' || c.state==='active') && !closed(c) && funds.due>0}
                {#if funds.received}
                  <p>Εκκρεμεί έλεγχος παραστατικού μόνο για τη διαφορά των {money(funds.due)}.</p>
                {:else}
                  <p>Εκκρεμεί κάλυψη της διαφοράς των {money(funds.due)}.</p>
                  {#if credit!==null && credit>0 && b.funds_held===false && paymentReady}
                    <p>Η επιχείρηση μπορεί να ελέγξει στην εφαρμογή αν μπορεί να χρησιμοποιήσει την πίστωση της σελίδας.</p>
                  {/if}
                {/if}
                {#if status(c)==='active'}<p>Μέχρι τότε, η δαπάνη περιορίζεται στο δεσμευμένο υπόλοιπο.</p>{/if}
              {/if}
            {:else if validTerms}
              {#if c.budget_cents!=null}<p>Συνολικός προϋπολογισμός · <strong>{money(c.budget_cents)}</strong></p>{/if}
              <small>{c.amount_cents?'Τιμή · '+money(c.amount_cents):'Χωρίς τιμή'}{c.expires_at?' · Λήξη '+when(c.expires_at):''}</small>
            {:else}
              <p class="admin-error" role="alert">Δεν επαληθεύτηκαν τα στοιχεία της προβολής ή το ποσό. Ανανέωσε τη λίστα πριν συνεχίσεις.</p>
            {/if}
            {#if b.state==='approved'}
              <div class="actions">
                {#if stage}
                  <button class="admin-primary" disabled={busy || (!paymentReady && stage==='quote')} onclick={()=>select(c.id)}>
                    {#if stage==='settle'}
                      {closed(c)?'Έλεγχος πίστωσης σελίδας':c.state==='active'?'Έλεγχος πρόσθετης χρηματοδότησης':'Έλεγχος πληρωμής'}
                    {:else}
                      {funds?'Έλεγχος ορίου':c.budget_cents==null?'Ορισμός τιμής':'Έλεγχος ποσού'}
                    {/if}
                  </button>
                {:else if !enabled(c) && (c.state==='pending' || c.state==='quoted' || delivery.invoices.has(c.id))}
                  <span>Η συγκεκριμένη κατηγορία προβολής έχει απενεργοποιηθεί.</span>
                {/if}
                {#if c.state==='pending'||c.state==='quoted'}
                  <button class="admin-secondary" disabled={busy} onclick={()=>void act(b,c,'reject')}>Απόρριψη</button>
                {:else if c.state==='active' && status(c)!=='expired'}
                  <button class="admin-secondary" disabled={busy} onclick={()=>void act(b,c,'revoke')}>Διακοπή προβολής</button>
                {/if}
              </div>
              {#if stage && c.id===selected}
                <form onsubmit={e=>{e.preventDefault(); void act(b,c,stage);}}>
                  {#if stage==='quote' && funds}
                    <p>Η έγκριση αφορά το συνολικό όριο των <strong>{money(funds.cap)}</strong> για όλη τη διάρκεια.</p>
                    {#if funds.due>0}<p>Το πρόσθετο ποσό των {money(funds.due)} χρειάζεται χωριστή επαλήθευση.</p>{/if}
                  {:else if stage==='quote' && c.budget_cents!=null}
                    <p>Η τιμή της προσφοράς πρέπει να συμφωνεί με τον προϋπολογισμό των <strong>{money(c.budget_cents)}</strong> για όλη τη διάρκεια.</p>
                  {:else if stage==='quote'}
                    <label>Συνολική τιμή σε ευρώ<input inputmode="decimal" bind:value={amount} maxlength="9" required placeholder="0,00" disabled={busy}/></label>
                  {:else if invoice!==null}
                    <details>
                      <summary>Στοιχεία προσφοράς</summary>
                      <dl>
                        <dt>Σύλλογος</dt><dd>{clubId}</dd>
                        <dt>Επιχείρηση</dt><dd>{b.id}</dd>
                        <dt>Προβολή</dt><dd>{c.id}</dd>
                        <dt>Τύπος</dt><dd>{title(c)}</dd>
                        <dt>Έκδοση</dt><dd>{c.revision}</dd>
                        <dt>Ποσό παραστατικού</dt><dd>{money(invoice)}</dd>
                        <dt>Λεπτά ευρώ</dt><dd>{invoice} (EUR)</dd>
                      </dl>
                    </details>
                    {#if paymentReady}
                      <label>Κωδικός παραστατικού
                        <input bind:value={reference} required maxlength="64" autocomplete="off" autocapitalize="characters"
                          spellcheck="false" disabled={busy} placeholder="INV-…" aria-describedby={'payment-'+c.id}/>
                      </label>
                      <p id={'payment-'+c.id}>Το σύστημα ελέγχει την επιχείρηση, την προσφορά και το ποσό των {money(invoice)}
                        με βάση την επιβεβαίωση από το λογιστήριο. Συμπλήρωσε μόνο τον κωδικό του παραστατικού.</p>
                    {:else}<p>{holdReason}</p>{/if}
                  {/if}
                  <div class="actions">
                    <button class="admin-primary" disabled={busy || !paymentReady || campaignAmount(c,price)===null || (stage==='settle' && !validInvoice)}>
                      {#if stage==='quote'}
                        {funds?(funds.due===0?'Έγκριση με πίστωση':'Έγκριση ορίου'):'Αποθήκευση τιμής'}
                      {:else}
                        {closed(c)?'Επαλήθευση και πίστωση':funds?'Επαλήθευση διαφοράς':'Επαλήθευση και έναρξη'}
                      {/if}
                    </button>
                    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>select()}>Ακύρωση</button>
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
  .funds{grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr));gap:.75rem;margin:.75rem 0}
  .funds div{background:var(--admin-soft);border-radius:var(--admin-radius);padding:.75rem}
  .funds dt{font-size:.875rem}
  .funds dd{margin-top:.25rem;font-weight:700;font-variant-numeric:tabular-nums}
  .placement{margin-top:1rem;border-top:1px solid var(--admin-line);padding:1rem 0}
  label{display:grid;gap:var(--admin-label-gap);min-width:0;font-size:.95rem}
  label input,select{min-width:0;min-height:44px;background:var(--admin-rail);color:var(--admin-text);border:1px solid var(--admin-border);border-radius:var(--admin-inner-radius);padding:.5rem}
  details{margin-bottom:.75rem}
  summary{cursor:pointer;min-height:44px;padding-block:.625rem;color:var(--admin-gold)}
  dl{display:grid;grid-template-columns:auto minmax(0,1fr);gap:.5rem 1rem;margin:.5rem 0 1rem}
  dt{color:var(--admin-muted)}dd{margin:0;user-select:all}
  form{padding:1rem;border-radius:.5rem;background:var(--admin-soft)}
</style>
