<script lang="ts">
  import PlayerXPlans from './PlayerXPlans.svelte';
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {components} from '../api/schema';
  let {onExpired}:{onExpired:()=>void}=$props();
  type Settings=components['schemas']['PaymentSettings'];
  const path='/api/admin/settings/providers/playerx';
  let record=$state<Settings|null>(null);
  let desired=$state(false),busy=$state(true),error=$state(''),notice=$state('');
  const pending=new AbortController();
  async function sync(save=false){
    const previous=record;
    if(save&&(!previous||busy||previous.payabl_enabled===desired))return;
    busy=true;error='';notice='';
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,redirect:'error' as const,
      signal:AbortSignal.any([pending.signal,AbortSignal.timeout(15000)])};
    try{
      const {response,data}=save&&previous
        ?await api.PUT(path,{...options,headers:{'X-Lefteria-Admin':'1'},body:{
          expected_revision:previous.revision,payabl_enabled:desired
        }})
        :await api.GET(path,options);
      if(pending.signal.aborted)return;
      if(response.status===401){onExpired();return;}
      if(response.status===409){
        record=null;error='Η ρύθμιση άλλαξε από άλλον διαχειριστή. Φόρτωσε την τελευταία έκδοση.';return;
      }
      if(!response.ok||!data||typeof data.payabl_enabled!=='boolean'||typeof data.sandbox_ready!=='boolean'||
         typeof data.revision!=='number'||!Number.isSafeInteger(data.revision)||data.revision<0||
         (save&&previous&&(data.revision!==Number(previous.revision)+1||data.payabl_enabled!==desired)))throw Error();
      record=data;desired=record.payabl_enabled;
      if(save)notice='Η επιλογή πληρωμής αποθηκεύτηκε.';
    }catch{
      if(!pending.signal.aborted){record=null;error='Δεν επιβεβαιώθηκε η ρύθμιση πληρωμών του PlayerX.';}
    }finally{if(!pending.signal.aborted)busy=false;}
  }
  onMount(()=>{void sync();return()=>pending.abort();});
</script>

<section class="admin-panel" aria-labelledby="playerx-payments" aria-busy={busy}>
  <h2 id="playerx-payments">Τρόποι πληρωμής PlayerX</h2>
  <p>Μόνο για νέες συνδρομές εξωτερικών μαθητών. Η αλλαγή δεν επηρεάζει τις ενεργές συνδρομές ή τη δωρεάν πρόσβαση των παικτών της ΛΕΥΤΕΡΙΑΣ.</p>
  {#if busy&&!record}<p role="status">Ανάκτηση ρυθμίσεων…</p>
  {:else if record}
    <label><input type="checkbox" bind:checked={desired} disabled={busy}/> Κάρτα μέσω payabl. · Δοκιμαστικό περιβάλλον</label>
    <p>{record.sandbox_ready?'Η δοκιμαστική σύνδεση είναι ρυθμισμένη.':'Η δοκιμαστική σύνδεση δεν έχει ρυθμιστεί.'} Οι πραγματικές χρεώσεις παραμένουν απενεργοποιημένες.</p>
    <button class="admin-primary" type="button" disabled={busy||desired===record.payabl_enabled} onclick={()=>void sync(true)}>
      {busy?'Αποθήκευση…':'Αποθήκευση επιλογής'}
    </button>
  {/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if error}<p role="alert">{error}</p><button disabled={busy} class="admin-secondary" onclick={()=>void sync()}>Ανανέωση</button>{/if}
</section>
{#if record}<PlayerXPlans {onExpired}/>{/if}
<style>
  section{display:grid;justify-items:start;gap:12px}
  h2,p{margin:0}p{line-height:1.55;max-width:75ch;color:var(--admin-muted)}
  label{display:flex;align-items:center;gap:12px;min-height:48px;cursor:pointer;font-weight:700}
  input{width:22px;height:22px;accent-color:var(--admin-gold)}button{min-height:44px}
  [role="alert"]{color:var(--admin-error-ink)}
</style>
