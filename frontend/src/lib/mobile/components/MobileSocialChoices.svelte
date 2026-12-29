<script lang="ts">
  import type {MobileAuthController} from '../controller.ts';
  import type {FanChoices} from '../fan-social.ts';
  import {onMount} from 'svelte';
  let {controller}:{controller:MobileAuthController}=$props();
  const labels=[
    ['portrait','Φωτογραφία δίπλα στις αναρτήσεις'],
    ['mentions','Αναφορές στο όνομά μου με @'],
    ['reposts','Αναδημοσιεύσεις από άλλα μέλη'],
    ['sharing','Κοινοποίηση συνδέσμου']
  ] as const;
  let current=$state<FanChoices|null>(null),draft=$state<FanChoices|null>(null),busy=$state(false);
  let message=$state(''),stale=$state(false),alive=false;
  const dirty=$derived(labels.some(([key])=>current?.[key]!==draft?.[key]));
  async function run(save=false){
    if(busy||!alive)return;
    if(save&&(!draft||!dirty||stale))return;
    if(save&&current&&draft&&((current.sharing&&!draft.sharing)||(current.reposts&&!draft.reposts)||(current.mentions&&!draft.mentions))
      &&!window.confirm('Η απενεργοποίηση καταργεί και τις υπάρχουσες συνδέσεις για τις επιλογές που έκλεισες. Συνέχεια;'))return;
    busy=true;message='';
    try{
      const value=save&&draft?await controller.saveFanSocialChoices(draft):await controller.getFanSocialChoices();
      if(!alive)return;
      current=value;draft={...value};stale=false;
      message=save?'Οι επιλογές σου αποθηκεύτηκαν.':'';
    }catch(cause){
      if(!alive)return;
      const status=cause&&typeof cause==='object'&&'status' in cause?cause.status:null;
      stale=status===409||status===422;
      if(status===401||status===403){current=null;draft=null;}
      message=stale?'Οι ρυθμίσεις ή η φωτογραφία σου άλλαξαν. Κάνε ανανέωση.':'Δεν επιβεβαιώθηκε η ενέργεια. Δοκίμασε ξανά.';
    }finally{if(alive)busy=false;}
  }
  onMount(()=>{alive=true;return()=>{alive=false;};});
</script>

<details ontoggle={event=>{if(event.currentTarget.open&&!current)void run();}}>
  <summary>Φωτογραφία, αναφορές και κοινοποιήσεις</summary>
  {#if draft}
    <p>Οι αναδημοσιεύσεις και οι σύνδεσμοι αφορούν μόνο αναρτήσεις για όλη την κοινότητα. Αν απενεργοποιήσεις μια επιλογή, σταματούν να λειτουργούν και οι αντίστοιχες παλιές συνδέσεις.</p>
    {#each labels as [key,title]}
      <label><input type="checkbox" disabled={busy||stale||key==='portrait'&&!draft.portrait_available} bind:checked={draft[key]}/>{title}</label>
    {/each}
    <p>{draft.portrait_available?'Η φωτογραφία εμφανίζεται μόνο σε μέλη που έχουν πρόσβαση. Αν αλλάξεις φωτογραφία, ενεργοποίησέ την ξανά.':'Πρόσθεσε πρώτα μια φωτογραφία στο προφίλ σου.'}</p>
    <button class="save" disabled={busy||stale||!dirty} onclick={()=>void run(true)}>Αποθήκευση</button>
  {/if}
  {#if busy||message}<p role="status">{busy?'Ενημέρωση…':message}</p>{/if}
  {#if !busy&&(stale||!current)}<button onclick={()=>void run()}>Ανανέωση ρυθμίσεων</button>{/if}
</details>
<style>
  details{padding:10px 0;border-block:1px solid var(--lf-line);margin-top:12px}
  summary{cursor:pointer;font:700 19px/1.2 var(--lf-heading);padding-block:12px}
  label{display:flex;align-items:center;gap:12px;min-height:48px;font-size:14px;font-weight:600;cursor:pointer}
  input{accent-color:var(--lf-accent);width:20px;height:20px;flex:none}
  p{color:var(--lf-muted);font-size:13px;line-height:1.5}
  button{cursor:pointer;font:inherit;font-weight:700;min-height:44px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:8px 14px;background:var(--lf-bg);color:var(--lf-text)}
  button.save{background:var(--lf-accent);color:var(--lf-on-accent)}
  button:disabled{opacity:.55}
</style>
