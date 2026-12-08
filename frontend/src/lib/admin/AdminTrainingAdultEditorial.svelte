<script lang="ts">
  import {getContext,onMount} from 'svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {EDITORIAL,PUBLICATION,hasLessonText,parseLesson,parsePublication,type Lesson,type LessonText,type Publication} from './adult-editorial.ts';

  let {initialInspect=false}:{initialInspect?:boolean}=$props();
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const scope=auth.getState().session;
  const empty=():LessonText=>({title:'',body:'',accessible_text:''});
  let alive=false;
  let request:AbortController|null=null;
  let lesson=$state<Lesson|null>(null), publication=$state<Publication|null>(null);
  let draft=$state<LessonText>(empty());
  let busy=$state(false), review=$state(false), attested=$state(false);
  let editorDisabled=$state(false), publicationUnavailable=$state(false);
  let editorLoading=$state(false), publicationLoading=$state(false);
  let inspectionStarted=$state(false);
  let error=$state(''), status=$state('');
  const changed=$derived(lesson!==null&&(draft.title!==(lesson.title??'')||
    draft.body!==(lesson.body??'')||draft.accessible_text!==(lesson.accessible_text??'')));
  const canPublish=$derived(lesson?.status==='approved'&&!changed&&publication!==null&&publication.status!=='published'&&
    (publication.status==='unpublished'||lesson.revision>publication.revision));
  class RequestError extends Error {
    readonly status:number;
    constructor(status:number){super('Adult editorial request failed');this.status=status;}
  }

  function current(signal:AbortSignal){
    return alive&&!signal.aborted&&document.visibilityState!=='hidden'&&scope!==null&&
      scope===auth.getState().session&&Date.parse(scope.expires_at)>Date.now();
  }
  function clear(){
    lesson=null;publication=null;draft=empty();review=false;attested=false;
    editorDisabled=false;publicationUnavailable=false;
  }
  function putLesson(value:Lesson){
    lesson=value;draft={title:value.title??'',body:value.body??'',accessible_text:value.accessible_text??''};
    review=false;attested=false;
  }
  function changedForm(){review=false;attested=false;status='';}
  async function send(path:string,body:Record<string,unknown>,signal:AbortSignal):Promise<unknown>{
    if(!current(signal))throw new Error();
    const response=await fetch(path,{method:'POST',credentials:'same-origin',cache:'no-store',redirect:'error',signal,
      headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)});
    if(!current(signal))throw new Error();
    if(!response.ok)throw new RequestError(response.status);
    const value:unknown=await response.json();
    if(!current(signal))throw new Error();
    return value;
  }
  function fail(reason:unknown){
    if(reason instanceof RequestError){
      if(reason.status===401){clear();auth.invalidateSession();return;}
      if(reason.status===403){clear();error='Η πρόσβαση δεν επιβεβαιώθηκε.';void auth.bootstrap();return;}
      if(reason.status===409){clear();error='Η έκδοση άλλαξε. Ανανεώστε πριν προσπαθήσετε ξανά.';return;}
      if(reason.status===422){error='Ελέγξτε το απλό κείμενο και τα πεδία της ενέργειας.';return;}
      if(reason.status===503){error='Η ενέργεια δεν επιβεβαιώθηκε ή είναι ανενεργή. Ανανεώστε για έλεγχο.';return;}
    }
    clear();error='Δεν επιβεβαιώθηκε η κατάσταση. Ανανεώστε για ασφαλή έλεγχο.';
  }
  function begin(){
    request?.abort();const next=new AbortController();request=next;
    busy=true;editorLoading=false;publicationLoading=false;status='';error='';return next;
  }
  function done(next:AbortController){if(current(next.signal)&&request===next)busy=false;}
  function load(){
    const next=begin();clear();const signal=next.signal;
    inspectionStarted=true;
    // Publication inspection and emergency withdrawal are not coupled to the
    // editorial host switch or to a slow/unavailable editorial read.
    busy=false;editorLoading=true;publicationLoading=true;
    function rejected(reason:unknown){
      if(reason instanceof RequestError&&[401,403].includes(reason.status)){
        editorLoading=false;publicationLoading=false;next.abort();fail(reason);return true;
      }
      return false;
    }
    void (async()=>{
      try{
        const confirmed=parseLesson(await send(EDITORIAL,{operation:'inspect'},signal));
        if(current(signal)){
          if(confirmed)putLesson(confirmed);else editorDisabled=true;
        }
      }catch(reason){
        if(current(signal)&&!rejected(reason))editorDisabled=true;
      }finally{if(current(signal))editorLoading=false;}
    })();
    void (async()=>{
      try{
        const confirmed=parsePublication(await send(PUBLICATION,{operation:'inspect'},signal));
        if(current(signal)){publication=confirmed;publicationUnavailable=confirmed===null;}
      }catch(reason){
        if(current(signal)&&!rejected(reason))publicationUnavailable=true;
      }finally{if(current(signal))publicationLoading=false;}
    })();
  }
  async function save(){
    const source=lesson;
    if(busy||!source||!changed||!hasLessonText(draft))return;
    const next=begin();
    try{
      const value=await send(EDITORIAL,{operation:'save_draft',expected_revision:source.revision,
        expected_approved:source.status==='approved',...draft},next.signal);
      const confirmed=parseLesson(value);
      if(!confirmed||confirmed.status!=='draft'||confirmed.revision!==source.revision+1)throw new Error();
      putLesson(confirmed);status='Αποθηκεύτηκε νέα έκδοση προχείρου.';
    }catch(reason){if(current(next.signal))fail(reason);}
    finally{done(next);}
  }
  async function approve(){
    const source=lesson;
    if(busy||source?.status!=='draft'||changed||!review||!attested)return;
    const next=begin();
    try{
      const value=await send(EDITORIAL,{operation:'approve',expected_revision:source.revision,expected_digest:source.digest,
        approval_reference:crypto.randomUUID(),attested:true},next.signal);
      const confirmed=parseLesson(value);
      if(!confirmed||confirmed.status!=='approved'||confirmed.revision!==source.revision||confirmed.digest!==source.digest||
        confirmed.title!==source.title||confirmed.body!==source.body||confirmed.accessible_text!==source.accessible_text)throw new Error();
      putLesson(confirmed);status='Η συγκεκριμένη έκδοση εγκρίθηκε. Δεν δημοσιεύτηκε.';
    }catch(reason){if(current(next.signal))fail(reason);}
    finally{done(next);}
  }
  async function decide(operation:'publish'|'withdraw'){
    const pointer=publication;
    const source=operation==='publish'?lesson:pointer;
    if(busy||!pointer||!source||source.revision===null||source.digest===null||
        (operation==='publish'?!canPublish:pointer.status!=='published'))return;
    const question=operation==='publish'?
      `Να δημοσιευτεί ιδιωτικά η εγκεκριμένη έκδοση ${source.revision}; Δεν ενεργοποιεί πρόσβαση μαθητών.`:
      `Να αποσυρθεί η δημοσιευμένη έκδοση ${source.revision};`;
    if(!window.confirm(question))return;
    const next=begin();
    try{
      const value=await send(PUBLICATION,{operation,expected_sequence:pointer.sequence,revision:source.revision,
        digest:source.digest},next.signal);
      const confirmed=parsePublication(value);
      if(!confirmed||confirmed.status!==(operation==='publish'?'published':'withdrawn')||
        confirmed.sequence!==pointer.sequence+1||confirmed.revision!==source.revision||confirmed.digest!==source.digest)throw new Error();
      publication=confirmed;
      status=operation==='publish'?'Η έκδοση δημοσιεύτηκε ιδιωτικά. Δεν ενεργοποιήθηκε πρόσβαση μαθητών.':'Η δημοσιευμένη έκδοση αποσύρθηκε.';
    }catch(reason){if(current(next.signal))fail(reason);}
    finally{done(next);}
  }
  onMount(()=>{
    alive=true;if(initialInspect)load();
    return()=>{alive=false;request?.abort();};
  });
