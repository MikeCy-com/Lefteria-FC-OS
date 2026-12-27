<script lang="ts">
  import {category,money,promotion,stateLabel,when,type Business,type Campaign,type Review} from '../mobile/footvers/world';
  let {businesses,review,busy,campaignsOnly}:{
    businesses:Business[];review:(command:Review)=>Promise<boolean>;busy:boolean;campaignsOnly:boolean
  }=$props();
  let selected=$state(''),query=$state(''),filter=$state('all'),amount=$state(''),reference=$state(''),verified=$state(false);
  const stateFilters=$derived(campaignsOnly ? ['pending','quoted','active','expired','rejected','revoked'] : ['pending','approved','rejected','revoked']);
  const filtered=$derived(businesses.filter(b=>(b.name+' '+b.address).toLocaleLowerCase('el').includes(query.trim().toLocaleLowerCase('el')))
    .filter(b=>campaignsOnly ? b.campaigns.some(match) : filter==='all'||filter===b.state));
  const price=$derived(/^\d{1,6}([.,]\d{1,2})?$/.test(amount)? Math.round(Number(amount.replace(',','.'))*100) : 0);
  function match(c:Campaign) { return filter==='all'||filter===c.state; }
  function select(id='') { selected=id; amount='';reference='';verified=false; }
  async function act(record:Business|Campaign,decision:'approve'|'reject'|'revoke'|'quote'|'settle') {
    const target='campaigns' in record?'business':'campaign';
    const settlement=decision==='settle';
    const cents=decision==='quote'?price:settlement&&'amount_cents' in record ? Number(record.amount_cents):null;
    const invoice=settlement?reference.trim():null;
    if(busy || (settlement && (!verified || !invoice || !/^INV-[A-Z0-9-]{3,60}$/.test(invoice))) ||
      ((decision==='quote'||settlement)&&(!cents||cents<1||cents>10000000))) return;
    if(!confirm(({approve:'Έγκριση της σελίδας;',reject:'Απόρριψη αυτού του αιτήματος;',
       revoke:'Απόσυρση και διακοπή της σχετικής προβολής;',quote:'Καταχώριση τιμής '+money(price)+';',
       settle:'Επιβεβαίωση είσπραξης '+money(cents??0)+' και άμεση έναρξη προβολής;'})[decision]))return;
    if(await review({id:record.id,revision:record.revision,target,decision,amount_cents:cents,invoice_reference:invoice}))select();
  }
</script>

<section>
  <h2>{campaignsOnly?'Διαφημίσεις και χάρτης':'Επαλήθευση επιχειρήσεων'}</h2>
  <p>{campaignsOnly?'Όρισε τιμή, έλεγξε την είσπραξη και ενεργοποίησε την προβολή. Η καταχώριση παραστατικού δεν χρεώνει κάρτα.':'Έλεγξε το όνομα, τη διεύθυνση και τα στοιχεία της σελίδας. Η έγκριση δεν ενεργοποιεί πληρωμένη προβολή.'}</p>
  <div class="tools">
    <label>Αναζήτηση<input type="search" bind:value={query} placeholder="Όνομα ή διεύθυνση"/></label>
    <label>Κατάσταση<select bind:value={filter} onchange={()=>select()}><option value="all">Όλες</option>
      {#each stateFilters as key}<option value={key}>{stateLabel(key)}</option>{/each}</select></label>
  </div>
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
          <div class="placement">
            <header><strong>{promotion(c.kind)} · {c.days} ημέρες</strong><b>{stateLabel(c.state)}</b></header>
            <p>{c.copy}</p>
            <small>{c.amount_cents?money(c.amount_cents):'Χωρίς τιμή'}{c.expires_at?' · Λήξη '+when(c.expires_at):''}</small>
            {#if b.state==='approved'}
              <div class="actions">
                {#if c.state==='pending'||c.state==='quoted'}
                  <button class="admin-primary" disabled={busy} onclick={()=>select(c.id)}>{c.state==='pending'?'Ορισμός τιμής':'Έλεγχος είσπραξης'}</button>
                  <button class="admin-secondary" disabled={busy} onclick={()=>void act(c,'reject')}>Απόρριψη</button>
                {:else if c.state==='active'}
                  <button class="admin-secondary" disabled={busy} onclick={()=>void act(c,'revoke')}>Διακοπή προβολής</button>
                {/if}
              </div>
              {#if c.id===selected && (c.state==='pending'||c.state==='quoted')}
                <form onsubmit={e=>{e.preventDefault(); void act(c,c.state==='pending'?'quote':'settle');}}>
                  {#if c.state==='pending'}
                    <label>Συνολική τιμή σε ευρώ<input inputmode="decimal" bind:value={amount} maxlength="9" required placeholder="0,00"/></label>
                  {:else}
                    <label>Κωδικός εξοφλημένου παραστατικού<input bind:value={reference} required maxlength="64" autocomplete="off" placeholder="INV-…" /></label>
                    <label class="verify"><input type="checkbox" required bind:checked={verified}/> Έχω επαληθεύσει την είσπραξη {money(c.amount_cents??0)} για τη συγκεκριμένη προβολή.</label>
                  {/if}
                  <div class="actions">
                    <button class="admin-primary" disabled={busy||(c.state==='pending'?(price<1||price>10000000):(!verified||!/^INV-[A-Z0-9-]{3,60}$/.test(reference.trim())))}>
                      {c.state==='pending'?'Αποθήκευση τιμής':'Επιβεβαίωση και ενεργοποίηση'}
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
  article{padding:1.2rem;border:1px solid var(--admin-line);border-radius:var(--admin-radius);margin-top:1rem;background:var(--admin-surface);overflow-wrap:anywhere}
  h3{margin:.5rem 0;font:700 1.45rem var(--admin-display)}
  p,small{color:var(--admin-muted);line-height:1.5;margin:.45rem 0}
  .tools,.actions,header,.verify{display:flex;align-items:center;gap:.7rem;flex-wrap:wrap}
  .actions,.tools,form{margin-top:1rem}.tools label{flex:1 1 13rem}
  header{justify-content:space-between} b{color:var(--admin-gold)}
  .placement{margin-top:1rem;border-top:1px solid var(--admin-line);padding:1rem 0}
  label{display:grid;gap:.3rem;min-width:0;font-size:.95rem}
  label input:not([type=checkbox]),select{min-width:0;min-height:44px;background:var(--admin-rail);color:var(--admin-text);border:1px solid var(--admin-border);border-radius:.5rem;padding:.5rem}
  .verify{margin:1rem 0;flex-wrap:nowrap}.verify input{accent-color:var(--admin-gold);width:1.3rem;height:1.3rem}
  form{padding:1rem;border-radius:.5rem;background:var(--admin-soft)}
</style>
