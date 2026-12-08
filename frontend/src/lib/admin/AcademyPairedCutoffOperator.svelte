<script lang="ts">
  import {getContext,onMount} from 'svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {hasAdminPermission} from './permissions.ts';
  import {ACADEMY_PAIRED_CUTOFF,ADULT_LEARNER_RELEASE,MAX_SEQUENCE,OperatorRequestError,
    isDecisionReference,isRecordedCutoff,parseAdultRelease,parsePreparation,postOperator,sameEdition,
    type AdultRelease,type Preparation} from './paired-cutoff-operator.ts';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const scope=auth.getState().session;
  let active=$state(false);
  let release=$state<AdultRelease|null>(null), preparation=$state<Preparation|null>(null);
  let releaseBusy=$state(false), pairedBusy=$state(false);
  let releaseStatus=$state(''), pairedStatus=$state(''), releaseError=$state(''), pairedError=$state('');
  let enableRef=$state(''), prepRef=$state(''), priorAdultRef=$state(''), cutoffRef=$state('');
  let adultAttested=$state(false), prepAttested=$state(false), cutoffAttested=$state(false);
  const requests:{adult:AbortController|null;paired:AbortController|null}={adult:null,paired:null};
  type Lane=keyof typeof requests;
  const prepLabels:Record<Preparation['status'],string>={
    unavailable:'Δεν βρέθηκε διαθέσιμη ρύθμιση παράδοσης.',
    mixed:'Οι δύο δικλίδες είναι σε διαφορετική κατάσταση. Δεν επιτρέπεται αυτόματη διόρθωση.',
    inconsistent:'Η προετοιμασία δεν συμφωνεί με την τρέχουσα έγκριση παράδοσης.',
    unprepared:'Δεν έχει καταγραφεί προετοιμασία.',prepared:'Έχει καταγραφεί προετοιμασία για την τρέχουσα έγκριση.'
  };
  const exactAdultEnabled=$derived(release!==null&&release.sequence>0&&release.sequence<MAX_SEQUENCE&&
    release.publication?.state==='published'&&release.release?.enabled===true&&sameEdition(release.publication,release.release));
  const canCutover=$derived(preparation?.status==='prepared'&&!preparation.youth_cutoff_enabled&&exactAdultEnabled);

  function hasCurrentScope() {
    const current=auth.getState();
    return scope!==null&&current.status==='authenticated'&&current.session===scope&&
      scope.user.role==='super_admin'&&hasAdminPermission(scope.user.permissions,'academy:write')&&
      scope.user.organizations.some(org=>org.id==='lefteria_fc_academy')&&Date.parse(scope.expires_at)>Date.now();
  }
  function current(lane:Lane,request:AbortController) {
    return active&&requests[lane]===request&&!request.signal.aborted&&
      document.visibilityState!=='hidden'&&hasCurrentScope();
  }
  function clearInputs(){
    enableRef='';prepRef='';priorAdultRef='';cutoffRef='';
    adultAttested=false;prepAttested=false;cutoffAttested=false;
  }
  function clearLane(lane:Lane) {
    if(lane==='adult'){release=null;releaseStatus='';releaseError='';}
    else{preparation=null;pairedStatus='';pairedError='';}
  }
  function clearAll() {
    for(const lane of ['adult','paired'] as const){requests[lane]?.abort();requests[lane]=null;clearLane(lane);}
    releaseBusy=false;pairedBusy=false;clearInputs();
  }
  onMount(()=>{
    active=hasCurrentScope();
    let expiry:ReturnType<typeof setTimeout>;
    function scheduleExpiry(){
      if(!scope)return;
      const delay=Date.parse(scope.expires_at)-Date.now();
      if(delay<=0){active=false;clearAll();auth.expireIfNeeded();return;}
      expiry=setTimeout(scheduleExpiry,Math.min(delay,2147483647));
    }
    const unsubscribe=auth.subscribe(()=>{if(!hasCurrentScope()){active=false;clearAll();}});
    scheduleExpiry();
    return()=>{clearTimeout(expiry);unsubscribe();active=false;clearAll();};
  });

  function begin(lane:Lane) {
    if(!active||document.visibilityState==='hidden'||!hasCurrentScope()||requests[lane])return null;
    const request=new AbortController();requests[lane]=request;
    clearLane(lane);clearInputs();
    if(lane==='adult'){releaseBusy=true;pairedStatus='';}
    else pairedBusy=true;
    return request;
  }
  function finish(lane:Lane,request:AbortController){
    if(requests[lane]!==request)return;
    requests[lane]=null;
    if(lane==='adult')releaseBusy=false;else pairedBusy=false;
  }
  function fail(lane:Lane,request:AbortController,reason:unknown) {
    if(!current(lane,request))return;
    clearLane(lane);clearInputs();
    const status=reason instanceof OperatorRequestError?reason.status:0;
    if(status===401){active=false;clearAll();auth.invalidateSession();return;}
    if(status===403){
      clearAll();
      releaseError='Η πρόσβαση δεν επιβεβαιώθηκε.';
      void auth.bootstrap();
      return;
    }
    const text=status===409?'Η κατάσταση άλλαξε. Ελέγξτε την ξανά πριν επαναλάβετε την ενέργεια.':
      status===422?'Τα στοιχεία της ενέργειας δεν έγιναν δεκτά. Ελέγξτε ξανά την κατάσταση.':
        'Η κατάσταση δεν επιβεβαιώθηκε. Ο έλεγχος μπορεί να είναι ανενεργός ή προσωρινά μη διαθέσιμος.';
    if(lane==='adult'){releaseError=text;pairedStatus='';}else pairedError=text;
  }
  async function adultAction(operation:'inspect'|'enable'|'disable') {
    const source=release;
    let payload:Record<string,unknown>={operation};
    let target:NonNullable<AdultRelease['publication']|AdultRelease['release']>|null=null;
    if(operation!=='inspect'){
      if(!source||source.sequence>=MAX_SEQUENCE)return;
      if(operation==='enable'){
        if(source.publication?.state!=='published'||source.release?.enabled||!adultAttested||!isDecisionReference(enableRef))return;
        target=source.publication;
      }else{
        if(source.release?.enabled!==true||
          !window.confirm('Να ανασταλεί η πρόσβαση ενηλίκων σε αυτή την έκδοση; Ο αποκλεισμός νέας παιδικής ύλης δεν αλλάζει.'))return;
        target=source.release;
      }
      payload={operation,expected_sequence:source.sequence,publication_sequence:target.sequence,revision:target.revision,digest:target.digest,
        ...(operation==='enable'?{approval_reference:enableRef,attested:true}:{})};
    }

    const request=begin('adult');if(!request)return;
    try{
      const answer=parseAdultRelease(await postOperator(ADULT_LEARNER_RELEASE,payload,request.signal));
      if(!current('adult',request))return;
      if(!answer||operation!=='inspect'&&(!source||!target||answer.sequence!==source.sequence+1||
        !answer.release||answer.release.enabled!==(operation==='enable')||!sameEdition(answer.release,target)||
        (operation==='enable'&&(answer.publication?.state!=='published'||!sameEdition(answer.publication,target)))))throw new Error();
      release=answer;
      if(operation==='enable')releaseStatus='Καταγράφηκε η ξεχωριστή έγκριση πρόσβασης 18+. Δεν επιβεβαιώνει ότι η πρόσβαση λειτουργεί στην εφαρμογή.';
      if(operation==='disable')releaseStatus='Η έγκριση πρόσβασης 18+ αναστάλθηκε. Η ρύθμιση της παιδικής ύλης δεν άλλαξε.';
    }catch(error){fail('adult',request,error);}finally{finish('adult',request);}
  }
  async function pairedAction(operation:'inspect'|'prepare'|'activate') {
    let payload:Record<string,unknown>={operation};
    if(operation==='prepare'){
      if(preparation?.status!=='unprepared'||preparation.youth_cutoff_enabled||!prepAttested||!isDecisionReference(prepRef))return;
      payload={operation,approval_reference:prepRef,attested:true};
    }
    if(operation==='activate'){
      const source=release;
      if(!canCutover||source?.publication?.state!=='published'||!cutoffAttested||
        !isDecisionReference(priorAdultRef)||!isDecisionReference(cutoffRef)||priorAdultRef===cutoffRef)return;
      if(!window.confirm('Να αποκλειστεί η νέα παιδική ύλη στα 18; Η αναστολή της διαδρομής 18+ δεν επαναφέρει την παιδική ύλη.'))return;
      payload={operation,publication_sequence:source.publication.sequence,revision:source.publication.revision,digest:source.publication.digest,
        learner_release_sequence:source.sequence,learner_release_approval_reference:priorAdultRef,cutoff_decision_reference:cutoffRef,attested:true};
    }
    const request=begin('paired');if(!request)return;
    try{
      const value=await postOperator(ACADEMY_PAIRED_CUTOFF,payload,request.signal);
      if(!current('paired',request))return;
      if(operation==='activate'){
        if(!isRecordedCutoff(value))throw new Error();
        pairedStatus='Η μετάβαση καταγράφηκε στη βάση. Αυτό δεν επιβεβαιώνει πρόσβαση στην εφαρμογή.';
        return;
      }
      const answer=parsePreparation(value);
      if(!answer||operation==='prepare'&&(answer.status!=='prepared'||answer.youth_cutoff_enabled))throw new Error();
      preparation=answer;
      if(operation==='prepare')pairedStatus='Η προετοιμασία καταγράφηκε. Η μετάβαση δεν ενεργοποιήθηκε.';
    }catch(error){fail('paired',request,error);}finally{finish('paired',request);}
  }
