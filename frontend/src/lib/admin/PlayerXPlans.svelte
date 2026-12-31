<script lang="ts">
  import {onMount,tick} from 'svelte';
  import AdminFilteredList from './AdminFilteredList.svelte';
  import AdminRecordsTable from './AdminRecordsTable.svelte';
  import AdminDashboardSummary from './AdminDashboardSummary.svelte';
  import AdminStatTile from './AdminStatTile.svelte';
  import {createApiClient} from '../api/client.ts';
  import type {components} from '../api/schema';
  import {euro,stamp,parseEuro,readBoard,validLabel,type Board,type Ticket,type Offer} from '../playerx/membership.ts';

  let {onExpired}:{onExpired:()=>void}=$props();
  type Command=components['schemas']['PlayerXPlanCommand'];
  const path='/api/admin/settings/providers/playerx/plans';
  const lifetime=new AbortController();
  const actions={publish:'Δημοσίευση',pause:'Παύση',archive:'Αρχειοθέτηση',review:'Έναρξη ελέγχου',decline:'Απόρριψη',close:'Ολοκλήρωση ελέγχου'};
  type Action=keyof typeof actions;
  let board=$state<Board|null>(null),pending=$state<{command:Command;title:string;detail:string}|null>(null);
  let name=$state(''),amount=$state(''),notice=$state(''),error=$state(''),busy=$state(false);
  const cents=$derived(parseEuro(amount));
  const live=$derived(board?.offers.find(o=>o.state==='published'));
  const ready=$derived(!busy&&!pending&&board&&board.offers.length<30&&validLabel(name.trim())&&cents!==null);

  let origin:HTMLElement|null=null;
  let requests=$state<{filterBy:(value:string)=>void}>();
  let editor=$state<HTMLInputElement>();
  const submitted=$derived(board?.requests.filter(row=>row.state==='submitted').length??0);
  const stateLabel=(item:Ticket)=>item.state==='reviewing'?'Υπό έλεγχο':'Νέο αίτημα';
  function focusConfirmation(node:HTMLElement){node.focus();}
  async function cancel(){
    pending=null;
    await tick();
    origin?.focus();
    origin=null;
  }
  function choose(action:Action,row:Offer|Ticket,source:HTMLElement){
    if(!board||pending||busy)return;
    origin=source;
    const label=row.label+' · '+euro(row.price_cents);
    const detail='school_code' in row?
      row.school_code+' · '+label+'. Ο μαθητής θα λάβει ειδοποίηση. Η συνδρομή και οι πληρωμές μένουν ως έχουν.':
      action==='publish'?label+'. Η τιμή θα ισχύει για νέες συνδρομές παίκτη της Ακαδημίας σε όλα τα κανάλια.'+
        (live?' Αντικαθιστά το «'+live.label+'» ('+euro(live.price_cents)+').':''):
      action==='pause'?label+'. Θα σταματήσουν οι νέες συνδρομές παίκτη στην κοινή τιμή της Ακαδημίας.':
      label+'. Το προσχέδιο θα αφαιρεθεί από τη λίστα.';
    pending={title:actions[action],detail,command:{action,id:row.id,revision:'revision' in row?row.revision:board.revision}};
    notice=error='';
  }

  async function sync(body?:Command){
    if(busy)return;
    const before=board;
    if(body&&!before)return;
    origin=null;
    busy=true;notice=error='';pending=null;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([lifetime.signal,AbortSignal.timeout(15000)])};
    try{
      const {response,data}=body?await api.POST(path,{...options,headers:{'X-Lefteria-Admin':'1'},body}):await api.GET(path,options);
      if(lifetime.signal.aborted)return;
      if(response.status===401){board=null;onExpired();return;}
      if(response.status===403){board=null;error='Χρειάζεσαι δικαιώματα διαχείρισης συνδρομών της Ακαδημίας.';return;}
      if(response.status===409){board=null;error='Τα στοιχεία άλλαξαν ή το αίτημα δεν είναι πλέον διαθέσιμο. Ανανέωσε τη λίστα πριν συνεχίσεις.';return;}
      const next=response.ok?readBoard(data):null;
      if(!next||(body&&before&&['create','publish','pause','archive'].includes(body.action)&&next.revision!==before.revision+1))throw Error();
      board=next;
      if(body?.action==='create'){name=amount='';notice='Το προσχέδιο αποθηκεύτηκε. Δημοσίευσέ το όταν είναι έτοιμο.';}
      else if(body)notice='Η αλλαγή αποθηκεύτηκε.';
    }catch{
      if(lifetime.signal.aborted)return;
      board=null;error='Δεν επιβεβαιώθηκε η κατάσταση. Ανανέωσε τη λίστα πριν κάνεις άλλη αλλαγή.';
    }finally{if(!lifetime.signal.aborted)busy=false;}
  }

  function create(event:SubmitEvent){
    event.preventDefault();
    if(ready&&board&&cents!==null)void sync({action:'create',revision:board.revision,label:name.trim(),price_cents:cents});
  }
  onMount(()=>{void sync();return()=>lifetime.abort();});
</script>

