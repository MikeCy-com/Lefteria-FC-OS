<script lang="ts">
  import {onMount} from 'svelte';
  import {channels,type MixRules} from '../mobile/fan-feed-mix.ts';
  import type {PublicOrganization} from '../public/types.ts';
  import {labels,previewMix,readEditor,sameRules,type EditorState} from './fan-feed-mix.ts';

  let {organization,canWrite,canPublish,response,onDirty,onBusy}:{
    organization:PublicOrganization;canWrite:boolean;canPublish:boolean;
    response:(path:string,method?:string,body?:unknown)=>Promise<unknown>;
    onDirty:(value:boolean)=>void;onBusy:(value:boolean)=>void
  }=$props();
  type Action='read'|'save'|'publish'|'withdraw';
  const sliders=[...channels,'club_share','freshness','variety'] as const;
  const presets=[
    {label:'Ημέρα αγώνα',weights:{fixtures:10,stories:8,reels:9,freshness:10,polls:6,products:2}},
    {label:'Βίντεο και εικόνα',weights:{reels:10,photos:9,stories:3,events:2,variety:8}},
    {label:'Περισσότεροι φίλαθλοι',weights:{club_share:2,variety:10}}
  ];
  let editor=$state<EditorState|null>(null),draft=$state<MixRules|null>(null);
  let busy=$state(false),stale=$state(false),error=$state(''),notice=$state(''),seed=$state(17);
  let pending=$state<'publish'|'withdraw'|null>(null),alive=false;
  const dirty=$derived(!!editor&&!!draft&&!sameRules(draft,editor.draft??editor.defaults));
  const active=$derived(editor?.published??editor?.defaults);
  const preview=$derived(draft?previewMix(organization,draft,seed):[]);
  const disabled=$derived(!canWrite||busy||stale||!!pending);
  const name=$derived(organization==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία');
  $effect(()=>onDirty(dirty));
  $effect(()=>onBusy(busy));
  async function run(action:Action){
    if(busy||!alive)return;
    const publish=action==='publish'||action==='withdraw';
    if(action!=='read'&&(!editor||!canWrite||stale||!draft||publish&&(!canPublish||dirty||pending!==action)))return;
    if(action==='read'&&dirty&&!window.confirm('Να χαθούν οι αλλαγές που δεν αποθήκευσες στο Feed;'))return;
    busy=true;pending=null;notice='';error='';
    try{
      const payload=await response(publish?'/mix/publication':'/mix',action==='read'?'GET':publish?'POST':'PUT',
        action==='read'?undefined:{expected_revision:editor!.revision,...(publish?{publish:action==='publish'}:{draft})});
      if(!alive)return;
      const next=readEditor(payload,organization);
      editor=next;draft={...(next.draft??next.defaults)};stale=false;
      notice=action==='save'?'Το προσχέδιο αποθηκεύτηκε.':action==='publish'?'Η νέα σειρά θα ισχύσει στην επόμενη ανανέωση του Feed.':
        action==='withdraw'?'Οι προεπιλογές είναι ξανά ενεργές. Το προσχέδιο διατηρήθηκε.':'';
    }catch(cause){
      if(!alive)return;
      const status=cause&&typeof cause==='object'&&'status' in cause?cause.status:null;
      if(status===401||status===403){editor=null;draft=null;error='Τα δικαιώματά σου άλλαξαν.';}
      else if(status===409){stale=true;error='Άλλος διαχειριστής άλλαξε τις ρυθμίσεις. Ανανέωσε για να δεις τη νέα έκδοση.';}
      else error=status===422?'Έλεγξε τις τιμές και την αποθηκευμένη έκδοση.':'Δεν επιβεβαιώθηκε η ενέργεια. Ανανέωσε τις ρυθμίσεις.';
    }finally{if(alive)busy=false;}
  }
  onMount(()=>{alive=true;void run('read');return()=>{alive=false;};});
</script>

<section class="admin-panel mix" id="fan-feed-mix" aria-labelledby="mix-title" aria-busy={busy}>
  <header>
    <div><small>{name} / Feed</small><h2 id="mix-title">Για εσένα</h2></div>
    <button class="admin-secondary" disabled={busy} onclick={()=>void run('read')}>Ανανέωση ρυθμίσεων</button>
  </header>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if busy&&!editor}<p role="status">Φόρτωση ρυθμίσεων…</p>{/if}
  {#if editor&&draft&&active}
    <p>Διάλεξε πόσο συχνά θα εμφανίζεται κάθε είδος δημοσίευσης της ομάδας στο Feed. Το 0 το αφαιρεί από το «Για εσένα». Οι σελίδες της ομάδας και τα προφίλ παραμένουν διαθέσιμα.</p>
    <div class="layout">
      <fieldset disabled={disabled}>
        <legend>Περιεχόμενο ομάδας</legend>
        {#if canWrite}
          <div class="presets">
            {#each presets as preset}
              <button onclick={()=>{if(draft)draft={...draft,...preset.weights};}}>{preset.label}</button>
            {/each}
          </div>
        {/if}
        {#each sliders as key,index}
          {#if index===channels.length}<h3>Σειρά προβολής</h3>{/if}
          <label class="weight">
            <span>{labels[key]}{#if draft[key]!==active[key]}<small>Τώρα {active[key]}</small>{/if}</span>
            <input type="range" min="0" max="10" step="1" bind:value={draft[key]}/>
            <output>{draft[key]}</output>
          </label>
        {/each}
        <p>Η παρουσία ομάδας καθορίζει πόσο συχνά μπαίνουν δικές της αναρτήσεις ανάμεσα στις αναρτήσεις των φιλάθλων και της άλλης ομάδας. Στο 0 συνεχίζουν να ισχύουν οι ξεχωριστές ρυθμίσεις διαφημίσεων.</p>
        <h3>Χορηγούμενες προβολές</h3>
        <label class="switch"><input type="checkbox" bind:checked={draft.ads_enabled}/> Ενεργές διαφημίσεις της ομάδας</label>
        <label class="weight"><span>Αναρτήσεις ανάμεσα στις προβολές</span>
          <input type="range" min="3" max="20" bind:value={draft.ad_gap} disabled={!draft.ads_enabled}/><output>{draft.ad_gap}</output>
        </label>
        <p>Ισχύει το μεγαλύτερο διάστημα ανάμεσα σε αυτή τη ρύθμιση και τη συχνότητα της κάθε διαφήμισης. <a href="#fan-advertisements">Διαχείριση διαφημίσεων ↓</a></p>
      </fieldset>
      <aside>
        <div class="preview-head"><h3>Ενδεικτική σειρά</h3><button onclick={()=>seed++}>Άλλη σειρά ↻</button></div>
        <p>Δείγμα 12 θέσεων για την επιλεγμένη ομάδα και τους φιλάθλους. Το πραγματικό Feed εξαρτάται από τις διαθέσιμες αναρτήσεις, τις άδειες και τις ενεργές διαφημίσεις.</p>
        <ol>
          {#each preview as item,index}
            <li class:club={item!=='fans'}><span>{String(index+1).padStart(2,'0')}</span>{item==='fans'?'Φίλαθλος':labels[item]}</li>
          {/each}
        </ol>
        {#if !draft.club_share||!channels.some(key=>draft?.[key])}<p role="status">Καμία κανονική δημοσίευση αυτής της ομάδας δεν θα μπαίνει στο «Για εσένα».</p>{/if}
        <p>Σε ισχύ · {editor.active?'Έκδοση '+editor.active:'Προεπιλογές'}
          {#if editor.publishedAt}<br/>{new Date(editor.publishedAt).toLocaleString('el-CY',{timeZone:'Asia/Nicosia'})}{/if}
          <br/>{active.ads_enabled?'Διαφημίσεις ανά '+active.ad_gap+' ή περισσότερες αναρτήσεις':'Διαφημίσεις σε παύση'}</p>
      </aside>
    </div>
    {#if canWrite}
      <footer>
        {#if pending}
          <strong>{pending==='publish'?'Δημοσίευση του αποθηκευμένου προσχεδίου για την ομάδα;':'Επιστροφή στις προεπιλογές; Θα επιτρέπονται ξανά οι ενεργές διαφημίσεις.'}</strong>
          <button class="admin-primary" disabled={!canPublish||busy||stale||dirty} onclick={()=>pending&&void run(pending)}>{pending==='publish'?'Δημοσίευση ρυθμίσεων':'Επαναφορά προεπιλογών'}</button>
          <button class="admin-secondary" onclick={()=>pending=null}>Ακύρωση</button>
        {:else}
          <span>{dirty?'Μη αποθηκευμένες αλλαγές':editor.draft?'Προσχέδιο · '+editor.revision:'Χωρίς προσχέδιο'}</span>
          <button class="admin-secondary" disabled={disabled} onclick={()=>{if(editor)draft={...editor.defaults};}}>Προεπιλογές</button>
          <button class="admin-secondary" disabled={disabled||!dirty} onclick={()=>void run('save')}>Αποθήκευση προσχεδίου</button>
          {#if canPublish}
            <button class="admin-primary" disabled={disabled||dirty||!editor.draft||!!editor.published&&sameRules(draft,editor.published)} onclick={()=>pending='publish'}>Δημοσίευση</button>
            {#if editor.published}<button class="admin-secondary" disabled={disabled||dirty} onclick={()=>pending='withdraw'}>Απόσυρση</button>{/if}
          {/if}
        {/if}
      </footer>
    {/if}
  {/if}
</section>

<style>
  .mix{margin-block:24px;scroll-margin-top:96px;min-width:0;padding:clamp(16px,3vw,34px);border-top:4px solid var(--lf-accent)}
  header,footer,.presets,.preview-head,.switch{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  header,.preview-head{justify-content:space-between}
  h2,h3,legend{font:800 26px/1.1 var(--lf-heading);margin:0}
  h2{font-size:clamp(38px,5vw,56px)}
  h3{margin-block:20px 8px}
  .preview-head h3{margin:0}
  p{color:var(--lf-muted);line-height:1.55;font-size:14px;max-width:84ch}
  p[role=alert],a,small,output{color:var(--lf-accent);font-weight:700}
  .layout{display:grid;grid-template-columns:minmax(0,1.35fr) minmax(270px,1fr);gap:clamp(18px,4vw,48px)}
  fieldset{padding:0;border:0;min-width:0;margin:0}
  .presets{margin:14px 0}
  .presets button,.preview-head button{font:inherit;font-size:13px;font-weight:700;min-height:44px;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);color:inherit;padding:5px 10px}
  button:enabled{cursor:pointer}
  button:disabled{opacity:.55}
  button:enabled:hover{border-color:var(--lf-accent)}
  .weight{display:grid;grid-template-columns:minmax(100px,1fr) minmax(85px,1fr) 26px;gap:10px;align-items:center;min-height:48px;border-bottom:1px solid var(--lf-line);font-weight:600;font-size:14px}
  .weight small{display:block}
  input{accent-color:var(--lf-accent)}
  input[type=range]{width:100%;margin:0;min-height:44px}
  .switch input{width:20px;height:20px}
  output{text-align:end;font:700 22px/1 var(--lf-heading)}
  aside{background:var(--lf-bg);padding:16px;border-radius:var(--lf-radius);align-self:start;min-width:0;border:1px solid var(--lf-line)}
  ol{display:grid;list-style:none;padding:0;gap:5px}
  li{padding:8px 12px;border-inline-start:3px solid var(--lf-line);background:var(--lf-surface);font-size:14px;font-weight:650}
  li span{color:var(--lf-muted);margin-right:12px;font-variant-numeric:tabular-nums}
  li.club{border-color:var(--lf-accent);background:var(--lf-accent-wash)}
  footer{justify-content:flex-end;margin-top:20px;border-top:1px solid var(--lf-line);padding-top:16px}
  footer span{margin-right:auto}
  @media(max-width:850px){.layout{grid-template-columns:1fr}footer button{flex:1 1 155px}}
</style>