</script>

<section class="adult-editorial" aria-labelledby="adult-editorial-title" lang="el" data-testid="admin-training-adult-editorial">
  <header>
    <h2 id="adult-editorial-title">Εκπαίδευση ενηλίκων 18+</h2>
    <p>Ιδιωτική διαχείριση ενός ελληνικού μαθήματος της Ακαδημίας. Η έγκριση και η δημοσίευση είναι ξεχωριστές. Καμία ενέργεια εδώ δεν ανοίγει πρόσβαση στους μαθητές.</p>
    <button class="adult-action" type="button" disabled={busy} onclick={load}>Ανανέωση εκδόσεων</button>
  </header>
  {#if !inspectionStarted}<p>Επιλέξτε «Ανανέωση εκδόσεων» για ασφαλή φόρτωση.</p>{/if}
  {#if busy||editorLoading||publicationLoading}<p role="status">Γίνεται έλεγχος…</p>{/if}
  {#if status}<p role="status">{status}</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if editorDisabled}<p role="status">Η επεξεργασία δεν είναι διαθέσιμη. Αν υπάρχει δημοσιευμένη έκδοση, μπορείτε ακόμη να την αποσύρετε.</p>{/if}
  {#if publicationUnavailable}<p role="status">Δεν επιβεβαιώθηκε η κατάσταση δημοσίευσης.</p>{/if}
  {#if lesson}
    <section class="adult-card" aria-labelledby="adult-draft-title">
      <h3 id="adult-draft-title">Κείμενο μαθήματος</h3>
      <p data-testid="adult-draft-status">{lesson.status==='empty'?'Δεν υπάρχει πρόχειρο.':`Έκδοση ${lesson.revision} · ${lesson.status==='approved'?'Εγκεκριμένη':'Πρόχειρο'}`}</p>
      <p class="adult-hint">Γράψτε μόνο απλό εκπαιδευτικό κείμενο, χωρίς συνδέσμους ή στοιχεία προσώπων και υγείας.</p>
      <fieldset disabled={busy}>
        <label>Τίτλος<input type="text" maxlength="160" bind:value={draft.title} oninput={changedForm} autocomplete="off"/></label>
        <label>Κείμενο μαθήματος<textarea maxlength="10000" rows="6" bind:value={draft.body} oninput={changedForm}></textarea></label>
        <label>Ισότιμη γραπτή περιγραφή<textarea maxlength="4000" rows="4" bind:value={draft.accessible_text} oninput={changedForm}></textarea></label>
        <button class="adult-action" type="button" disabled={!changed||!hasLessonText(draft)} onclick={save}>Αποθήκευση νέου προχείρου</button>
        {#if lesson.status==='draft'&&!changed&&!review}
          <button class="adult-action" type="button" onclick={()=>{review=true;attested=false;status='';}}>Επιθεώρηση αποθηκευμένης έκδοσης</button>
        {/if}
      </fieldset>
      {#if lesson.status==='draft'&&!changed&&review}
        <section class="adult-card" aria-label="Αποθηκευμένη έκδοση προς έγκριση" data-testid="adult-review-preview">
          <h4>Προς έγκριση · Έκδοση {lesson.revision}</h4>
          <p><strong>{lesson.title}</strong></p>
          <p class="adult-preview">{lesson.body}</p>
          <h5>Ισότιμη γραπτή περιγραφή</h5>
          <p class="adult-preview">{lesson.accessible_text}</p>
          <label class="adult-check"><input type="checkbox" bind:checked={attested} disabled={busy}/> Έλεγξα αυτήν την έκδοση για προπονητική ακρίβεια, προσβασιμότητα και μη κλινικό περιεχόμενο.</label>
          <button class="adult-action" type="button" disabled={!attested||busy} onclick={approve}>Έγκριση αυτής της έκδοσης</button>
        </section>
      {/if}
    </section>
  {/if}
  {#if publication}
    <section class="adult-card" aria-labelledby="adult-publication-title">
      <h3 id="adult-publication-title">Ιδιωτική δημοσίευση</h3>
      <p data-testid="adult-publication-status">{publication.status==='unpublished'?'Δεν υπάρχει δημοσιευμένη έκδοση.':`Έκδοση ${publication.revision} · ${publication.status==='published'?'Δημοσιευμένη ιδιωτικά':'Αποσύρθηκε'}`}</p>
      {#if publication.status==='published'}
        <p>Τα νεότερα πρόχειρα δεν αντικαθιστούν τη δημοσιευμένη έκδοση. Για αντικατάσταση, αποσύρετε πρώτα την τρέχουσα.</p>
        <button class="adult-action" type="button" disabled={busy} onclick={()=>decide('withdraw')}>Απόσυρση δημοσιευμένης έκδοσης</button>
      {:else if canPublish}
        <button class="adult-action" type="button" disabled={busy} onclick={()=>decide('publish')}>Ιδιωτική δημοσίευση εγκεκριμένης έκδοσης</button>
      {/if}
    </section>
  {/if}
</section>

<style>
  .adult-editorial{display:grid;gap:1rem;min-width:0}
  header,.adult-card{display:grid;gap:.65rem;min-width:0}
  .adult-card{border:1px solid currentColor;border-radius:.65rem;padding:1rem}
  h2,h3,h4,h5,p{margin:0;overflow-wrap:anywhere}
  fieldset{display:grid;gap:.75rem;min-width:0;border:0;margin:0;padding:0}
  label:not(.adult-check){display:grid;gap:.3rem;min-width:0}
  input:not([type=checkbox]),textarea{box-sizing:border-box;width:100%;min-width:0;font:inherit}
  textarea{resize:vertical}
  .adult-action{justify-self:start;max-width:100%;min-height:44px;white-space:normal;text-align:start}
  .adult-check{display:flex;align-items:flex-start;gap:.5rem;min-height:44px}
  .adult-check input{flex:none}
  .adult-preview{white-space:pre-wrap}
</style>
