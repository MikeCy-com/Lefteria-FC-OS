<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import type { PublicOrganization } from '../public/types';
  import { publishedChoices, type CreativeChoice } from '../public/website-campaigns';
  let {owner,kind,approved,change}:{
    owner:PublicOrganization;kind:'product'|'sponsor';approved:string;change:(key:string)=>void
  }=$props();
  let items=$state<CreativeChoice[]>([]),loading=$state(true),failed=$state(false),retry=$state(0);
  let picked=$state<string|null>(null);
  const selected=$derived(items.find(row=>row.key===(picked??approved)));
  $effect(()=>{
    const organization=owner,source=kind,controller=new AbortController();
    void retry;
    items=[];picked=null;loading=true;failed=false;
    void fetch('/api/public/sections?organization_id='+organization,{credentials:'omit',cache:'no-store',signal:controller.signal})
      .then(async response=>{
        if(!response.ok)throw Error();
        const data=await response.json();
        if(data?.organization_id!==organization)throw Error();
        const choices=await publishedChoices(data,organization,source);
        if(!controller.signal.aborted)items=choices;
      }).catch(()=>{if(!controller.signal.aborted)failed=true;})
      .finally(()=>{if(!controller.signal.aborted)loading=false;});
    return ()=>controller.abort();
  });
</script>
{#if loading}<p role="status">Ανάκτηση δημοσιευμένων εικόνων…</p>
{:else if failed}
  <p role="alert">Δεν ήταν δυνατός ο έλεγχος εικόνων.</p>
  <button class="admin-secondary" type="button" onclick={()=>retry++}>Δοκίμασε ξανά</button>
{:else}
  {#if approved && !selected}
    <p role="alert">Η επιλογή άλλαξε ή αποσύρθηκε. Η προβολή κρύβεται μέχρι να εγκριθεί νέα εικόνα.</p>
  {/if}
  {#if items.length}
    <ChoiceSearch title="Διαθέσιμο υλικό">
      <label>{kind==='sponsor'?'Δημοσιευμένος χορηγός':'Διαθέσιμο προϊόν'}
        <select required value={selected?.key??''} onchange={event=>{picked=event.currentTarget.value;change('');}}>
          <option value="">Επιλογή εικόνας</option>
          {#each items as item}<option value={item.key}>{item.name}</option>{/each}
        </select>
      </label>
    </ChoiceSearch>
    {#if selected}
      <img src={selected.image} alt={selected.name} />
      <label><input type="checkbox" required checked={approved===selected.key}
        onchange={event=>change(event.currentTarget.checked?selected!.key:'')}/>
        Επιβεβαιώνω ότι η εικόνα και το περιεχόμενο είναι κατάλληλα για όλες τις ηλικίες.</label>
    {/if}
  {:else}
    <p>Δεν βρέθηκε δημοσιευμένη εικόνα του συλλόγου για αυτή την προβολή.</p>
  {/if}
{/if}
<style>
  img{display:block;max-width:100%;width:14rem;height:8rem;object-fit:contain;margin-block:12px}
  select{max-width:100%;min-height:44px}
</style>
