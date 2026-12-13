<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {matchesPractice,samePractice,type OptionalPassingPractice} from '../football-iq-recommendation.ts';
  import {matchesMaterial,sameMaterial,passingMaterialPreview,availabilityPreview,matchesMaterialPreview,acknowledgmentTarget,acknowledgedFor,type OptionalPassingMaterial,type PassingMaterialPreview} from '../football-iq-material.ts';
  let {controller,assignmentId,unitVersionId,onPractice,dismissedPractice,onDismiss,onClearDismissal,scopeCurrent}:{
    controller:MobileAuthController;assignmentId:string;unitVersionId:string;onPractice:(r:OptionalPassingPractice)=>void;
    dismissedPractice:OptionalPassingPractice|null;
    onDismiss:(r:OptionalPassingPractice)=>boolean;
    onClearDismissal:(r:OptionalPassingPractice)=>boolean;
    scopeCurrent:(assignment:string,version:string)=>boolean;
  }=$props();
  let practice=$state<OptionalPassingPractice|null>(null),busy=$state(false),notice=$state(false);
  let article=$state<OptionalPassingMaterial|null>(null),readingNotice=$state(false);
  let preview=$state<PassingMaterialPreview|null>(null);
  let acknowledged=$state<boolean|null>(null),ackError=$state(false);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['passingGameSession']>=null;
  function hidden():boolean{return document.visibilityState==='hidden';}
  function clear(){epoch++;practice=null;article=null;preview=null;acknowledged=null;ackError=false;readingNotice=false;busy=false;notice=false;}
  let hideButton=$state<HTMLButtonElement>(),showButton=$state<HTMLButtonElement>();
  let readingTitle=$state<HTMLHeadingElement>(),openButton=$state<HTMLButtonElement>();
  async function closeReading(){
    article=null;readingNotice=false;
    const id=epoch;
    await tick();
    if(alive&&id===epoch&&!hidden()&&currentScope()&&session?.isCurrent())openButton?.focus();
  }
  const currentScope=()=>scopeCurrent(assignmentId,unitVersionId);
  async function dismiss(){
    const snapshot=practice;
    if(!snapshot||!alive||hidden()||!currentScope()||!session?.isCurrent()||!onDismiss(snapshot))return;
    clear();const id=epoch;
    await tick();
    if(alive&&id===epoch&&!hidden()&&currentScope()&&session?.isCurrent())showButton?.focus();
  }
  async function check(open=false,read=false,reveal=false){
    const previous=practice,previousArticle=article,previousPreview=preview,capability=session;
    const marker=dismissedPractice;
    if(!alive||hidden()||!currentScope()||!capability?.isCurrent())return;
    if((open||read)&&(marker||!previous))return;
    if(reveal&&(!marker||busy))return;
    clear();const id=epoch;busy=true;
    try{
      const data=await capability.recommendation();
      if(!alive||id!==epoch||hidden()||!currentScope()||!capability.isCurrent())return;
      if(!matchesPractice(data,assignmentId,unitVersionId)){notice=reveal||open||read||!!previousArticle;return;}
      if(marker){
        if(samePractice(marker,data)&&!reveal)return;
        if(!onClearDismissal(marker))return;
      }
      // Only a freshly verified recommendation for the current unit may
      // trigger an internal demand check. The server chooses the cohort;
      // no learner identifier, score, topic or other payload is sent.
      void capability.signalCohortDemand();
      if(open&&previous){
        if(!samePractice(previous,data)){practice=data;notice=true;return;}
        onPractice(data);return;
      }
      practice=data;
      if(reveal){
        await tick();
        if(!alive||id!==epoch||hidden()||!currentScope()||!capability.isCurrent())return;
        hideButton?.focus();
      }
      // A private in-app availability notice never transfers article text.
      // Retrieve the full article only on explicit open or open-reader recheck.
      if(!read&&!previousArticle){
        const availability=await capability.materialAvailability();
        if(!alive||id!==epoch||hidden()||!currentScope()||!capability.isCurrent())return;
        preview=availabilityPreview(availability,data);
        if(preview)await loadAcknowledgment(data,preview.revision_id,id,capability);
        return;
      }
      const material=await capability.material();
      if(!alive||id!==epoch||hidden()||!currentScope()||!capability.isCurrent())return;
      preview=passingMaterialPreview(material,data);
      if(read||previousArticle){
        if(!previous||!samePractice(previous,data)||!matchesMaterial(material,data)||
          (previousArticle&&!sameMaterial(previousArticle,material))||
          (read&&!previousArticle&&previousPreview&&!matchesMaterialPreview(previousPreview,material))){
          readingNotice=true;return;
        }
        article=material;
        if(read){
          await tick();
          if(!alive||id!==epoch||hidden()||!currentScope()||!capability.isCurrent())return;
          if(document.activeElement===document.body)readingTitle?.focus();
        }
        await loadAcknowledgment(data,material.revision_id,id,capability);
      }
    }catch{if(alive&&id===epoch&&!hidden()&&currentScope()&&capability.isCurrent()){notice=open||reveal;readingNotice=read||!!previousArticle;}}
    finally{if(alive&&id===epoch)busy=false;}
  }
  async function loadAcknowledgment(p:OptionalPassingPractice,revisionId:string,id:number,
    capability:NonNullable<typeof session>){
    try{
      const data=await capability.materialAcknowledgment();
      if(!alive||id!==epoch||hidden()||!currentScope()||!capability.isCurrent())return;
      acknowledged=acknowledgedFor(data,acknowledgmentTarget(p,revisionId));
    }catch{if(alive&&id===epoch&&!hidden()&&currentScope()&&capability.isCurrent())acknowledged=null;}
  }
  async function acknowledge(){
    const capability=session,current=article,p=practice;
    if(!alive||hidden()||!currentScope()||dismissedPractice||busy||acknowledged!==false||!current||!p||!capability?.isCurrent())return;
    const target=acknowledgmentTarget(p,current.revision_id),id=++epoch;
    busy=true;ackError=false;
    try{
      const result=await capability.materialAcknowledgment(target);
      if(!alive||id!==epoch||hidden()||!currentScope()||!capability.isCurrent())return;
      if(acknowledgedFor(result,target)===true){acknowledged=true;return;}
      article=null;preview=null;acknowledged=null;readingNotice=true;ackError=true;
    }catch{
      if(alive&&id===epoch&&!hidden()&&currentScope()&&capability.isCurrent()){
        article=null;preview=null;acknowledged=null;readingNotice=true;ackError=true;
      }
    }finally{if(alive&&id===epoch)busy=false;}
  }
  function focus(){if(!busy&&!hidden())void check();}
  function visibility(){if(hidden())clear();else void check();}
  onMount(()=>{
    alive=true;session=controller.passingGameSession();void check();
    const unsubscribe=controller.subscribe(()=>{if(alive&&session&&!session.isCurrent())clear();});
    window.addEventListener('focus',focus);document.addEventListener('visibilitychange',visibility);
    const interval=window.setInterval(focus,30000);
    return()=>{alive=false;clear();session=null;unsubscribe();window.removeEventListener('focus',focus);
      document.removeEventListener('visibilitychange',visibility);window.clearInterval(interval);};
  });
