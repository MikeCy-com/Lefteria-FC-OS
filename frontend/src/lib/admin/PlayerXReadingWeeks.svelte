<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import ReadingPitch from '../playerx/ReadingPitch.svelte';
  import {themes,kinds,type Topic} from '../playerx/reading.ts';
  import {calendarDay,range,readWeek,preview,labels,hintLabels,draftFrom,nextStepError,
    type Week,type Slot,type Material,type Action,type Hint} from './playerx-reading-weeks.ts';
  import type {HubOrganization} from './hub-editorial.ts';

  let {organization,templates,canWrite,onExpired,onRevoked,onLibrary}:{
    organization:HubOrganization;templates:Topic[];canWrite:boolean;
    onExpired:()=>void;onRevoked:()=>void;onLibrary:()=>void;
  }=$props();
  const controller=new AbortController();
  const steps=['Φάση','Γήπεδο','Αποφάσεις','Καθοδήγηση','Έλεγχος'];
  const hintKeys=Object.keys(hintLabels) as Hint[];
  let week=$state.raw<Week|null>(null),busy=$state(false),error=$state(''),notice=$state('');
  let topic=$state(''),step=$state(0),focus=$state(0),draft=$state<Material|null>(null);
  let picked=$state.raw<Slot|null>(null),heading=$state<HTMLHeadingElement>();
  const entries=$derived(week?.items.filter(i=>i.status!=='withdrawn')??[]);
  const available=$derived(entries.filter(i=>i.available).length);
  const open=$derived(templates.filter(t=>!entries.some(i=>i.material.scene.topic===t.topic)));
  const past=$derived(!!week&&week.week_start<week.current_week);
  const active=$derived(draft??picked?.material);
  const selected=$derived(templates.find(t=>t.topic===active?.scene.topic));
  const missing=$derived(week?.scheduled_topics.filter(t=>!entries.some(i=>i.available&&i.material.scene.topic===t))??[]);
  const material=$derived(active?preview(active):null);
  const point=$derived(draft?.scene.markers.find(m=>m.number===focus));
  export function editing(){return !!draft||busy;}
  function showTop(){void tick().then(()=>heading?.focus());}
  function leave(){
    if(busy||(draft&&!window.confirm('Να ακυρωθεί η δημιουργία; Θα χαθούν οι αλλαγές.')))return;
    draft=null;picked=null;error='';notice='';showTop();
  }
  function show(item?:Slot){
    if(busy)return;
    const source=open.find(t=>t.topic===topic)??open[0];
    if(!item&&(!canWrite||!source||past))return;
    picked=item??null;draft=item?null:draftFrom(source);
    focus=(item?.material??draft)!.scene.markers.find(m=>m.kind==='self')!.number;
    step=item?4:0;error='';notice='';showTop();
  }
  function move(to:number){
    if(!draft||!selected||busy)return;
    error=to>step?nextStepError(draft,selected,step):'';
    if(!error){step=to;showTop();}
  }
  async function sync(action:Action='read',date:string|null=week?.week_start??null){
    if(busy||controller.signal.aborted||(action!=='read'&&(!canWrite||!week||past||!active)))return;
    if(action==='submit'){
      if(!draft||!selected||step!==4)return;
      for(let i=0;i<5;i++){
        error=nextStepError(draft,selected,i);
        if(error){step=i===4?0:i;showTop();return;}
      }
    }
    const prompts={approve:'Ελέγξατε τη φάση, τις επιλογές και τις οδηγίες για κάθε θέση;',
      publish:'Δημοσίευση μόνο για αυτή την εβδομάδα; Η θεματική πρέπει να είναι ενεργή.',
      withdraw:'Απόσυρση αυτής της έκδοσης; Οι απαντήσεις θα διατηρηθούν.'};
    if(action!=='read'&&action!=='submit'&&(!picked||!window.confirm(prompts[action])))return;
    const owner=organization,requested=action==='read'?null:active!.scene.topic;
    const old=week?.items.find(i=>i.material.scene.topic===requested);
    const live=()=>!controller.signal.aborted&&organization===owner;
    busy=true;error='';notice='';
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {response,data,error:failure}=await api.POST('/api/admin/playerx/reading/weeks',{
        credentials:'same-origin',cache:'no-store',redirect:'error',signal:controller.signal,
        headers:{'X-Lefteria-Admin':'1'},body:{organization_id:owner,action,week_start:date,topic:requested,
          version:requested?old?.version??0:null,material:action==='submit'?draft:null}
      });
      if(!live())return;
      if(response.status===401||response.status===403){
        week=null;draft=null;picked=null;response.status===401?onExpired():onRevoked();return;
      }
      if(response.status===409&&failure?.code==='repeat_reading'){
        error='Η ίδια φάση υπάρχει εδώ ή σε διπλανή εβδομάδα. Αλλάξτε την κατάσταση ή τις επιλογές.';step=0;showTop();return;
      }
      if(response.status===400&&draft){
        error='Ελέγξτε τα πεδία και την ημερομηνία. Αλλάξτε τη φάση του προτύπου πριν την υποβολή.';return;
      }
      if(response.status===409){
        error='Η έκδοση ή η πρόσβαση άλλαξε. Ανανεώστε την εβδομάδα πριν συνεχίσετε.';
        week=null;draft=null;picked=null;return;
      }
      const result=response.ok?readWeek(data,owner,date,templates):null;
      if(!result)throw new Error();
      const saved=result.items.find(i=>i.material.scene.topic===requested);
      if(action!=='read'){
        const expected={submit:'submitted',approve:'approved',publish:'published',withdraw:'withdrawn'}[action];
        if(!saved||saved.status!==expected||(action!=='submit'&&saved.version!==old?.version))throw new Error();
        notice={submit:'Στάλθηκε για έλεγχο από δεύτερο υπεύθυνο.',approve:'Η φάση εγκρίθηκε. Ακολουθεί η δημοσίευση.',
          publish:saved.available?'Η φάση προγραμματίστηκε για την επιλεγμένη εβδομάδα.':'Δημοσιεύτηκε. Ελέγξτε την ενεργοποίηση της θεματικής και τις άδειες.',
          withdraw:'Η φάση αποσύρθηκε. Μπορείτε να δημιουργήσετε νέα έκδοση.'}[action];
      }
      week=result;draft=null;picked=null;topic=open[0]?.topic??'';
      if(action!=='read')showTop();
    }catch{
      if(live()){
        if(!draft){week=null;picked=null;}
        error=action==='read'?'Η εβδομάδα δεν φορτώθηκε.':'Δεν επιβεβαιώθηκε η αλλαγή. Ελέγξτε την εβδομάδα πριν δοκιμάσετε ξανά.';
      }
    }finally{if(live())busy=false;}
  }
  onMount(()=>{void sync();return ()=>controller.abort();});
