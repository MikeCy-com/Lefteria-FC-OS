<script lang="ts">
  import type {MobileAuthController} from '../controller';
  import {type World,type Business,type Campaign,category,categories,money,promotion,running,stateLabel,when} from './world';
  import WorldMap from './WorldMap.svelte';
  let {world,controller,busy,perform,now,onMeet}:{
    world:World;controller:MobileAuthController;busy:boolean;now:number;
    perform:(task:()=>Promise<{updated:boolean}>,message:string)=>Promise<boolean>;onMeet:(b:Business)=>void
  }=$props();
  let adding=$state(false),name=$state(''),description=$state(''),address=$state(''),kind=$state('cafe');
  let lat=$state<number>(),lon=$state<number>(),target=$state(''),copy=$state(''),days=$state(7),slot=$state('ad');
  let businessKey='',campaignKey='';
  const mine=$derived(world.businesses.filter(b=>b.mine));
  const discovery=$derived(world.businesses.filter(b=>!b.mine&&b.state==='approved'&&b.campaigns.some(c=>running(c,now))));
  const canSave=$derived(name.trim().length>=2 && address.trim().length>=3 && !!description.trim() &&
    lat!==undefined&&lon!==undefined&&Math.abs(lat)<=90&&Math.abs(lon)<=180);
  function pin(y:number,x:number){lat=y;lon=x;businessKey='';}
  async function create(){
    if(!canSave||lat===undefined||lon===undefined||busy)return;
    businessKey ||= crypto.randomUUID();
    const body={id:businessKey,name:name.trim(),address:address.trim(),description:description.trim(),
      category:kind,latitude:lat,longitude:lon};
    if(await perform(()=>controller.world.createBusiness(body),'Το αίτημα ελέγχου της σελίδας καταχωρίστηκε.')){
      adding=false;name='';address='';description='';lat=undefined;lon=undefined;businessKey='';
    }
  }
  async function request(){
    if(!target||!copy.trim()||days<1||days>90||busy||!(slot==='listing'?world.paid_listings:world.ads))return;
    campaignKey ||= crypto.randomUUID();
    const body={id:campaignKey,business_id:target,kind:slot,copy:copy.trim(),days};
    if(await perform(()=>controller.world.bookCampaign(body),'Ζήτησες προσφορά. Θα δεις την τιμή στη σελίδα της επιχείρησης.')){
      target='';campaignKey='';copy='';
    }
  }
  function withdraw(row:Campaign|Business){
    const type='campaigns' in row?'business':'campaign';
    if(!confirm(type==='business'?'Απόσυρση σελίδας και όλων των ενεργών προβολών;':'Θέλεις να αποσύρεις την προβολή;'))return;
    void perform(()=>controller.world.withdraw({id:row.id,target:type,revision:row.revision}),'Η απόσυρση καταχωρίστηκε.');
  }
</script>

<div class="row"><h2>Οι σελίδες μου</h2>
  <button class="primary" disabled={busy} onclick={()=>adding=!adding}>{adding?'Κλείσιμο':'+ Νέα σελίδα'}</button>