</script>
{#if practice||notice||dismissedPractice}
  <section class="recommendation" data-testid="football-iq-recommendation" aria-busy={busy}>
    {#if dismissedPractice}
      <p role="status">Η πρόταση έχει αποκρυφτεί για τώρα.</p>
      <button bind:this={showButton} type="button" class="quiet" aria-disabled={busy}
        data-testid="football-iq-recommendation-show" onclick={()=>void check(false,false,true)}>Εμφάνιση πρότασης</button>
    {:else if practice}
      <div class="practice">
      <p class="kicker">FOOTBALL IQ · ΠΡΟΣΩΠΙΚΗ ΕΞΑΣΚΗΣΗ</p>
      <h3>{practice.focus==='passing_decisions'?'Δοκίμασε διαφορετικές επιλογές πάσας':'Εξασκήσου στην αποφυγή ανακοπών'}</h3>
      <p>{practice.focus==='passing_decisions'?'Σήκωσε το βλέμμα, δες τις ελεύθερες γραμμές πάσας και επίλεξε πότε θα πασάρεις.':'Δες πώς κινούνται οι αντίπαλοι και αναζήτησε χώρο πριν την πάσα.'}</p>
      <p class="note">Προαιρετική εξάσκηση με βάση τις πρόσφατες προσπάθειες στο παιχνίδι. Δεν αλλάζει τη βαθμολογία ή τη σειρά μαθημάτων σου.</p>
      <button type="button" disabled={busy} data-testid="football-iq-recommended-start" onclick={()=>void check(true)}>Άνοιγμα προτεινόμενης άσκησης</button>
      <button bind:this={hideButton} type="button" class="quiet" data-testid="football-iq-recommendation-hide"
        onclick={()=>void dismiss()}>Απόκρυψη για τώρα</button>
      </div>
      {#if article}
        <article class="reading" data-testid="football-iq-material">
          <p class="kicker">ΠΡΟΑΙΡΕΤΙΚΟ ΕΚΠΑΙΔΕΥΤΙΚΟ ΥΛΙΚΟ</p>
          <h3 bind:this={readingTitle} tabindex="-1">{article.title}</h3>
          <p class="article-body">{article.body}</p>
          {#if acknowledged===true}
            <p role="status" data-testid="football-iq-material-acknowledged">✓ Καταχωρίστηκε η ανάγνωσή σου</p>
          {:else if acknowledged===false}
            <button type="button" disabled={busy} data-testid="football-iq-material-acknowledge" onclick={()=>void acknowledge()}>Το διάβασα</button>
            <p class="note">Η επιβεβαίωση είναι προαιρετική και δεν επηρεάζει τη βαθμολογία σου.</p>
          {/if}
          <button type="button" disabled={busy} data-testid="football-iq-material-refresh" onclick={()=>void check(false,true)}>Έλεγχος διαθεσιμότητας</button>
          <button type="button" disabled={busy} onclick={()=>void closeReading()}>Κλείσιμο ανάγνωσης</button>
        </article>
      {:else if preview}
        <div class="reading" data-testid="football-iq-material-available">
          <p class="kicker" role="status" data-testid="football-iq-material-notice">ΔΙΑΘΕΣΙΜΟ ΕΚΠΑΙΔΕΥΤΙΚΟ ΥΛΙΚΟ</p>
          <h3>{preview.title}</h3>
          {#if acknowledged!==null}<p data-testid="football-iq-material-reading-state">{acknowledged?'✓ Επιβεβαιωμένη ανάγνωση':'Προς ανάγνωση'}</p>{/if}
          <button bind:this={openButton} type="button" disabled={busy} data-testid="football-iq-material-open" onclick={()=>void check(false,true)}>Διάβασε σχετικό υλικό</button>
        </div>
      {:else}
        <button bind:this={openButton} type="button" disabled={busy} data-testid="football-iq-material-open" onclick={()=>void check(false,true)}>Έλεγχος σχετικού υλικού</button>
      {/if}
    {/if}
    {#if ackError}<p role="status" data-testid="football-iq-material-ack-error">Δεν επιβεβαιώθηκε η καταχώριση. Έλεγξε ξανά το υλικό.</p>{/if}
    {#if readingNotice}<p role="status" data-testid="football-iq-material-unavailable">Το σχετικό υλικό δεν είναι διαθέσιμο ή άλλαξε. Μπορείς να συνεχίσεις την εξάσκηση.</p>{/if}
    {#if notice}<p role="status" data-testid="football-iq-recommendation-unavailable">
      {dismissedPractice?'Δεν μπορέσαμε να εμφανίσουμε την πρόταση. Δοκίμασε ξανά ή συνέχισε το μάθημά σου.':'Η πρόταση άλλαξε ή δεν είναι διαθέσιμη. Μπορείς να συνεχίσεις το μάθημά σου.'}
    </p>{/if}
  </section>
{/if}
<style>
  .recommendation{padding:14px;border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);margin:12px 0;min-width:0;background:var(--lf-bg);overflow-wrap:anywhere;display:grid;gap:12px}
  .practice,.reading{min-width:0}
  .kicker{color:var(--lf-accent);font:700 13px/1.3 var(--lf-heading);letter-spacing:.05em;margin:0}
  h3{margin:8px 0;font:700 21px/1.2 var(--lf-heading)}
  p{font-size:15px;line-height:1.45;margin:8px 0}
  .note{font-size:14px;color:var(--lf-muted)}
  .reading{border-left:2px solid var(--lf-brand-edge);padding:12px;background:var(--lf-surface)}
  .article-body{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.65;max-width:65ch}
  h3,button{scroll-margin-block:96px}
  button{font:700 16px/1.2 var(--lf-heading);min-height:44px;min-width:44px;max-width:100%;padding:8px;border:1px solid var(--lf-brand-edge);background:var(--lf-elevated);color:inherit;cursor:pointer;touch-action:manipulation}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  h3:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  button{margin-top:6px;padding:10px 12px}
  button+button{margin-inline-end:4px}
  [data-testid=football-iq-recommended-start],[data-testid=football-iq-material-acknowledge]{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  button.quiet{background:transparent;border-color:transparent;text-decoration:underline;text-underline-offset:4px}
  [aria-disabled=true]{opacity:.55}
  [data-testid=football-iq-material-acknowledged]{color:var(--lf-accent)}
  .recommendation > [role=status]{grid-column:1/-1}
  @media(max-width:767px){button{width:100%}}
</style>