</script>

{#if active}
<section class="age-operator" aria-labelledby="academy-age-operator-title" data-testid="academy-paired-cutoff-operator">
  <header>
    <h2 id="academy-age-operator-title">Διαχείριση μετάβασης στα 18</h2>
    <p>Μόνο για την Ακαδημία. Καταγράφει αποφάσεις στη βάση. Δεν επιβεβαιώνει πρόσβαση μαθητή ή σύνδεση με το περιβάλλον παραγωγής.</p>
    <p>Εισαγάγετε το UUID της τεκμηριωμένης απόφασης, με πεζά γράμματα και παύλες. Οι αναφορές δεν δημιουργούνται αυτόματα.</p>
  </header>
  <div class="operator-grid">
    <section class="operator-lane" aria-labelledby="academy-age-adult-release-title">
      <h3 id="academy-age-adult-release-title">Πρόσβαση 18+</h3>
      <p>Η ιδιωτική δημοσίευση του μαθήματος δεν εγκρίνει από μόνη της την πρόσβαση μαθητών.</p>
      <button type="button" disabled={releaseBusy} onclick={()=>void adultAction('inspect')}>Έλεγχος πρόσβασης 18+</button>
      {#if releaseBusy}<p role="status">Αναμονή επιβεβαίωσης πρόσβασης 18+…</p>{/if}
      {#if releaseError}<p role="alert">{releaseError}</p>{/if}
      {#if releaseStatus}<p role="status">{releaseStatus}</p>{/if}
      {#if release}
        <dl data-testid="academy-adult-release-state">
          <dt>Τελευταία ενέργεια πρόσβασης</dt><dd>{release.sequence}</dd>
          {#if release.publication}
            <dt>Ιδιωτική δημοσίευση</dt>
            <dd>{release.publication.state==='published'?'Δημοσιευμένη':'Αποσυρμένη'} · {release.publication.sequence}</dd>
            <dt>Έκδοση μαθήματος</dt><dd>{release.publication.revision}</dd>
            <dt>Αποτύπωμα έκδοσης</dt><dd><code>{release.publication.digest}</code></dd>
          {:else}<dt>Ιδιωτική δημοσίευση</dt><dd>Δεν υπάρχει.</dd>{/if}
          <dt>Έγκριση πρόσβασης</dt><dd>{release.release?.enabled?'Καταγεγραμμένη':release.release?'Σε αναστολή':'Δεν υπάρχει.'}</dd>
          {#if release.release?.enabled}
            <dt>Έκδοση με καταγεγραμμένη πρόσβαση</dt><dd>{release.release.revision} · δημοσίευση {release.release.sequence}</dd>
          {/if}
        </dl>
        {#if release.sequence===MAX_SEQUENCE}
          <p>Δεν είναι διαθέσιμη νέα ενέργεια πρόσβασης για αυτή την ακολουθία.</p>
        {:else if release.release?.enabled}
          <button type="button" onclick={()=>void adultAction('disable')}>Αναστολή πρόσβασης 18+</button>
          <p>Η αναστολή δεν επαναφέρει την παιδική ύλη.</p>
        {:else if release.publication?.state==='published'}
          <fieldset>
            <legend>Ξεχωριστή έγκριση μαθητών 18+</legend>
            <label>Αναφορά έγκρισης πρόσβασης 18+
              <input bind:value={enableRef} oninput={()=>adultAttested=false} maxlength="36" autocomplete="off" autocapitalize="off" spellcheck="false">
            </label>
            <label class="attest"><input type="checkbox" bind:checked={adultAttested}> Επιβεβαιώνω τη χωριστή, τεκμηριωμένη έγκριση πρόσβασης στην ακριβή ιδιωτική έκδοση.</label>
            <button type="button" disabled={!adultAttested||!isDecisionReference(enableRef)} onclick={()=>void adultAction('enable')}>Καταγραφή έγκρισης πρόσβασης 18+</button>
          </fieldset>
        {/if}
      {/if}
    </section>
    <section class="operator-lane" aria-labelledby="academy-age-paired-title">
      <h3 id="academy-age-paired-title">Προετοιμασία και μετάβαση</h3>
      <p>Παίκτης που γίνεται 18 μπορεί να ολοκληρώσει μόνο το ακριβές μάθημα που άρχισε ρητά πριν τα 18.</p>
      <button type="button" disabled={pairedBusy} onclick={()=>void pairedAction('inspect')}>Έλεγχος προετοιμασίας και μετάβασης</button>
      {#if pairedBusy}<p role="status">Αναμονή επιβεβαίωσης μετάβασης…</p>{/if}
      {#if pairedError}<p role="alert">{pairedError}</p>{/if}
      {#if pairedStatus}<p role="status">{pairedStatus}</p>{/if}
      {#if preparation}
        <div data-testid="academy-paired-cutoff-state">
          <p>{prepLabels[preparation.status]}</p>
          <dl>
            <dt>Ρητή έναρξη μαθήματος</dt><dd>{preparation.lesson_start_enabled?'Ενεργή στη βάση':'Ανενεργή στη βάση'}</dd>
            <dt>Ολοκλήρωση ακριβούς μαθήματος</dt><dd>{preparation.continuation_finish_enabled?'Ενεργή στη βάση':'Ανενεργή στη βάση'}</dd>
            <dt>Αποκλεισμός νέας παιδικής ύλης στα 18</dt><dd>{preparation.youth_cutoff_enabled?'Ενεργός στη βάση':'Ανενεργός στη βάση'}</dd>
          </dl>
        </div>
        {#if preparation.status==='unprepared'&&!preparation.youth_cutoff_enabled}
          <fieldset>
            <legend>Έγκριση προετοιμασίας</legend>
            <label>Αναφορά έγκρισης προετοιμασίας
              <input bind:value={prepRef} oninput={()=>prepAttested=false} maxlength="36" autocomplete="off" autocapitalize="off" spellcheck="false">
            </label>
            <label class="attest"><input type="checkbox" bind:checked={prepAttested}> Επιβεβαιώνω την ξεχωριστή έγκριση για τη ρητή έναρξη και την ολοκλήρωση του ακριβούς μαθήματος.</label>
            <button type="button" disabled={!prepAttested||!isDecisionReference(prepRef)} onclick={()=>void pairedAction('prepare')}>Καταγραφή προετοιμασίας</button>
          </fieldset>
        {/if}
        {#if canCutover&&release?.publication}
          <fieldset>
            <legend>Απόφαση μετάβασης στα 18</legend>
            <p>Έκδοση {release.publication.revision} · δημοσίευση {release.publication.sequence} · ενέργεια πρόσβασης {release.sequence}.</p>
            <label>Ήδη καταγεγραμμένη αναφορά έγκρισης 18+
              <input bind:value={priorAdultRef} oninput={()=>cutoffAttested=false} maxlength="36" autocomplete="off" autocapitalize="off" spellcheck="false">
            </label>
            <label>Νέα αναφορά απόφασης μετάβασης
              <input bind:value={cutoffRef} oninput={()=>cutoffAttested=false} maxlength="36" autocomplete="off" autocapitalize="off" spellcheck="false">
            </label>
            <label class="attest"><input type="checkbox" bind:checked={cutoffAttested}> Επιβεβαιώνω τη χωριστή απόφαση μετάβασης, την ακριβή καταγεγραμμένη έκδοση 18+ και ότι ολοκληρώθηκαν οι έλεγχοι πριν την ενεργοποίηση.</label>
            <button type="button" disabled={!cutoffAttested||!isDecisionReference(priorAdultRef)||!isDecisionReference(cutoffRef)||priorAdultRef===cutoffRef} onclick={()=>void pairedAction('activate')}>Καταγραφή μετάβασης στα 18</button>
          </fieldset>
        {:else if preparation.status==='prepared'&&!preparation.youth_cutoff_enabled}
          <p>Για τη μετάβαση χρειάζεται επιβεβαιωμένη έγκριση πρόσβασης 18+ στην τρέχουσα δημοσιευμένη έκδοση.</p>
        {/if}
      {/if}
    </section>
  </div>
</section>
{/if}

<style>
  .age-operator{display:grid;gap:1rem;margin-block:1.25rem;padding:clamp(.65rem,2vw,1.1rem);border:1px solid currentColor;border-radius:.65rem}
  .age-operator header,.operator-lane{display:grid;align-content:start;gap:.65rem;min-width:0}
  .age-operator :is(h2,h3,p,dl){margin:0}
  .operator-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,21rem),1fr));gap:1rem}
  .operator-lane{border:1px solid color-mix(in srgb,currentColor 40%,transparent);padding:.75rem;border-radius:.5rem}
  .operator-lane :is(button,input){max-width:100%}
  button{justify-self:start;white-space:normal;text-align:start}
  dl{display:grid;grid-template-columns:auto minmax(0,1fr);gap:.25rem .55rem;line-height:1.35}
  dd{margin:0;overflow-wrap:anywhere}
  fieldset{display:grid;gap:.65rem;min-inline-size:0;margin:0;padding:.65rem;border:1px solid color-mix(in srgb,currentColor 40%,transparent);border-radius:.5rem}
  legend{font-weight:700;max-width:100%}
  label:not(.attest){display:grid;gap:.25rem;min-width:0}
  .attest{display:grid;grid-template-columns:max-content minmax(0,1fr);align-items:start;gap:.4rem}
  .attest input{margin:.25rem 0 0}
</style>
