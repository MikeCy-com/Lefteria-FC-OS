<script lang="ts">
  import {onMount} from 'svelte';
  import {classroomLabels,classroomTopics,type PlayerClassroomTopic} from '../mobile/player-classrooms.ts';
  import {TRAINING_BANDS} from '../mobile/training-enrollment.ts';
  type Result=Record<string,unknown>;
  type Review={status:'review';content_id:string;revision_id:string;content_version:number;decision_version:number;
    policy_version:number;age_band:string;locale:string;title:string;body:string;publication_status:string;
    text_review:string;visual_review:string;previous_action:string|null;previous_topic:PlayerClassroomTopic|null;current_approval:boolean};
  let {request}:{request:(body:Result)=>Promise<Result>}=$props();
  const uuid=/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i;
  let expanded=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let content=$state(''),policy=$state<number|undefined>(),band=$state('U10'),locale=$state('el');
  let topic=$state<PlayerClassroomTopic>('general'),reason=$state(''),attested=$state(false);
  let current=$state<Review|null>(null);
  let generation=0;
  const valid=$derived(uuid.test(content.trim())&&content.trim()!=='00000000-0000-0000-0000-000000000000'&&
    typeof policy==='number'&&Number.isSafeInteger(policy)&&policy>0);
  const canDecide=$derived(current!==null&&attested&&reason.trim().length>=8&&reason.trim().length<=250&&!busy);
  const canApprove=$derived(canDecide&&current?.publication_status==='published'&&current.text_review==='passed'&&current.visual_review==='passed');
  const base=()=>({content_id:content.trim(),policy_version:policy,age_band:band,locale});
  function clear(){generation++;current=null;reason='';attested=false;error='';notice='';busy=false;}
  onMount(()=>()=>{generation++;});
  async function load(){
    if(!valid||busy)return;
    clear();const id=++generation;busy=true;
    try{
      const data=await request({operation:'lesson_read',...base()});
      if(id!==generation)return;
      if(data.status!=='review'||typeof data.content_id!=='string'||data.content_id.toLowerCase()!==content.trim().toLowerCase()||
        typeof data.revision_id!=='string'||!uuid.test(data.revision_id)||data.policy_version!==policy||
        data.age_band!==band||data.locale!==locale||typeof data.content_version!=='number'||!Number.isSafeInteger(data.content_version)||data.content_version<1||
        typeof data.decision_version!=='number'||!Number.isSafeInteger(data.decision_version)||data.decision_version<0||
        typeof data.title!=='string'||data.title.length>180||typeof data.body!=='string'||data.body.length>20000||
        typeof data.publication_status!=='string'||typeof data.text_review!=='string'||typeof data.visual_review!=='string'||
        (data.previous_action!==null&&data.previous_action!=='approved'&&data.previous_action!=='withdrawn')||
        (data.previous_topic!==null&&!classroomTopics.includes(data.previous_topic as PlayerClassroomTopic))||
        typeof data.current_approval!=='boolean')throw new Error();
      current=data as unknown as Review;
      topic=current.previous_topic??'general';
    }catch{if(id===generation)error='Δεν επαληθεύτηκε το μάθημα. Ελέγξτε τα στοιχεία και την πολιτική.';}
    finally{if(id===generation)busy=false;}
  }
  async function decide(action:'approve'|'withdraw'){
    if(!current||!canDecide||(action==='approve'&&!canApprove)||
      (action==='withdraw'&&current.previous_action!=='approved'))return;
    if(!window.confirm(action==='approve'?'Έγκριση αυτής της έκδοσης για τη συγκεκριμένη ηλικιακή κατηγορία και γλώσσα;':'Απόσυρση της έγκρισης;'))return;
    const id=++generation;busy=true;error='';notice='';
    const selected=current;
    try{
      const data=await request({operation:'lesson_'+action,...base(),revision_id:selected.revision_id,
        content_version:selected.content_version,decision_version:selected.decision_version,
        topic:action==='withdraw'?selected.previous_topic:topic,reason:reason.trim(),attested:true});
      if(id!==generation)return;
      if(data.status!==(action==='approve'?'approved':'withdrawn')||data.decision_version!==selected.decision_version+1)throw new Error();
      current=null;reason='';attested=false;busy=false;
      await load();
      notice=action==='approve'?'Η έγκριση καταγράφηκε. Δεν δημιουργήθηκε εβδομαδιαία ενότητα.':'Η έγκριση αποσύρθηκε.';
    }catch{if(id===generation){current=null;attested=false;error='Η απόφαση δεν επιβεβαιώθηκε. Φορτώστε ξανά πριν επαναλάβετε.';}}
    finally{if(id===generation)busy=false;}
  }