</div>
{#if adding}
  <article>
    <h3>Στοιχεία επιχείρησης</h3>
    <p>Δώσε μόνο τη δημόσια επαγγελματική διεύθυνση. Η σελίδα περνά από έλεγχο. Η δημιουργία της δεν περιλαμβάνει προβολή στον χάρτη.</p>
    <form oninput={()=>businessKey=''} onsubmit={e=>{e.preventDefault();void create();}}>
      <fieldset disabled={busy}>
        <div class="split"><div>
          <label>Επωνυμία<input bind:value={name} minlength="2" maxlength="80" required/></label>
          <label>Κατηγορία<select bind:value={kind}>{#each Object.entries(categories) as [key,title]}<option value={key}>{title}</option>{/each}</select></label>
          <label>Διεύθυνση και πόλη<input bind:value={address} minlength="3" maxlength="180" required/></label>
          <label>Περιγραφή<textarea bind:value={description} rows="3" maxlength="400" required></textarea></label>
        </div><div>
          <p>Επίλεξε το σημείο της επιχείρησης ή συμπλήρωσε τις συντεταγμένες.</p>
          <WorldMap venues={[]} peers={[]} pick={pin} select={()=>{}}/>
          <div class="coordinates">
            <label>Πλάτος<input type="number" step="any" min="-90" max="90" bind:value={lat} required/></label>
            <label>Μήκος<input type="number" step="any" min="-180" max="180" bind:value={lon} required/></label>
          </div>
        </div></div>
        <label class="inline"><input type="checkbox" required/> Έχω δικαίωμα εκπροσώπησης αυτής της επιχείρησης.</label>
        <button class="primary" disabled={!canSave}>Αποστολή για έλεγχο</button>
      </fieldset>
    </form>
  </article>
{/if}
{#each mine as b (b.id)}
  <article><small>{category(b.category)} · {stateLabel(b.state)}</small><h3>{b.name}</h3>
    <p>{b.address}</p><p>{b.description}</p>
    {#each b.campaigns as c (c.id)}
      <div class="budget">
        <b>{promotion(c.kind)} · {c.state==='active'&&!running(c,now)?'Δεν προβάλλεται':stateLabel(c.state)}</b><p>{c.copy}</p>
        <small>{c.days} ημέρες · {c.amount_cents!=null ? money(c.amount_cents) : 'Χωρίς τιμή'}{c.expires_at?' · Λήξη '+when(c.expires_at):''}</small>
        {#if c.state==='quoted'}
          <p>Η τιμή καλύπτει όλη τη διάρκεια. Η προβολή ξεκινά μόνο αφού επαληθευτεί η εξόφληση αυτής της προσφοράς. Δεν γίνεται χρέωση στην εφαρμογή.</p>
          <p>Κωδικός αιτήματος · {c.id} · Έκδοση {c.revision}</p>
        {/if}
        {#if ['active','quoted','pending'].includes(c.state)}
          <button class="secondary" disabled={busy} onclick={()=>withdraw(c)}>Απόσυρση προβολής</button>
        {/if}
      </div>
    {/each}
    {#if b.state==='approved'&&(world.ads||world.paid_listings)}
      {#if target===b.id}
        <form oninput={()=>campaignKey=''} onsubmit={e=>{e.preventDefault();void request();}}>
          <label>Τύπος προβολής<select bind:value={slot}>
            {#if world.ads}<option value="ad">Χορηγούμενη διαφήμιση</option>{/if}
            {#if world.paid_listings}<option value="listing">Καταχώριση στον χάρτη</option>{/if}
          </select></label>
          <label>Κείμενο προβολής<input required maxlength="200" bind:value={copy}/></label>
          <label>Διάρκεια σε ημέρες<input type="number" required min="1" max="90" step="1" bind:value={days}/></label>
          <button class="primary" disabled={busy}>Ζήτησε προσφορά</button>
          <button class="secondary" type="button" disabled={busy} onclick={()=>target=''}>Άκυρο</button>
        </form>
      {:else}
        <button class="primary" disabled={busy} onclick={()=>{target=b.id;slot=world.ads?'ad':'listing';copy='';days=7;campaignKey='';}}>Προώθηση επιχείρησης</button>
      {/if}
    {/if}
    {#if b.state==='pending'||b.state==='approved'}
      <button class="secondary" disabled={busy} onclick={()=>withdraw(b)}>Απόσυρση σελίδας</button>
    {/if}
  </article>
{:else}{#if !adding}<p>Δεν έχεις δημιουργήσει σελίδα επιχείρησης.</p>{/if}{/each}
<h2>Ανακάλυψε επιχειρήσεις</h2>
{#each discovery as b (b.id)}
  <article>
    <small>Χορηγούμενο · {category(b.category)}</small><h3>{b.name}</h3>
    <p>{b.address}</p><p>{b.description}</p>
    {#each b.campaigns.filter(c=>running(c,now)) as c}<strong>{c.copy}</strong>{/each}
    {#if world.meetups_enabled&&b.campaigns.some(c=>c.kind==='listing'&&running(c,now))}
      <button class="primary" onclick={()=>onMeet(b)}>Συνάντηση εδώ</button>
    {/if}
  </article>
{:else}<p>Δεν υπάρχουν διαθέσιμες προβολές.</p>{/each}
<style>
  fieldset{margin:0;padding:0;border:0;min-width:0}
  .coordinates{display:grid;grid-template-columns:1fr 1fr;gap:.625rem}
  .budget{border-top:1px solid var(--lf-line);padding:1rem 0}
  strong{display:block;color:var(--lf-accent);margin-bottom:.75rem}
</style>