</script>

<section class="weeks" aria-label="Εβδομαδιαίες φάσεις" aria-busy={busy}>
  <div class="row">
    <div><small>PLAYERX / {week?range(week.week_start):'ΣΧΟΛΗ'}</small>
      <h2 tabindex="-1" bind:this={heading}>{draft?steps[step]:picked?'Έλεγχος φάσης':'Αποφάσεις στο γήπεδο'}</h2></div>
    {#if active}<button disabled={busy} onclick={leave}>Πίσω στην εβδομάδα</button>
    {:else}<button disabled={busy} onclick={onLibrary}>Βιβλιοθήκη & ενεργοποίηση</button>{/if}
  </div>
  {#if notice}<p class="success" role="status">{notice}</p>{/if}
  {#if error}<p class="error" role="alert">{error}</p>{/if}
  {#if !week}
    {#if busy}<p role="status">Φόρτωση εβδομάδας…</p>
    {:else}<button onclick={()=>sync('read',null)}>Ανανέωση</button>{/if}
  {:else if active&&material&&selected}
    {@const s=active.scene}
    {#if draft}
      <ol aria-label="Βήματα δημιουργίας">{#each steps as name,i}
        <li class:current={step===i} aria-current={step===i?'step':undefined}>{i+1} · {name}</li>
      {/each}</ol>
    {/if}
    <div class="layout">
      <div class="card pitch">
        <small>{themes[s.category]} · {s.position}</small><h3>{s.title}</h3>
        <p>{s.scene}</p>
        <ReadingPitch scene={material} {focus} onLook={n=>focus=n}
          target={step>=2?s.choices.find(c=>c.correct)?.target:undefined}/>
        <strong>{s.question}</strong>
        <p>{s.objective}</p>
        <p><b>{s.term}</b> · {s.definition}</p>
      </div>
      <div class="card">
        <fieldset disabled={busy}>
          {#if draft&&step===0}
            <h3>Περιγραφή για τον παίκτη</h3>
            <p>Ξεκινήστε από το πρότυπο. Αλλάξτε το αγωνιστικό πρόβλημα και ελέγξτε όλες τις οδηγίες.</p>
            <label>Τίτλος<input maxlength="96" bind:value={draft.scene.title}/></label>
            <label>Θέση<input maxlength="64" bind:value={draft.scene.position}/></label>
            <label>Στόχος<input maxlength="240" bind:value={draft.scene.objective}/></label>
            <label>Τι συμβαίνει στο γήπεδο<textarea maxlength="400" rows="3" bind:value={draft.scene.scene}></textarea></label>
            <label>Ερώτηση<input maxlength="240" bind:value={draft.scene.question}/></label>
            <label>Όρος<input maxlength="64" bind:value={draft.scene.term}/></label>
            <label>Εξήγηση όρου<textarea maxlength="240" bind:value={draft.scene.definition}></textarea></label>
          {:else if draft&&step===1&&point}
            <h3>Διάταξη παικτών</h3>
            <p>Επιλέξτε σημείο στο γήπεδο ή στη λίστα και μετακινήστε το με τους δύο οδηγούς.</p>
            <label>Σημείο<select bind:value={focus}>{#each s.markers as m}
              <option value={m.number}>{m.number} · {kinds[m.kind]}{m.label===kinds[m.kind]?'':' · '+m.label}</option>
            {/each}</select></label>
            <label>Οριζόντια · {point.x}%<input type="range" min="5" max="95" bind:value={point.x}/></label>
            <label>Κατακόρυφα · {point.y}%<input type="range" min="7" max="93" bind:value={point.y}/></label>
            <label>Ετικέτα<input maxlength="64" bind:value={point.label}/></label>
            <label>Τι παρατηρεί ο παίκτης<textarea maxlength="240" bind:value={point.cue}></textarea></label>
            <label>Κάτοχος μπάλας<select bind:value={draft.scene.ball}>{#each s.markers.filter(m=>m.kind!=='space') as m}
              <option value={m.number}>{m.number} · {m.label}</option>
            {/each}</select></label>
          {:else if draft&&step===2}
            <h3>Τρεις αποφάσεις</h3>
            {#each draft.scene.choices as c,i}
              <div class="option" class:best={c.correct}>
                <button class="choice" aria-pressed={c.correct}
                  onclick={()=>{s.choices.forEach(o=>o.correct=o.id===c.id);focus=c.target;}}>
                  {'ΑΒΓ'[i]} · {c.correct?'Σωστή επιλογή':'Ορισμός ως σωστής'}</button>
                <label>Επιλογή {'ΑΒΓ'[i]}<input maxlength="128" bind:value={c.label}/></label>
                <label>Γιατί<textarea maxlength="400" bind:value={c.explanation}></textarea></label>
                <label>Σημείο αναφοράς<select bind:value={c.target}>{#each s.markers as m}
                  <option value={m.number}>{m.number} · {m.label}</option>
                {/each}</select></label>
                <label>Υπενθύμιση<input maxlength="240" bind:value={c.reminder}/></label>
                <label>Τι να σκεφτεί μετά<textarea maxlength="240" bind:value={c.reflection}></textarea></label>
              </div>
            {/each}
          {:else if draft&&step===3}
            <h3>Καθοδήγηση ανά θέση</h3>
            <p>Βοηθήστε κάθε παίκτη να διαβάσει τη φάση χωρίς να του δώσετε την απάντηση.</p>
            {#each hintKeys as key}
              <label>{hintLabels[key]}<textarea maxlength="240" bind:value={draft.hints[key]}></textarea></label>
            {/each}
          {:else}
            <h3>{s.question}</h3>
            {#each s.choices as c,i}
              <div class="option" class:best={c.correct}>
                <strong>{'ΑΒΓ'[i]} · {c.label}</strong>
                <p>{c.correct?'Σωστή επιλογή · ':''}Σημείο {c.target} · {c.explanation}</p>
                <p>{c.reminder} {c.reflection}</p>
              </div>
            {/each}
            <h3>Οδηγίες</h3>
            {#each hintKeys as key}<p><b>{hintLabels[key]}</b> · {active.hints[key]}</p>{/each}
            <h3>Σημεία στο γήπεδο</h3>
            {#each s.markers as m}<p><b>{m.number} · {m.label}</b> · {m.cue}</p>{/each}
          {/if}
          {#if draft}
            <p>Το πρόχειρο μένει εδώ μέχρι την υποβολή. Αλλαγή καρτέλας ή κλείσιμο της σελίδας θα το διαγράψει.</p>
            <div class="row">
              {#if step>0}<button onclick={()=>move(step-1)}>Προηγούμενο</button>{/if}
              {#if step<4}<button class="primary" onclick={()=>move(step+1)}>Συνέχεια →</button>
              {:else}<button class="primary" onclick={()=>sync('submit')}>Υποβολή για έλεγχο</button>{/if}
            </div>
          {:else if picked&&canWrite&&!past}
            <div class="row">
              {#if picked.can_approve}<button class="primary" onclick={()=>sync('approve')}>Έγκριση φάσης</button>
              {:else if picked.status==='submitted'}<p>Χρειάζεται έγκριση από δεύτερο υπεύθυνο.</p>
              {:else if picked.status==='approved'}<button class="primary" onclick={()=>sync('publish')}>Δημοσίευση εβδομάδας</button>{/if}
              <button onclick={()=>sync('withdraw')}>Απόσυρση</button>
            </div>
          {/if}
        </fieldset>
      </div>
    </div>
  {:else}
    {@const start=week.week_start}
    <div class="row calendar">
      <div class="cluster">
        <button aria-label="Προηγούμενη εβδομάδα" disabled={busy||start<=calendarDay(week.current_week,-364)}
          onclick={()=>sync('read',calendarDay(start,-7))}>←</button>
        <button disabled={busy||start===week.current_week} onclick={()=>sync('read',null)}>Αυτή την εβδομάδα</button>
        <button aria-label="Επόμενη εβδομάδα" disabled={busy||start>=calendarDay(week.current_week,728)}
          onclick={()=>sync('read',calendarDay(start,7))}>→</button>
      </div>
      <button disabled={busy} onclick={()=>sync()}>Ανανέωση</button>
    </div>
    <p>Δευτέρα έως Κυριακή · Ώρα Κύπρου. Από την πρώτη δημοσίευση κάθε θεματικής χρειάζεται νέα φάση για κάθε εβδομάδα.</p>
    {#if canWrite&&!past&&open.length}
      <div class="card create">
        <label>Πρότυπο φάσης<select disabled={busy} bind:value={topic}>{#each open as t}
          <option value={t.topic}>{themes[t.preview.category]} · {t.title}{!t.enabled?' · Ανενεργή':''}</option>
        {/each}</select></label>
        <button class="primary" disabled={busy} onclick={()=>show()}>+ Νέα φάση</button>
      </div>
    {/if}
    {#if missing.length}<p class="error">Χωρίς διαθέσιμη φάση · {templates.filter(t=>missing.includes(t.topic)).map(t=>t.title).join(' · ')}</p>{/if}
    <div class="row"><h3>Πρόγραμμα εβδομάδας</h3><span>Έτοιμες φάσεις · {available}/{entries.length}</span></div>
    <div class="list">
      {#each entries as item (item.version)}
        <button class="tile" disabled={busy} onclick={()=>show(item)}>
          <small>{themes[item.material.scene.category]} · {item.material.scene.position}</small>
          <strong>{item.material.scene.title}</strong>
          <span>{item.material.scene.objective}</span>
          <b class:success={item.available}>{labels[item.status]}{item.status==='published'&&!item.available?' · Σε παύση':''} →</b>
        </button>
      {:else}
        <p>Δεν έχει προγραμματιστεί φάση για αυτή την εβδομάδα. Οι θεματικές που έχουν ενταχθεί στο πρόγραμμα δεν επαναλαμβάνονται αυτόματα.</p>
      {/each}
    </div>
  {/if}
</section>

<style>
  .weeks{min-width:0;overflow-wrap:anywhere;line-height:1.45;color:var(--admin-text);container-type:inline-size}
  h2,h3,p{margin:0}.weeks h2,.weeks h3{font-weight:750;color:var(--admin-text)}.weeks h2{font-size:clamp(1.4rem,3vw,2rem);line-height:1.15;margin-top:6px}h2:focus{outline:none}.weeks h3{font-size:1.15rem}
  small,.success,.current{color:var(--playerx-green)}small{font-size:.8rem;font-weight:700;letter-spacing:.04em}
  p,span,li{color:var(--admin-muted)}p{margin:12px 0}.error{color:#ffe0a6;border-left:3px solid currentColor;padding-left:12px}
  .row,.cluster,.create{display:flex;align-items:center;gap:10px;flex-wrap:wrap}.row{justify-content:space-between}.cluster{gap:5px}
  .calendar,.list,ol,.layout,.create{margin:18px 0}.list,.layout{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,285px),1fr));gap:16px;align-items:start}
  .card,.tile,.option{padding:clamp(14px,2.4cqw,24px);border:1px solid var(--admin-line);border-radius:16px;background:var(--admin-panel,#121714);min-width:0}
  .create{align-items:flex-end;background:linear-gradient(115deg,#18241b,#101512)}
  .create label{flex:1 1 270px;margin:0}.pitch strong{display:block;margin-top:16px}
  fieldset{margin:0;padding:0;border:0;min-width:0}label{display:grid;gap:6px;min-width:0;font-size:.92rem;font-weight:600;margin:12px 0}
  input,textarea,select,button{box-sizing:border-box;font:inherit;color:inherit;min-height:44px;background:var(--admin-soft,#1a201d);
    border:1px solid var(--admin-border,#3c4642);border-radius:10px;padding:10px 12px;max-width:100%}
  input,textarea,select{width:100%;min-width:0;font-weight:400;font-size:1rem;background:#0b100d;color:#fff}
  input[type=range]{accent-color:var(--playerx-green);padding:4px}textarea{resize:vertical}
  button{cursor:pointer;font-size:.94rem;font-weight:600}button:disabled{opacity:.6;cursor:default}
  .primary{background:var(--playerx-green);color:#071205;border-color:transparent}.tile{display:grid;gap:10px;text-align:left;width:100%;min-height:168px}
  .tile strong{font-size:1.2rem}.tile b{margin-top:5px}.option{margin:14px 0;background:#111713}.best{border-color:var(--playerx-edge)}.best .choice{color:var(--playerx-green)}
  button:hover:enabled,:focus-visible{outline:2px solid var(--playerx-green);outline-offset:3px}
  ol{display:flex;gap:6px;list-style:none;padding:0;flex-wrap:wrap}li{padding:8px;font-size:.88rem;border-bottom:2px solid var(--admin-line)}
  .current{border-color:currentColor} .pitch p{margin:9px 0 16px}
  @container(min-width:710px){.pitch{position:sticky;top:14px}.layout{grid-template-columns:1fr 1fr}}
  @container(max-width:450px){.create>*{width:100%}.cluster{width:100%;justify-content:space-between}.cluster button{padding-inline:9px}li{padding:4px;font-size:.8rem}}
</style>
