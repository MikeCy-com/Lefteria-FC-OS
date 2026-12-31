<script lang="ts">
  import {untrack} from 'svelte';
  import {BOARD_OWNER,initialBoards,boardSettings,safeLabel,themes,type BoardTheme} from '../playerx/board-settings.ts';
  import {clubDay} from '../public/fixture-clock.ts';
  import {publishedChoices,type CreativeChoice} from '../public/website-campaigns.ts';
  import PublicCreativePicker from './PublicCreativePicker.svelte';

  let {value,disabled,change}:{value:string;disabled:boolean;change:(text:string)=>void}=$props();
  const model=$state(untrack(()=>boardSettings(value)??initialBoards()));
  let choices=$state<CreativeChoice[]>([]),busy=$state(true),failed=$state(false),retry=$state(0);
  let picking=$state(false),candidate=$state(''),preview=$state(0);
  const approved=$derived(choices.find(c=>c.key===candidate));
  const card=$derived(model.slots[preview]);
  const name=(key:string)=>choices.find(c=>c.key===key)?.name;
  const duplicate=$derived(model.slots.some(c=>c.key===candidate));
  const labels:Record<BoardTheme,string>={gold:'Χρυσό',white:'Λευκό',lime:'Πράσινο'};
  $effect(()=>{
    const abort=new AbortController();
    void retry;busy=true;failed=false;
    void fetch('/api/public/sections?organization_id='+BOARD_OWNER,{signal:abort.signal,cache:'no-store',
      credentials:'omit',redirect:'error'}).then(async response=>{
      if(!response.ok)throw Error();
      const data=await response.json();
      if(data?.organization_id!==BOARD_OWNER)throw Error();
      const rows=await publishedChoices(data,BOARD_OWNER,'sponsor');
      if(!abort.signal.aborted)choices=rows;
    }).catch(()=>{if(!abort.signal.aborted)failed=true;})
      .finally(()=>{if(!abort.signal.aborted)busy=false;});
    return ()=>abort.abort();
  });
  function save(){change(JSON.stringify(model));}
  function move(i:number,to:number){
    const [item]=model.slots.splice(i,1);
    model.slots.splice(to,0,item);preview=to;save();
  }
  function add(){
    if(!approved||!safeLabel(approved.name)||duplicate||model.slots.length>=8||disabled)return;
    const start=clubDay(Date.now())!;
    model.slots.push({key:approved.key,audience:'all_ages',start,end:start,theme:'gold'});
    preview=model.slots.length-1;picking=false;candidate='';save();
  }
</script>

<fieldset class="ribbon" {disabled} data-testid="stadium-settings">
  <legend>Πινακίδες γηπέδου PlayerX</legend>
  <p>Προβάλλεται μόνο το εγκεκριμένο όνομα. Οι ημερομηνίες περιλαμβάνουν την τελευταία ημέρα, σε ώρα Κύπρου.</p>
  <div class="settings">
    <label><input type="checkbox" checked={model.active} disabled={!model.slots.length}
      onchange={e=>{model.active=e.currentTarget.checked;save();}}/> Προβολή χορηγών</label>
    <label>Δευτερόλεπτα ανά προβολή
      <input type="number" min="4" max="30" step="1" value={model.seconds} required
        oninput={e=>{model.seconds=Number(e.currentTarget.value);save();}}/>
    </label>
    <label>Αλλαγή
      <select value={model.effect} onchange={e=>{model.effect=e.currentTarget.value as typeof model.effect;save();}}>
        <option value="fade">Σβήσιμο</option><option value="slide">Κύλιση</option><option value="cut">Άμεση</option>
      </select>
    </label>
  </div>
  {#if busy}<p role="status">Ανάκτηση χορηγών…</p>
  {:else if failed}
    <p role="alert">Δεν ήταν δυνατή η επαλήθευση των χορηγών.</p>
    <button type="button" class="admin-secondary" onclick={()=>retry++}>Νέα προσπάθεια</button>
  {:else if card}
    <div class="led" aria-label="Προεπισκόπηση πινακίδας" style:color={themes[card.theme][1]}
      style:background={themes[card.theme][0]}>{name(card.key)??'PLAYERX'}</div>
  {/if}
  {#if !model.active}<p>Οι πινακίδες θα προβάλλουν τα μηνύματα της σχολής.</p>{/if}
  {#each model.slots as slot,i (slot.key)}
    <div class="slot">
      <strong>{i+1}. {name(slot.key)??(busy?'…':'Χρειάζεται νέα έγκριση')}</strong>
      <div class="settings">
        <label>Από<input required type="date" value={slot.start} onchange={e=>{slot.start=e.currentTarget.value;save();}}/></label>
        <label>Έως<input required type="date" min={slot.start} value={slot.end} onchange={e=>{slot.end=e.currentTarget.value;save();}}/></label>
        <label>Χρώμα<select value={slot.theme} onchange={e=>{slot.theme=e.currentTarget.value as BoardTheme;preview=i;save();}}>
          {#each Object.entries(labels) as [key,title]}<option value={key}>{title}</option>{/each}
        </select></label>
      </div>
      <div class="actions">
        <button type="button" class="admin-secondary" onclick={()=>preview=i}>Προεπισκόπηση</button>
        <button type="button" class="admin-secondary" disabled={!i} onclick={()=>move(i,i-1)}>Πάνω</button>
        <button type="button" class="admin-secondary" disabled={i===model.slots.length-1} onclick={()=>move(i,i+1)}>Κάτω</button>
        <button type="button" class="admin-secondary" onclick={()=>{
          model.slots.splice(i,1);if(!model.slots.length)model.active=false;preview=0;save();
        }}>Αφαίρεση</button>
      </div>
    </div>
  {/each}
  {#if picking}
    <PublicCreativePicker owner={BOARD_OWNER} kind="sponsor" approved={candidate} change={key=>candidate=key}/>
    {#if duplicate}<p role="alert">Ο χορηγός υπάρχει ήδη στη λίστα.</p>
    {:else if approved&&!safeLabel(approved.name)}<p role="alert">Επιλέξτε σύντομο όνομα έως 36 χαρακτήρες χωρίς ειδικά σύμβολα.</p>{/if}
    <div class="actions">
      <button type="button" class="admin-primary" disabled={!approved||duplicate||!safeLabel(approved?.name)} onclick={add}>Προσθήκη</button>
      <button type="button" class="admin-secondary" onclick={()=>{picking=false;candidate='';}}>Ακύρωση</button>
    </div>
  {:else}
    <button type="button" class="admin-secondary" disabled={busy||failed||model.slots.length>=8}
      onclick={()=>picking=true}>Προσθήκη χορηγού ({model.slots.length}/8)</button>
  {/if}
  <p>Αποθηκεύστε το πρόχειρο και επιλέξτε «Έγκριση & δημοσίευση». Η απόσυρση επαναφέρει τα μηνύματα της σχολής.</p>
</fieldset>

<style>
  .ribbon,.slot{min-width:0;display:grid;gap:12px;padding:16px;border:1px solid var(--admin-border);border-radius:var(--admin-radius)}
  .settings{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr));align-items:end;gap:12px}
  .actions{display:flex;gap:8px;flex-wrap:wrap}
  .ribbon :is(button,input:not([type=checkbox]),select){min-height:44px;max-width:100%}
  .led{padding:16px;text-align:center;font-weight:800;font-size:clamp(1rem,3vw,2rem);overflow-wrap:anywhere;border-radius:var(--admin-radius)}
</style>