</script>

<section class="band-panel" data-testid="training-lesson-band-review">
  <h3>Έγκριση μαθημάτων ανά ηλικία</h3>
  <button type="button" aria-expanded={expanded} disabled={busy} onclick={()=>{expanded=!expanded;if(!expanded)clear();}}>{expanded?'Απόκρυψη':'Διαχείριση εγκρίσεων'}</button>
  {#if expanded}
    <p>Ελέγξτε το ακριβές δημοσιευμένο μάθημα και τη γλώσσα του. Η γενική δημοσίευση δεν εγκρίνει αυτόματα ηλικιακή κατηγορία.</p>
    <fieldset disabled={busy}>
      <legend>Επιλογή μαθησιακού υλικού</legend>
      <label>Κωδικός μαθήματος (UUID)<input bind:value={content} oninput={clear} maxlength="36" autocomplete="off"/></label>
      <label>Έκδοση ηλικιακής πολιτικής<input type="number" min="1" step="1" bind:value={policy} oninput={clear}/></label>
      <label>Κατηγορία<select bind:value={band} onchange={clear}>{#each TRAINING_BANDS as item}<option value={item}>{item}</option>{/each}</select></label>
      <label>Γλώσσα<select bind:value={locale} onchange={clear}><option value="el">Ελληνικά</option><option value="en">English</option></select></label>
      <button type="button" disabled={!valid||busy} onclick={()=>void load()}>Φόρτωση ακριβούς έκδοσης</button>
    </fieldset>
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if current}
      <h4>{current.title}</h4>
      <p>Έκδοση περιεχομένου #{current.content_version} · {current.revision_id}</p>
      <p>{current.current_approval?'Ενεργή έγκριση':current.previous_action==='approved'?'Απαιτείται νέα επαλήθευση':'Χωρίς ενεργή έγκριση'}</p>
      <div class="lesson-body" tabindex="0">{current.body}</div>
      <fieldset disabled={busy}>
        <legend>Απόφαση για {band} · {locale}</legend>
        <label>Θεματική<select bind:value={topic} onchange={()=>attested=false}>{#each classroomTopics as item}<option value={item}>{classroomLabels[item].name}</option>{/each}</select></label>
        <label>Αιτιολόγηση<textarea bind:value={reason} oninput={()=>attested=false} maxlength="250" rows="3"></textarea></label>
        <label class="attest"><input type="checkbox" bind:checked={attested}/> Επιβεβαιώνω την καταλληλότητα και τη γλώσσα της ακριβούς έκδοσης, ή την απόσυρση της προηγούμενης έγκρισης.</label>
        <button type="button" disabled={!canApprove} onclick={()=>void decide('approve')}>Έγκριση ηλικιακής κατηγορίας</button>
        {#if current.previous_action==='approved'}<button type="button" disabled={!canDecide} onclick={()=>void decide('withdraw')}>Απόσυρση έγκρισης</button>{/if}
      </fieldset>
    {/if}
  {/if}
</section>
<style>
  .band-panel{border:1px solid var(--admin-border,var(--admin-line));padding:12px;margin-block:12px;min-width:0}
  h3{margin:0 0 10px;font-size:16px}p{overflow-wrap:anywhere;line-height:1.5;font-size:14px}
  fieldset{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:10px;border:0;padding:12px 0;margin:0;min-width:0}
  label{display:grid;gap:5px;min-width:0;font-size:14px}legend{font-weight:700}
  input,select,button,textarea{box-sizing:border-box;min-width:0;min-height:44px;font:inherit;padding:8px;border:1px solid var(--admin-border);background:var(--admin-surface,var(--admin-surface));color:inherit}
  button{font-weight:700;cursor:pointer}button:disabled{opacity:.5;cursor:default}
  .attest{grid-column:1/-1;display:flex;align-items:center;gap:8px}.attest input{width:20px;flex-shrink:0}
  .lesson-body{max-height:300px;overflow:auto;white-space:pre-wrap;overflow-wrap:anywhere;border:1px solid var(--admin-border);padding:12px}
</style>