{#snippet confirm(id:string)}
  {#if pending&&pending.command.id===id}
    {@const decision=pending}
    <div class="confirm" role="group" aria-label="Επιβεβαίωση αλλαγής" tabindex="-1" use:focusConfirmation>
      <strong>{decision.title}</strong>
      <p>{decision.detail}</p>
      <div class="actions">
        <button class="admin-primary" type="button" disabled={busy} onclick={()=>void sync(decision.command)}>{decision.title}</button>
        <button class="admin-secondary" type="button" onclick={()=>void cancel()}>Ακύρωση</button>
      </div>
    </div>
  {/if}
{/snippet}

<section class="admin-panel" aria-labelledby="plans-heading" aria-busy={busy}>
  <div class="line">
    <h2 id="plans-heading">Συνδρομές PlayerX</h2>
    <button class="admin-secondary" type="button" disabled={busy||!!pending} onclick={()=>void sync()}>Ανανέωση</button>
  </div>
  <p>Μία κοινή τιμή για νέες συνδρομές παίκτη της Ακαδημίας. Οι ενεργές συνδρομές, οι ανοιχτές πληρωμές και η δωρεάν πρόσβαση του συλλόγου διατηρούνται.</p>
  {#if busy}<p role="status">Ενημέρωση…</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if board}
    <AdminDashboardSummary title="Προγράμματα και αιτήματα"
      context={board.queue_size>40?'Η λίστα περιλαμβάνει τα 40 παλαιότερα ανοιχτά αιτήματα.':'Ενεργή τιμή για 30 ημέρες'}>
      <AdminStatTile icon="file" value={live?euro(live.price_cents):'—'} label="Δημοσιευμένη τιμή"
        hint={live?.label??'Χωρίς δημοσιευμένο πρόγραμμα'}/>
      <AdminStatTile icon="pencil" value={board.offers.filter(o=>o.state==='draft').length} label="Προσχέδια"
        hint="Δημιουργία προσχεδίου" disabled={busy||!!pending} onclick={()=>editor?.focus()}/>
      <AdminStatTile icon="clock" value={submitted} label="Νέα στη λίστα" highlight={submitted>0}
        disabled={busy||!!pending||!board.requests.length} onclick={()=>requests?.filterBy('submitted')}/>
      <AdminStatTile icon="eye" value={board.requests.length-submitted} label="Υπό έλεγχο στη λίστα"
        disabled={busy||!!pending||!board.requests.length} onclick={()=>requests?.filterBy('reviewing')}/>
    </AdminDashboardSummary>
    <form onsubmit={create}>
      <label>Όνομα προγράμματος
        <input bind:this={editor} bind:value={name} aria-invalid={!!name&&!validLabel(name.trim())} aria-describedby="plan-hint" maxlength="64" required placeholder="π.χ. Σχολή ποδοσφαίρου" disabled={busy||!!pending}/>
      </label>
      <label>Τιμή 30 ημερών (€)
        <input bind:value={amount} aria-invalid={!!amount&&cents===null} aria-describedby="plan-hint" inputmode="decimal" maxlength="8" required placeholder="12,50" disabled={busy||!!pending}/>
      </label>
      <button class="admin-primary" disabled={!ready} type="submit">Αποθήκευση προσχεδίου</button>
    </form>
    <div id="plan-hint" role="status">
    {#if board.offers.length>=30}<p>Αρχειοθέτησε ένα προσχέδιο για να δημιουργήσεις νέο.</p>
    {:else if amount&&cents===null}<p>Βάλε ποσό από 1 έως 10.000 € με έως δύο δεκαδικά ψηφία.</p>
    {:else if name&&!validLabel(name.trim())}<p>Χρησιμοποίησε 2 έως 64 χαρακτήρες για το όνομα.</p>
    {:else if cents!==null&&validLabel(name.trim())}
      <p><strong>{name.trim()} · {euro(cents)} / 30 ημέρες</strong> · Αποθήκευση ως προσχέδιο. Η δημοσίευση γίνεται χωριστά.</p>
    {:else}<p>Η τιμή αφορά 30 ημέρες. Το προσχέδιο δεν αλλάζει τις ενεργές συνδρομές.</p>{/if}
    </div>
    {#if !live}<p>Δεν έχει δημοσιευτεί πρόγραμμα από το PlayerX. Η υπάρχουσα ρύθμιση της Ακαδημίας παραμένει ως έχει.</p>{/if}
    {#if board.offers.length}
      <h3>Κατάλογος προγραμμάτων</h3>
      {#key board.offers}
        <AdminFilteredList rows={board.offers} label="Φίλτρα προγραμμάτων" searchLabel="Αναζήτηση προγράμματος"
          statusLabel="Προβολή προγραμμάτων" text={row=>row.label} disabled={busy||!!pending}
          filters={[
            {label:'Δημοσιευμένα',matches:row=>row.state==='published'},
            {label:'Προσχέδια',matches:row=>row.state==='draft'}
          ]} orders={[
            {label:'Όνομα',by:row=>row.label},
            {label:'Χαμηλότερη τιμή',by:row=>row.price_cents},
            {label:'Υψηλότερη τιμή',by:row=>row.price_cents,descending:true}
          ]}>
          {#snippet children(rows:Offer[])}
            <ul aria-label="Προγράμματα PlayerX">
              {#each rows as item (item.id)}
                <li class:live={item.state==='published'}>
                  <div class="line">
                    <div class="info"><small>{item.state==='published'?'Δημοσιευμένο':'Προσχέδιο'}</small>
                      <strong>{item.label} · {euro(item.price_cents)}</strong></div>
                    <div class="actions">
                      {#each item.state==='published'?['pause'] as const:['publish','archive'] as const as action}
                        <button class="admin-secondary" type="button" disabled={busy||!!pending} onclick={event=>choose(action,item,event.currentTarget)}>{actions[action]}</button>
                      {/each}
                    </div>
                  </div>
                  {@render confirm(item.id)}
                </li>
              {/each}
            </ul>
          {/snippet}
        </AdminFilteredList>
      {/key}
    {/if}
    <h3>Αιτήματα πληρωμής · {board.queue_size}</h3>
    <p>Ο έλεγχος ενημερώνει τον μαθητή. Δεν χρεώνει κάρτα και δεν ενεργοποιεί συνδρομή.</p>
    {#if board.queue_size>40}<p>Εμφανίζονται τα 40 παλαιότερα ανοιχτά αιτήματα. Καθώς κλείνουν, εμφανίζονται τα επόμενα.</p>{/if}
    {#if board.requests.length}
      <AdminRecordsTable bind:this={requests} title="Αιτήματα πληρωμής PlayerX" rows={board.requests} disabled={busy||!!pending}
        searchLabel="Κωδικός μαθητή ή πρόγραμμα" text={item=>item.school_code+' '+item.label}
        facets={[{label:'Κατάσταση',values:[['submitted','Νέα αιτήματα'],['reviewing','Υπό έλεγχο']],by:item=>item.state}]}
        columns={[{label:'Μαθητής',by:item=>item.school_code},{label:'Αίτημα',by:item=>Date.parse(item.created_at)},
          {label:'Τιμή',by:item=>item.price_cents},{label:'Ενέργειες'}]}>
        {#snippet cell(item:Ticket,index:number)}
          {#if index===0}<bdi>{item.school_code}</bdi><small>{item.label}</small>
          {:else if index===1}<strong>{stateLabel(item)}</strong><small>{stamp(item.created_at)}</small>
          {:else if index===2}{euro(item.price_cents)}
            {#if !item.current_offer}<small>Το πρόγραμμα δεν είναι διαθέσιμο για αυτόν τον μαθητή.</small>{/if}
          {:else}
            <div class="actions">
              {#if item.state==='reviewing'}
                <button class="admin-secondary" type="button" disabled={busy||!!pending}
                  onclick={event=>choose('close',item,event.currentTarget)}>{actions.close}</button>
              {:else if item.current_offer}
                <button class="admin-secondary" type="button" disabled={busy||!!pending}
                  onclick={event=>choose('review',item,event.currentTarget)}>{actions.review}</button>
              {/if}
              <button class="admin-secondary" type="button" disabled={busy||!!pending}
                onclick={event=>choose('decline',item,event.currentTarget)}>{actions.decline}</button>
            </div>
            {@render confirm(item.id)}
          {/if}
        {/snippet}
      </AdminRecordsTable>
    {:else}<p role="status">Δεν υπάρχουν ανοιχτά αιτήματα.</p>{/if}
  {/if}
</section>

<style>
  section,.confirm,ul,li,.info,label{display:grid;min-width:0;gap:12px}
  section{margin-top:16px;overflow-wrap:anywhere;grid-template-columns:minmax(0,1fr)}
  h2,h3,p,ul{margin:0}h3{margin-top:10px}
  .line,.actions{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  .line{justify-content:space-between}.info{gap:4px}
  p,small{color:var(--admin-muted);line-height:1.55;max-width:76ch}small{font-size:.875rem}
  form{display:grid;grid-template-columns:minmax(0,1fr) minmax(155px,.5fr) auto;align-items:end;gap:12px}
  input,button{font:inherit;min-width:0;min-height:44px}input{width:100%;padding:10px 12px;border:1px solid var(--admin-line);border-radius:8px;color:inherit;background:transparent}
  label,button{font-weight:700}label{gap:6px}
  ul{gap:0;list-style:none;padding:0}
  li{padding:16px 0;border-top:1px solid var(--admin-line)}
  .live,.confirm{border-left:3px solid var(--admin-gold);padding-left:14px}
  .confirm{padding-block:14px}
  .confirm,h3,input{scroll-margin-block-start:8rem}
  .confirm:focus{outline:2px solid var(--admin-accent);outline-offset:3px}
  small{display:block}
  #plan-hint{min-height:1.5rem}
  .actions button{max-width:100%;white-space:normal;overflow-wrap:anywhere}
  [role="alert"]{color:var(--admin-error-ink)}
  button:disabled{opacity:.55}
  @media(max-width:850px){form{grid-template-columns:minmax(0,1fr)}.actions{width:100%}.actions button{flex:1 1 auto}}
</style>
