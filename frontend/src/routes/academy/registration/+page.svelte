<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { invalidate } from '$app/navigation';
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import Icon from '../../../lib/public/PublicIcon.svelte';
  import type { PageData } from './$types';
  import { cyprusRegistrationDate, firstRegistrationBirthDate, lastRegistrationBirthDate, validRegistrationBirthDate, emergencyRelationships, emergencyRelationshipValue, validRegistrationDate, validSignatureData, signaturePoint, validRegistrationPhone } from '../../../lib/academy/registration-form.ts';

  let { data }: { data: PageData } = $props();
  const steps = [
    { label: 'Παίκτης', detail: 'Στοιχεία και έγγραφα' },
    { label: 'Γονέας', detail: 'Στοιχεία επικοινωνίας' },
    { label: 'Ιατρικά', detail: 'Ιστορικό κάθε παίκτη' },
    { label: 'Όροι', detail: 'Δηλώσεις και συγκαταθέσεις' },
    { label: 'Πληρωμή', detail: 'Προτίμηση και υπογραφή' }
  ] as const;
  let currentStep = $state(1);
  let stepHeading = $state<HTMLHeadingElement>();
  let formElement = $state<HTMLFormElement>();
  function focusSection(section: HTMLElement) {
    section.focus({preventScroll:true});
    // Align the whole card with the sidebar, even on steps shorter than the sidebar.
    let target: Element | null = section;
    if (section === stepHeading) {
      target = window.matchMedia('(min-width:1200px)').matches
        ? section.closest('.registration-card')
        : document.getElementById('registration-progress');
    }
    (target ?? section).scrollIntoView({block:'start'});
  }
  let emergencyChoice=$state(''),emergencyOther=$state('');
  let signatureDateChosen=$state(false);
  const numberHint='Ο αριθμός αποτελεί προτίμηση, όχι κράτηση. Εάν χρησιμοποιείται ήδη, ο υπεύθυνος τοποθεσίας θα επικοινωνήσει μαζί σας για τυχόν αλλαγή.';
  let pending = $state(false);
  let submitted = $state(false);
  let receipt = $state('');
  let submissionError = $state('');
  let errors = $state<Record<string, string>>({});
  type ChildDocuments={
    kind:''|'identity'|'birth';front:File|null;back:File|null;
    birth:File|null;expiry:string;
  };
  const emptyDocuments=():ChildDocuments=>({
    kind:'',front:null,back:null,birth:null,expiry:''
  });
  let childDocuments=$state<ChildDocuments[]>([emptyDocuments()]);
  let documentUploadStatus=$state<'none'|'uploading'|'complete'|'incomplete'>('none');
  let documentUploadError=$state('');
  let committedReceipts=$state<string[]>([]);
  let uploadTokens=$state<string[]>([]);
  const validUpload=(file:File|null):boolean=>!!file&&file.size>0&&
    file.size<=10*1024*1024&&['application/pdf','image/jpeg','image/png','image/webp'].includes(file.type);
  function documentsValid(index:number):boolean{
    const docs=childDocuments[index];
    return !!docs&&(docs.kind==='birth'?validUpload(docs.birth):
      docs.kind==='identity'&&validUpload(docs.front)&&validUpload(docs.back)&&
        validRegistrationDate(docs.expiry));
  }
  async function uploadDocuments(){
    if(!committedReceipts.length||committedReceipts.length!==childDocuments.length||
       uploadTokens.length!==committedReceipts.length||documentUploadStatus==='uploading')
      return;
    documentUploadStatus='uploading';documentUploadError='';
    try{
      for(const [index,docs] of childDocuments.entries()){
        const files=docs.kind==='birth'
          ?[{slot:'birth_certificate',file:docs.birth}]
          :[{slot:'id_front',file:docs.front},{slot:'id_back',file:docs.back}];
        for(const item of files){
          if(!validUpload(item.file))throw Error('missing_private_file');
          const payload=new FormData();
          payload.append('file',item.file!);
          payload.append('slot',item.slot);
          payload.append('upload_token',uploadTokens[index]);
          if(docs.kind==='identity')payload.append('expiry_date',docs.expiry);
          const response=await fetch(
            '/api/public/academy/registration/'+committedReceipts[index]+'/documents',{
              method:'POST',credentials:'omit',cache:'no-store',body:payload
            });
          const result=await response.json().catch(()=>null);
          if(response.status!==202||result?.status!=='quarantined'||
             result?.slot!==item.slot)
            throw Error('document_upload_unconfirmed');
        }
      }
      documentUploadStatus='complete';
      uploadTokens=[];
    }catch{
      documentUploadStatus='incomplete';
      documentUploadError='Η αίτηση καταχωρίστηκε, αλλά ένα ή περισσότερα έγγραφα δεν επιβεβαιώθηκαν στον ιδιωτικό φάκελο. Μπορείτε να δοκιμάσετε ξανά τώρα. Αν δεν ολοκληρωθεί, επικοινωνήστε με την Ακαδημία αναφέροντας τον κωδικό παραλαβής.';
    }
  }

  type AdditionalPlayer = {
    player_first_name:string;player_last_name:string;player_dob:string;
    player_gender:string;player_address:string;player_city:string;player_postal_code:string;
    preferred_number:string;preferred_print_name:string;
    koa_health_card_status:'yes'|'no'|'';
    has_allergies:boolean;allergies_details:string;
    has_conditions:boolean;conditions_details:string;
    has_medication:boolean;medication_details:string;
  };
  let additionalPlayers = $state<AdditionalPlayer[]>([]);
  const numberValid = (number:string) => /^[0-9]{1,2}$/.test(number.trim());
  const printNameValid = (name:string) => name.trim().length>0 && name.trim().length<=32;
  const playerCount = $derived(1+additionalPlayers.length);
  // Keep the terms displayed to this family stable until an explicit refresh.
  // Only an anonymous rate card is reloaded. Files and form contents stay local.
  let quotes = $state(untrack(() => data.quotes));
  const quote = $derived(quotes?.[playerCount - 1]);
  let quoteChanged = $state(false);
  let earlierQuote = $state.raw<typeof quote>(undefined);
  function resetTerms() {
    form.consent_financial = false;
    clearSignature();
    submissionError = '';
  }
  async function refreshQuotes(stale = false) {
    const previous = quote?.version;
    const displayed = quote;
    try {
      await invalidate('academy:registration-pricing');
      quotes = data.quotes;
    } catch { quotes = null; }
    if (stale || !quote || quote.version !== previous) {
      resetTerms();
      if (displayed) earlierQuote = displayed;
      quoteChanged = stale || !!previous || !!earlierQuote;
      return false;
    }
    return true;
  }
  async function retryQuotes() {
    if (pending) return;
    pending = true;
    try { await refreshQuotes(); }
    finally { pending = false; }
  }
  async function addPlayer(){
    if(pending||additionalPlayers.length>=4)return;
    resetTerms();
    childDocuments=[...childDocuments,emptyDocuments()];
    additionalPlayers=[...additionalPlayers,{
      player_first_name:'',player_last_name:'',player_dob:'',player_gender:'',
      player_address:form.player_address,player_city:form.player_city,
      player_postal_code:form.player_postal_code,preferred_number:'',
      preferred_print_name:'',koa_health_card_status:'',has_allergies:false,allergies_details:'',
      has_conditions:false,conditions_details:'',has_medication:false,medication_details:''
    }];
    errors={};
    await tick();
    formElement?.querySelector<HTMLInputElement>(`[data-field="child_${additionalPlayers.length-1}_player_first_name"]`)?.focus();
  }
  async function removePlayer(index:number){
    if(pending)return;
    resetTerms();
    additionalPlayers=additionalPlayers.filter((_,i)=>i!==index);
    childDocuments=childDocuments.filter((_,i)=>i!==index+1);
    errors={};
    await tick();
    const nextName = formElement?.querySelector<HTMLInputElement>(`[data-field="child_${index}_player_first_name"]`);
    (nextName ?? formElement?.querySelector<HTMLButtonElement>('.registration-add-child'))?.focus();
  }
  let drawing = false;
  let signaturePointer:number|null=null,signatureMoved=false;
  let restoringSignature=false;
  let signatureError=$state('');
  let canvas = $state<HTMLCanvasElement | undefined>();
  let form = $state({
    player_first_name:'',player_last_name:'',player_dob:'',player_gender:'',
    player_address:'',player_city:'',player_postal_code:'',
    preferred_number:'',preferred_print_name:'',koa_health_card_status:'',
    parent_name:'',parent_relationship:'',parent_phone:'',parent_email:'',
    emergency_name:'',emergency_phone:'',emergency_relationship:'',
    has_allergies:false,allergies_details:'',has_conditions:false,conditions_details:'',
    has_medication:false,medication_details:'',
    consent_participation:false,consent_medical_auth:false,consent_gdpr:false,
    consent_media:'',consent_communications:false,comm_email:false,comm_sms:false,
    consent_viber:false,
    consent_liability:false,consent_financial:false,
    payment_method:'cash',signature_data:'',signature_date:''
  });
  let latestBirthDate = $state(lastRegistrationBirthDate());
  const birthDateMessage = $derived('Επιλέξτε ημερομηνία γέννησης από 01/01/2000 έως ' + latestBirthDate.split('-').reverse().join('/') + '.');
  function checkBirthDateEdit(key: string, value: string) {
    latestBirthDate = lastRegistrationBirthDate();
    if (errors[key] && validRegistrationBirthDate(value, latestBirthDate)) delete errors[key];
  }
  const required = (value:string) => value.trim().length > 0;
  function validate(step:number) {
    const issues:Record<string,string> = {};
    const must = (key: keyof typeof form, valid:boolean) => { if(!valid) issues[key] = 'Υποχρεωτικό πεδίο'; };
    if(step===1) {
      for(const key of ['player_first_name','player_last_name','player_address','player_city'] as const) must(key,required(form[key]));
      latestBirthDate = lastRegistrationBirthDate();
      if (!validRegistrationBirthDate(form.player_dob, latestBirthDate)) issues.player_dob = birthDateMessage;
      must('player_gender', ['male','female'].includes(form.player_gender));
      must('preferred_number',numberValid(form.preferred_number));
      must('preferred_print_name',printNameValid(form.preferred_print_name));
      must('koa_health_card_status',['yes','no'].includes(form.koa_health_card_status));
      for(let index=0;index<playerCount;index++)
        if(!documentsValid(index))
          issues['documents_'+index]='Ανεβάστε πιστοποιητικό γέννησης ή και τις δύο όψεις της ταυτότητας (με ημερομηνία λήξης), έως 10 MB ανά αρχείο.';
      for(const [i,child] of additionalPlayers.entries()){
        for(const key of ['player_first_name','player_last_name','player_address','player_city','preferred_print_name'] as const)
          if(!required(child[key]))issues['child_'+i+'_'+key]='Υποχρεωτικό πεδίο';
        if (!validRegistrationBirthDate(child.player_dob, latestBirthDate))
          issues['child_'+i+'_player_dob'] = birthDateMessage;
        if(!['male','female'].includes(child.player_gender))
          issues['child_'+i+'_player_gender']='Επιλέξτε φύλο';
        if(!['yes','no'].includes(child.koa_health_card_status))
          issues['child_'+i+'_koa_health_card_status']='Επιλέξτε αν έχει εκδοθεί δελτίο υγείας ΚΟΑ';
        if(!numberValid(child.preferred_number))
          issues['child_'+i+'_preferred_number']='Αριθμός από 0 έως 99';
        if(!printNameValid(child.preferred_print_name))
          issues['child_'+i+'_preferred_print_name']='Συμπληρώστε όνομα εκτύπωσης (έως 32 χαρακτήρες)';
      }
    }
    if(step===2) {
      for(const key of ['parent_name','parent_relationship','emergency_name'] as const) must(key,required(form[key]));
      for(const key of ['parent_phone','emergency_phone'] as const) must(key, validRegistrationPhone(form[key]));
      must('parent_email',/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(form.parent_email.trim()));
      const relationship=emergencyRelationshipValue(emergencyChoice,emergencyOther);
      if(relationship===null)issues.emergency_relationship='Συμπληρώστε τη σχέση με τον παίκτη (έως 80 χαρακτήρες).';
      else form.emergency_relationship=relationship;
    }
    if(step===3) {
      if(form.has_allergies) must('allergies_details',required(form.allergies_details));
      if(form.has_conditions) must('conditions_details',required(form.conditions_details));
      if(form.has_medication) must('medication_details',required(form.medication_details));
      for(const [i,child] of additionalPlayers.entries()){
        for(const [flag,field] of [
          ['has_allergies','allergies_details'],['has_conditions','conditions_details'],['has_medication','medication_details']
        ] as const)if(child[flag]&&!required(child[field]))
          issues['child_'+i+'_'+field]='Συμπληρώστε τις ιατρικές πληροφορίες για '+(child.player_first_name||'τον παίκτη');
      }
    }
    if(step===4) {
      for(const key of ['consent_participation','consent_medical_auth','consent_gdpr','consent_liability','consent_financial'] as const) must(key,form[key]);
      must('consent_media',form.consent_media==='yes'||form.consent_media==='no');
      if(form.consent_communications && !form.comm_email && !form.comm_sms) issues.consent_communications='Επιλέξτε email ή SMS.';
    }
    if(step===5) {
      must('payment_method',['cash','card','transfer'].includes(form.payment_method));
      must('signature_data',!restoringSignature && !drawing && validSignatureData(form.signature_data));
      must('signature_date',validRegistrationDate(form.signature_date));
    }
    errors=issues;
    return Object.keys(issues).length===0;
  }
  async function goToStep(step:number) {
    if(step===currentStep)return;
    if(step===5){
      if(pending)return;
      pending=true;
      try {
        if(!await refreshQuotes()){
          await tick();
          if(stepHeading)focusSection(stepHeading);
          return;
        }
        quoteChanged=false;
        earlierQuote=undefined;
      } finally {pending=false;}
    }
    errors={};
    currentStep=step;
    if(step===5&&!signatureDateChosen)form.signature_date=cyprusRegistrationDate();
    await tick();
    if(currentStep===step && stepHeading)focusSection(stepHeading);
  }
  async function focusFirstIssue() {
    await tick();
    if(!formElement)return;
    const key = Object.keys(errors)[0];
    const target = formElement.querySelector<HTMLElement>(`[data-field="${key}"]`) ??
      formElement.querySelector<HTMLElement>('input:invalid, select:invalid, textarea:invalid, .registration-errors');
    const control = target?.matches('fieldset, section') ?
      target.querySelector<HTMLElement>('input:invalid') ?? target.querySelector<HTMLElement>('input') : target;
    control?.focus({ preventScroll: true });
    control?.scrollIntoView({ block: 'center' });
  }
  function next() {
    if(validate(currentStep))void goToStep(Math.min(5,currentStep+1));
    else void focusFirstIssue();
  }
  function previous(){void goToStep(Math.max(1,currentStep-1));}

  // A fixed backing bitmap keeps the same payload bound at every device
  // pixel ratio. CSS may resize it; pointer coordinates map to the bitmap.
  function restoreSignature(node:HTMLCanvasElement){
    const value=form.signature_data;
    let active=true;
    if(validSignatureData(value)){
      restoringSignature=true;
      const image=new Image();
      image.onload=()=>{
        if(!active)return;
        if(form.signature_data===value)node.getContext('2d')?.drawImage(image,0,0,node.width,node.height);
        restoringSignature=false;
      };
      image.onerror=()=>{if(active){restoringSignature=false;if(form.signature_data===value){form.signature_data='';signatureError='Επαναλάβετε την υπογραφή.';}}};
      image.src=value;
    }
    return {destroy(){active=false;restoringSignature=false;drawing=false;signaturePointer=null;}};
  }
  function beginSignature(event:PointerEvent) {
    if(pending||restoringSignature||drawing||!event.isPrimary)return;
    const el=event.currentTarget as HTMLCanvasElement;
    const point=signaturePoint(event.clientX,event.clientY,el.getBoundingClientRect(),el.width,el.height);
    const ctx=el.getContext('2d');if(!ctx||!point)return;
    const currentAccent=getComputedStyle(el).getPropertyValue('--public-gold').trim();
    ctx.strokeStyle=/^#[0-9a-fA-F]{6}$/.test(currentAccent)?currentAccent:'#f6bb38';
    ctx.lineWidth=3;ctx.lineCap='round';ctx.lineJoin='round';
    ctx.beginPath();ctx.moveTo(point.x,point.y);
    drawing=true;signatureMoved=false;signaturePointer=event.pointerId;el.setPointerCapture(event.pointerId);
  }
  function drawSignature(event:PointerEvent) {
    if(!drawing||event.pointerId!==signaturePointer)return;
    const el=event.currentTarget as HTMLCanvasElement,ctx=el.getContext('2d');
    const point=signaturePoint(event.clientX,event.clientY,el.getBoundingClientRect(),el.width,el.height);
    if(!ctx||!point)return;
    ctx.lineTo(point.x,point.y);ctx.stroke();signatureMoved=true;
  }
  function finishSignature(event:PointerEvent) {
    if(!drawing||event.pointerId!==signaturePointer)return;
    drawing=false;signaturePointer=null;
    if(!signatureMoved)return;
    const el=event.currentTarget as HTMLCanvasElement;
    const value=el.toDataURL('image/png');
    if(!validSignatureData(value)){
      form.signature_data='';
      signatureError='Η υπογραφή είναι πολύ μεγάλη. Καθαρίστε το πεδίο και υπογράψτε ξανά.';
      return;
    }
    form.signature_data=value;signatureError='';
    errors={...errors,signature_data:''};
  }
  function clearSignature(){
    canvas?.getContext('2d')?.clearRect(0,0,canvas.width,canvas.height);
    drawing=false;signaturePointer=null;form.signature_data='';signatureError='';
  }
  async function submit(event:SubmitEvent) {
    event.preventDefault();
    if(pending)return;
    if(!signatureDateChosen)form.signature_date=cyprusRegistrationDate();
    for(let step=1;step<=5;step++)if(!validate(step)){currentStep=step;await focusFirstIssue();return;}
    if(!quote){await goToStep(4);return;}
    pending=true;submissionError='';
    try{
      const response=await fetch('/api/public/academy/registration',{
        method:'POST',headers:{'content-type':'application/json'},credentials:'omit',
        body:JSON.stringify({...form,additional_players:additionalPlayers,quote_version:quote.version}),cache:'no-store'
      });
      const result=await response.json().catch(()=>null);
      if(response.status===202 && typeof result?.receipt==='string' && result.receipt &&
        Array.isArray(result.receipts) && result.receipts.length===playerCount &&
        result.receipts.every((id:unknown)=>typeof id==='string'&&/^[0-9a-f]{32}$/.test(id)) &&
        Array.isArray(result.upload_tokens)&&result.upload_tokens.length===playerCount &&
        result.upload_tokens.every((token:unknown)=>typeof token==='string'&&/^[0-9a-f]{64}$/.test(token))){
        receipt=result.receipt;
        committedReceipts=result.receipts;
        uploadTokens=result.upload_tokens;
        submitted=true;
        await uploadDocuments();
      }else if(response.status===409){
        await refreshQuotes(true);
        await goToStep(4);
      }else if(response.status===429){
        submissionError='Πολλές προσπάθειες εγγραφής. Δοκιμάστε αργότερα.';
      }else if(response.status===413){
        submissionError='Η αίτηση υπερβαίνει το επιτρεπόμενο μέγεθος. Καθαρίστε και επαναλάβετε την υπογραφή.';
      }else if(response.status===400||response.status===422){
        submissionError='Ελέγξτε τα στοιχεία και τις συγκαταθέσεις σας.';
      }else{
        submissionError='Δεν επιβεβαιώθηκε η υποβολή της αίτησης. Τα στοιχεία παραμένουν στη φόρμα. Επικοινωνήστε με την Ακαδημία πριν από νέα υποβολή, ώστε να αποφευχθεί διπλή εγγραφή.';
      }
    }catch{
      submissionError='Δεν ήταν δυνατή η επικοινωνία με τον διακομιστή. Δεν υπάρχει επιβεβαίωση υποβολής.';
    }finally{pending=false;}
  }
</script>

<svelte:head><title>Έντυπο Εγγραφής | ΛΕΥΤΕΡΙΑ FC</title><meta name="robots" content="noindex" /></svelte:head>
{#snippet feeSummary(compact = false)}
  <section class="registration-costs" data-testid="registration-fee-summary" aria-label="Ανάλυση εκτιμώμενων χρεώσεων" aria-live="polite">
    {#if quote}
      {#if quoteChanged && currentStep===4}
        <p role="alert" data-testid="registration-quote-changed">Ο τιμοκατάλογος ενημερώθηκε.
          {#if earlierQuote && earlierQuote.players===quote.players}
            Μηνιαία συνδρομή από €{earlierQuote.monthly_eur} σε €{quote.monthly_eur}.
            Αρχικό σύνολο από €{earlierQuote.initial_total_eur} σε €{quote.initial_total_eur}.
          {/if}
          Ελέγξτε τις χρεώσεις, αποδεχτείτε ξανά τους οικονομικούς όρους και υπογράψτε εκ νέου.
        </p>
      {/if}
      <h3>Εκτίμηση κόστους · {playerCount} {playerCount===1?'παίκτης':'παίκτες'}</h3>
      <div><span>Μηνιαία συνδρομή οικογένειας</span><strong>€{quote.monthly_eur}</strong></div>
      {#if !compact}
        <div><span>Εφάπαξ εγγραφή · €{quote.registration_fee_eur} × {playerCount}</span><strong>€{quote.registration_total_eur}</strong></div>
        <div><span>Επίσημη στολή · €{quote.kit_fee_eur} × {playerCount}</span><strong>€{quote.kit_total_eur}</strong></div>
        <div><span>Υποχρεωτική εκτύπωση · €{quote.printing_fee_eur} × {playerCount}</span><strong>€{quote.printing_total_eur}</strong></div>
      {/if}
      <div class="registration-total"><span>Αρχικό σύνολο με τον 1ο μήνα</span><strong>€{quote.initial_total_eur}</strong></div>
      {#if compact}
        <p>Περιλαμβάνονται η εγγραφή, η επίσημη στολή και η υποχρεωτική εκτύπωση για κάθε παίκτη.</p>
      {:else}
        <details class="registration-hint"><summary><span aria-hidden="true">ⓘ</span> Πληροφορίες επίσημης στολής</summary><p>Η εκτύπωση ονόματος και αριθμού είναι υποχρεωτική. {numberHint}</p></details>
        <p>Η υποβολή δεν αποτελεί τιμολόγιο ή πληρωμή.</p>
      {/if}
    {:else}
      <p role="alert">Δεν είναι διαθέσιμες οι τρέχουσες χρεώσεις. Απαιτείται επιβεβαίωση πριν από την υπογραφή.</p>
      <button type="button" class="public-button" disabled={pending} onclick={retryQuotes}>Επαναφόρτωση χρεώσεων</button>
    {/if}
  </section>
{/snippet}

<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc_academy" navigationGroups={data.navigationGroups}>
  <div class="academy-registration" data-testid="registration-page">
    <div class="registration-wrap">
      {#if submitted}
        <div class="registration-card registration-success" data-testid="registration-success" role="status">
          <h1 use:focusSection tabindex="-1">Η Αίτηση Υποβλήθηκε</h1>
          <p>Η αίτηση καταχωρίστηκε προς έλεγχο από την Ακαδημία. Δεν αποτελεί αυτόματη εγγραφή αθλητή ή πληρωμή.</p>
          <p class="registration-receipt">Κωδικός παραλαβής <strong>{receipt}</strong></p>
          {#if documentUploadStatus==='complete'}
            <p class="registration-doc-success" data-testid="documents-uploaded">Τα αρχεία ταυτοποίησης καταχωρίστηκαν κρυπτογραφημένα σε καραντίνα ανά παίκτη. Με την έγκριση θα μεταφερθούν στα προστατευμένα Έγγραφα του αντίστοιχου αθλητή.</p>
          {:else if documentUploadStatus==='uploading'}
            <p role="status">Αποθηκεύονται τα έγγραφα κάθε παίκτη. Μείνετε στη σελίδα μέχρι να ολοκληρωθεί η μεταφόρτωση.</p>
          {:else if documentUploadStatus==='incomplete'}
            <p role="alert" class="registration-doc-error">{documentUploadError}</p>
            <button type="button" onclick={()=>void uploadDocuments()} disabled={pending||!uploadTokens.length}
              class="registration-add-child" data-testid="retry-child-uploads">Επανάληψη μεταφόρτωσης εγγράφων</button>
          {/if}
          <a class="public-button" href="/academy">Πίσω στην Ακαδημία <Icon name="arrow" size={17}/></a>
        </div>
      {:else}
        <header class="registration-heading">
            <a class="registration-back" href="/academy">← Ακαδημία</a>
            <h1>Εγγραφή <span>αθλητή</span></h1>
          <p>{data.editorialLead ?? 'Συμπληρώστε τη φόρμα για να αιτηθείτε την εγγραφή του αθλητή στην ακαδημία.'}</p>
        </header>
        <div class="registration-progress">
          <p id="registration-progress" data-testid="registration-progress">
            Βήμα {currentStep} από {steps.length}
            <span class="step-context">{steps[currentStep - 1]?.detail}</span>
          </p>
          <ol class="registration-steps" aria-label="Βήματα εγγραφής" data-testid="step-indicator">
            {#each steps as step,index (step.label)}
              <li aria-current={currentStep===index+1?'step':undefined} class:completed={currentStep>index+1}>
                <button type="button" class="registration-step" disabled={pending||index+1>=currentStep}
                  onclick={()=>void goToStep(index+1)} data-testid={`step-btn-${index+1}`}>
                  <span class="registration-step-icon" aria-hidden="true">{currentStep>index+1?'✓':index+1}</span>
                  <span>{step.label}<small>{step.detail}</small></span>
                </button>
              </li>
            {/each}
          </ol>
        </div>
        <section class="registration-card" data-testid="form-card">
          <form bind:this={formElement} onsubmit={submit} novalidate={false} aria-busy={pending}>
            {#if currentStep===1}
              <div data-testid="step-1"><h2 bind:this={stepHeading} tabindex="-1" aria-describedby="registration-progress">Στοιχεία Παίκτη</h2>
                {@render feeSummary(true)}
                <div class="registration-preparation" data-testid="registration-preparation">
                  <Icon name="file" size={20}/>
                  <p>Για κάθε παίκτη θα χρειαστείτε <strong>πιστοποιητικό γέννησης</strong> ή <strong>τις δύο όψεις της ταυτότητας</strong> και την ημερομηνία λήξης της.
                    <small>PDF, JPG, PNG ή WebP · έως 10 MB ανά αρχείο</small>
                  </p>
                </div>
                <h3 class="registration-player-heading">Παίκτης 1</h3>
                <fieldset class="registration-fields" disabled={pending}>
                  <legend class="sr-only">Στοιχεία Παίκτη</legend>
                  <label>Όνομα <span>*</span><input data-field="player_first_name" bind:value={form.player_first_name} maxlength="100" required data-testid="player-first-name" placeholder="π.χ. Γιώργος"/>{#if errors.player_first_name}<small role="alert">{errors.player_first_name}</small>{/if}</label>
                  <label>Επώνυμο <span>*</span><input data-field="player_last_name" bind:value={form.player_last_name} maxlength="100" required data-testid="player-last-name" placeholder="π.χ. Παπαδόπουλος"/></label>
                  <label>Ημερομηνία Γέννησης <span>*</span>
                    <input type="date" data-field="player_dob" bind:value={form.player_dob} required data-testid="player-dob"
                      min={firstRegistrationBirthDate} max={latestBirthDate} aria-invalid={errors.player_dob ? 'true' : undefined}
                      aria-describedby={errors.player_dob ? 'player-dob-error' : undefined}
                      onfocus={() => latestBirthDate = lastRegistrationBirthDate()} oninput={event => checkBirthDateEdit('player_dob', event.currentTarget.value)}/>
                    {#if errors.player_dob}<small id="player-dob-error">{errors.player_dob}</small>{/if}
                  </label>
                  <label>Φύλο <span>*</span><select data-field="player_gender" bind:value={form.player_gender} required data-testid="player-gender"><option value="">Επιλέξτε...</option><option value="male">Αγόρι</option><option value="female">Κορίτσι</option></select></label>
                  <label class="registration-address registration-wide-field">Διεύθυνση Κατοικίας <span>*</span><input data-field="player_address" bind:value={form.player_address} maxlength="200" required data-testid="player-address"/></label>
                  <label>Πόλη <span>*</span><input data-field="player_city" bind:value={form.player_city} maxlength="100" required data-testid="player-city"/></label>
                  <label>Τ.Κ.<input data-field="player_postal_code" bind:value={form.player_postal_code} maxlength="20" data-testid="player-postal"/></label>
                  <h3 class="registration-full registration-subheading">Στοιχεία φανέλας</h3>
                  <label class="registration-wide-field">Προτιμώμενος αριθμός φανέλας <span>*</span>
                    <input type="text" inputmode="numeric" pattern="[0-9][0-9]?" data-field="preferred_number" bind:value={form.preferred_number}
                      maxlength="2" required data-testid="player-preferred-number" placeholder="π.χ. 10"/>
                  </label>
                  <label class="registration-wide-field">Προτιμώμενο όνομα εκτύπωσης <span>*</span>
                    <input data-field="preferred_print_name" bind:value={form.preferred_print_name} maxlength="32" required
                      data-testid="player-preferred-print-name" placeholder="π.χ. ΓΙΩΡΓΟΣ"/>
                  </label>
                  <details class="registration-full registration-hint"><summary><span aria-hidden="true">ⓘ</span> Πληροφορίες επιλογής αριθμού</summary><p>{numberHint}</p></details>
                  <fieldset class="registration-full registration-koa">
                    <legend>Έχει εκδοθεί Δελτίο Υγείας ΚΟΑ για αυτόν τον παίκτη; <span>*</span></legend>
                    <label><input type="radio" name="koa-card-first" value="yes" data-field="koa_health_card_status" bind:group={form.koa_health_card_status} required data-testid="koa-card-yes"/> Ναι</label>
                    <label><input type="radio" name="koa-card-first" value="no" data-field="koa_health_card_status" bind:group={form.koa_health_card_status} required data-testid="koa-card-no"/> Όχι</label>
                    {#if form.koa_health_card_status==='no'}
                      <p class="registration-note">Εφόσον η αίτηση εγκριθεί και ο παίκτης ενταχθεί σε ομάδα, θα ακολουθήσουν οδηγίες για το Δελτίο Υγείας ΚΟΑ μέσω του εγκεκριμένου καναλιού επικοινωνίας.</p>
                    {/if}
                  </fieldset>
                  <section class="registration-full registration-child-documents" data-field="documents_0" data-testid="child-document-picker">
                    <h3>Έγγραφο ταυτοποίησης · {form.player_first_name||'Παίκτης 1'} <span>*</span></h3>
                    <p>Για την καταχώριση του παίκτη στον ΚΟΑ. Επιλέξτε είτε πιστοποιητικό γέννησης είτε σαρωμένες εικόνες και των δύο όψεων της ταυτότητας. Τα αρχεία αποθηκεύονται κρυπτογραφημένα και συνδέονται μόνο με τον φάκελο αυτού του παίκτη μετά την έγκριση.</p>
                    <label><input type="radio" value="birth" name="child-document-first" bind:group={childDocuments[0].kind} disabled={pending}/> Πιστοποιητικό γέννησης</label>
                    <label><input type="radio" value="identity" name="child-document-first" bind:group={childDocuments[0].kind} disabled={pending}/> Ταυτότητα, εμπρός και πίσω</label>
                    {#if childDocuments[0].kind==='birth'}
                      <label class="registration-document-file">Πιστοποιητικό γέννησης (PDF ή φωτογραφία έως 10 MB)
                        <input type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp" required disabled={pending}
                          onchange={event=>childDocuments[0].birth=event.currentTarget.files?.[0]??null}/>
                      </label>
                    {:else if childDocuments[0].kind==='identity'}
                      <label class="registration-document-file">Ταυτότητα · Εμπρόσθια όψη
                        <input type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp" required disabled={pending}
                          onchange={event=>childDocuments[0].front=event.currentTarget.files?.[0]??null}/>
                      </label>
                      <label class="registration-document-file">Ταυτότητα · Οπίσθια όψη
                        <input type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp" required disabled={pending}
                          onchange={event=>childDocuments[0].back=event.currentTarget.files?.[0]??null}/>
                      </label>
                      <label>Ημερομηνία λήξης ταυτότητας <input type="date" bind:value={childDocuments[0].expiry} disabled={pending} required/></label>
                    {/if}
                    {#if errors.documents_0}<small role="alert">{errors.documents_0}</small>{/if}
                  </section>

                </fieldset>
                {#each additionalPlayers as child,i (child)}
                  <section class="registration-child" data-testid="additional-player">
                    <header class="registration-child-head">
                      <h3>Παίκτης {i+2} · {child.player_first_name||'Νέος παίκτης'}</h3>
                      <button type="button" disabled={pending} onclick={()=>removePlayer(i)}
                        aria-label={'Αφαίρεση παίκτη '+(i+2)}>Αφαίρεση</button>
                    </header>
                    <fieldset class="registration-fields" disabled={pending}>
                      <legend class="sr-only">Στοιχεία παίκτη {i+2}</legend>
                      <label>Όνομα <span>*</span><input data-field={'child_'+i+'_player_first_name'} bind:value={child.player_first_name} maxlength="100" required data-testid="additional-first-name"/></label>
                      <label>Επώνυμο <span>*</span><input data-field={'child_'+i+'_player_last_name'} bind:value={child.player_last_name} maxlength="100" required/></label>
                      <label>Ημερομηνία γέννησης <span>*</span>
                        <input type="date" data-field={'child_'+i+'_player_dob'} bind:value={child.player_dob} required
                          min={firstRegistrationBirthDate} max={latestBirthDate} aria-invalid={errors['child_'+i+'_player_dob'] ? 'true' : undefined}
                          aria-describedby={errors['child_'+i+'_player_dob'] ? 'child-dob-error-'+i : undefined}
                          onfocus={() => latestBirthDate = lastRegistrationBirthDate()} oninput={event => checkBirthDateEdit('child_'+i+'_player_dob', event.currentTarget.value)}/>
                        {#if errors['child_'+i+'_player_dob']}<small id={'child-dob-error-'+i}>{errors['child_'+i+'_player_dob']}</small>{/if}
                      </label>
                      <label>Φύλο <span>*</span><select data-field={'child_'+i+'_player_gender'} bind:value={child.player_gender} required><option value="">Επιλέξτε...</option><option value="male">Αγόρι</option><option value="female">Κορίτσι</option></select></label>
                      <label class="registration-full registration-wide-field">Διεύθυνση κατοικίας <span>*</span><input data-field={'child_'+i+'_player_address'} bind:value={child.player_address} maxlength="200" required/></label>
                      <label>Πόλη <span>*</span><input data-field={'child_'+i+'_player_city'} bind:value={child.player_city} maxlength="100" required/></label>
                      <label>Τ.Κ.<input data-field={'child_'+i+'_player_postal_code'} bind:value={child.player_postal_code} maxlength="20"/></label>
                      <h3 class="registration-full registration-subheading">Στοιχεία φανέλας</h3>
                      <label class="registration-wide-field">Προτιμώμενος αριθμός <span>*</span><input inputmode="numeric" pattern="[0-9][0-9]?" data-field={'child_'+i+'_preferred_number'} bind:value={child.preferred_number} maxlength="2" required/></label>
                      <label class="registration-wide-field">Όνομα εκτύπωσης <span>*</span><input data-field={'child_'+i+'_preferred_print_name'} bind:value={child.preferred_print_name} maxlength="32" required/></label>
                      <details class="registration-full registration-hint"><summary><span aria-hidden="true">ⓘ</span> Πληροφορίες επιλογής αριθμού</summary><p>{numberHint}</p></details>
                      <fieldset class="registration-full registration-koa">
                        <legend>Έχει εκδοθεί Δελτίο Υγείας ΚΟΑ για {child.player_first_name||'αυτόν τον παίκτη'}; <span>*</span></legend>
                        <label><input type="radio" name={'koa-child-'+i} value="yes" data-field={'child_'+i+'_koa_health_card_status'} bind:group={child.koa_health_card_status} required/> Ναι</label>
                        <label><input type="radio" name={'koa-child-'+i} value="no" data-field={'child_'+i+'_koa_health_card_status'} bind:group={child.koa_health_card_status} required/> Όχι</label>
                        {#if child.koa_health_card_status==='no'}
                          <p class="registration-note">Οι οδηγίες για το Δελτίο Υγείας ΚΟΑ αποστέλλονται μετά την έγκριση της αίτησης και την ένταξη του παίκτη σε ομάδα μέσω εγκεκριμένου καναλιού επικοινωνίας.</p>
                        {/if}
                      </fieldset>
                      <section class="registration-full registration-child-documents" data-field={'documents_'+(i+1)} data-testid="child-document-picker">
                        <h3>Έγγραφο ταυτοποίησης · {child.player_first_name||'Παίκτης '+(i+2)} <span>*</span></h3>
                        <p>Για την εγγραφή στον ΚΟΑ. Οι ταυτότητες χρειάζονται και τις δύο όψεις. Τα αρχεία αυτού του παίκτη δεν συνδέονται με τα αδέλφια του.</p>
                        <label><input type="radio" value="birth" name={'child-document-'+i} bind:group={childDocuments[i+1].kind} disabled={pending}/> Πιστοποιητικό γέννησης</label>
                        <label><input type="radio" value="identity" name={'child-document-'+i} bind:group={childDocuments[i+1].kind} disabled={pending}/> Ταυτότητα, εμπρός και πίσω</label>
                        {#if childDocuments[i+1].kind==='birth'}
                          <label class="registration-document-file">Πιστοποιητικό γέννησης (PDF ή φωτογραφία έως 10 MB)
                            <input type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp" required disabled={pending}
                              onchange={event=>childDocuments[i+1].birth=event.currentTarget.files?.[0]??null}/>
                          </label>
                        {:else if childDocuments[i+1].kind==='identity'}
                          <label class="registration-document-file">Ταυτότητα · Εμπρόσθια όψη
                            <input type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp" required disabled={pending}
                              onchange={event=>childDocuments[i+1].front=event.currentTarget.files?.[0]??null}/>
                          </label>
                          <label class="registration-document-file">Ταυτότητα · Οπίσθια όψη
                            <input type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp" required disabled={pending}
                              onchange={event=>childDocuments[i+1].back=event.currentTarget.files?.[0]??null}/>
                          </label>
                          <label>Ημερομηνία λήξης ταυτότητας <input type="date" bind:value={childDocuments[i+1].expiry} disabled={pending} required/></label>
                        {/if}
                        {#if errors['documents_'+(i+1)]}<small role="alert">{errors['documents_'+(i+1)]}</small>{/if}
                      </section>

                    </fieldset>
                  </section>
                {/each}
                {#if additionalPlayers.length<4}
                  <button type="button" class="registration-add-child" disabled={pending}
                    onclick={addPlayer} data-testid="add-player">+ Προσθήκη άλλου παίκτη</button>
                {/if}
                <p class="registration-family-note">Μία αίτηση, μία επικοινωνία γονέα και μία υπογραφή για {playerCount} {playerCount===1?'παίκτη':'παίκτες'}. Κάθε παίκτης διατηρεί τη δική του ιατρική δήλωση.</p>
              </div>
            {:else if currentStep===2}
              <div data-testid="step-2"><h2 bind:this={stepHeading} tabindex="-1" aria-describedby="registration-progress">Στοιχεία Γονέα / Κηδεμόνα</h2><p>Κύρια στοιχεία επικοινωνίας και υπεύθυνος έκτακτης ανάγκης.</p>
                <fieldset class="registration-fields" disabled={pending}>
                  <legend class="sr-only">Γονέας και επαφή έκτακτης ανάγκης</legend>
                  <label>Ονοματεπώνυμο <span>*</span><input data-field="parent_name" bind:value={form.parent_name} maxlength="200" required data-testid="parent-name"/></label>
                  <label>Σχέση με τον Παίκτη <span>*</span><select data-field="parent_relationship" bind:value={form.parent_relationship} required data-testid="parent-relationship"><option value="">Επιλέξτε...</option><option>Πατέρας</option><option>Μητέρα</option><option>Κηδεμόνας</option></select></label>
                  <label>Τηλέφωνο <span>*</span><input type="tel" data-field="parent_phone" bind:value={form.parent_phone} maxlength="32" required data-testid="parent-phone"/></label>
                  <label>Email <span>*</span><input type="email" data-field="parent_email" bind:value={form.parent_email} maxlength="254" required data-testid="parent-email"/></label>
                  <h3 class="registration-full">Στοιχεία Έκτακτης Ανάγκης</h3>
                  <label>Ονοματεπώνυμο <span>*</span><input data-field="emergency_name" bind:value={form.emergency_name} maxlength="200" required data-testid="emergency-name"/></label>
                  <label>Τηλέφωνο <span>*</span><input type="tel" data-field="emergency_phone" bind:value={form.emergency_phone} maxlength="32" required data-testid="emergency-phone"/></label>
                  <label class="registration-full registration-compact-field">Σχέση με τον Παίκτη
                    <select bind:value={emergencyChoice} data-testid="emergency-relationship" onchange={event=>{if(event.currentTarget.value!=='other')emergencyOther='';}}>
                      <option value="">Επιλέξτε...</option>
                      {#each emergencyRelationships as relationship (relationship)}<option value={relationship}>{relationship}</option>{/each}
                      <option value="other">Άλλο</option>
                    </select>
                  </label>
                  {#if emergencyChoice==='other'}
                    <label class="registration-full registration-compact-field">Προσδιορίστε τη σχέση <span>*</span>
                      <input data-field="emergency_relationship" bind:value={emergencyOther} maxlength="80" required data-testid="emergency-relationship-other" placeholder="π.χ. Οικογενειακός φίλος"/>
                      {#if errors.emergency_relationship}<small role="alert">{errors.emergency_relationship}</small>{/if}
                    </label>
                  {/if}
                </fieldset>
              </div>
            {:else if currentStep===3}
              <div data-testid="step-3"><h2 bind:this={stepHeading} tabindex="-1" aria-describedby="registration-progress">Ιατρικές Πληροφορίες ανά Παίκτη</h2><p>Δηλώστε ξεχωριστά τις πληροφορίες υγείας κάθε παίκτη. Φυλάσσονται μόνο σε κρυπτογραφημένη μορφή.</p>
                <section class="registration-medical-player">
                <h3 class="registration-medical-child">Παίκτης 1 · {form.player_first_name} {form.player_last_name}</h3>
                {#each [{key:'allergies',title:'Αλλεργίες'},{key:'conditions',title:'Ιατρικές Παθήσεις'},{key:'medication',title:'Φαρμακευτική Αγωγή'}] as item (item.key)}
                  <fieldset class="registration-choice-card registration-medical-question" disabled={pending}>
                    <legend>{item.title}</legend>
                    {#if item.key==='allergies'}
                      <label><input type="radio" name="allergies" checked={form.has_allergies} onchange={()=>form.has_allergies=true}/> Ναι</label>
                      <label><input type="radio" name="allergies" checked={!form.has_allergies} onchange={()=>{form.has_allergies=false;form.allergies_details='';}}/> Όχι</label>
                      {#if form.has_allergies}<label class="registration-medical-detail"><span>Περιγραφή <span class="required-mark">*</span></span><textarea rows="4" required data-field="allergies_details" bind:value={form.allergies_details} maxlength="1500" placeholder="Περιγράψτε τις αλλεργίες" data-testid="allergies-details"></textarea> </label>{/if}
                    {:else if item.key==='conditions'}
                      <label><input type="radio" name="conditions" checked={form.has_conditions} onchange={()=>form.has_conditions=true}/> Ναι</label>
                      <label><input type="radio" name="conditions" checked={!form.has_conditions} onchange={()=>{form.has_conditions=false;form.conditions_details='';}}/> Όχι</label>
                      {#if form.has_conditions}<label class="registration-medical-detail"><span>Περιγραφή <span class="required-mark">*</span></span><textarea rows="4" required data-field="conditions_details" bind:value={form.conditions_details} maxlength="1500" placeholder="Περιγράψτε τις παθήσεις" data-testid="conditions-details"></textarea> </label>{/if}
                    {:else}
                      <label><input type="radio" name="medication" checked={form.has_medication} onchange={()=>form.has_medication=true}/> Ναι</label>
                      <label><input type="radio" name="medication" checked={!form.has_medication} onchange={()=>{form.has_medication=false;form.medication_details='';}}/> Όχι</label>
                      {#if form.has_medication}<label class="registration-medical-detail"><span>Περιγραφή <span class="required-mark">*</span></span><textarea rows="4" required data-field="medication_details" bind:value={form.medication_details} maxlength="1500" placeholder="Περιγράψτε τη φαρμακευτική αγωγή" data-testid="medication-details"></textarea> </label>{/if}
                    {/if}
                  </fieldset>
                {/each}
                </section>
                {#each additionalPlayers as child,i (child)}
                  <section class="registration-child registration-medical-player" data-testid="additional-medical">
                    <h3 class="registration-medical-child">Παίκτης {i+2} · {child.player_first_name} {child.player_last_name}</h3>
                    <fieldset class="registration-choice-card registration-medical-question" disabled={pending}>
                      <legend>Αλλεργίες</legend>
                      <label><input type="radio" name={'child-'+i+'-allergies'} checked={child.has_allergies} onchange={()=>child.has_allergies=true}/> Ναι</label>
                      <label><input type="radio" name={'child-'+i+'-allergies'} checked={!child.has_allergies} onchange={()=>{child.has_allergies=false;child.allergies_details='';}}/> Όχι</label>
                      {#if child.has_allergies}<label class="registration-medical-detail"><span>Περιγραφή <span class="required-mark">*</span></span><textarea rows="4" required data-field={'child_'+i+'_allergies_details'} bind:value={child.allergies_details} maxlength="1500" placeholder="Περιγράψτε τις αλλεργίες του παίκτη"></textarea> </label>{/if}
                    </fieldset>
                    <fieldset class="registration-choice-card registration-medical-question" disabled={pending}>
                      <legend>Ιατρικές παθήσεις</legend>
                      <label><input type="radio" name={'child-'+i+'-conditions'} checked={child.has_conditions} onchange={()=>child.has_conditions=true}/> Ναι</label>
                      <label><input type="radio" name={'child-'+i+'-conditions'} checked={!child.has_conditions} onchange={()=>{child.has_conditions=false;child.conditions_details='';}}/> Όχι</label>
                      {#if child.has_conditions}<label class="registration-medical-detail"><span>Περιγραφή <span class="required-mark">*</span></span><textarea rows="4" required data-field={'child_'+i+'_conditions_details'} bind:value={child.conditions_details} maxlength="1500" placeholder="Περιγράψτε τις παθήσεις του παίκτη"></textarea> </label>{/if}
                    </fieldset>
                    <fieldset class="registration-choice-card registration-medical-question" disabled={pending}>
                      <legend>Φαρμακευτική αγωγή</legend>
                      <label><input type="radio" name={'child-'+i+'-medication'} checked={child.has_medication} onchange={()=>child.has_medication=true}/> Ναι</label>
                      <label><input type="radio" name={'child-'+i+'-medication'} checked={!child.has_medication} onchange={()=>{child.has_medication=false;child.medication_details='';}}/> Όχι</label>
                      {#if child.has_medication}<label class="registration-medical-detail"><span>Περιγραφή <span class="required-mark">*</span></span><textarea rows="4" required data-field={'child_'+i+'_medication_details'} bind:value={child.medication_details} maxlength="1500" placeholder="Περιγράψτε τη φαρμακευτική αγωγή του παίκτη"></textarea> </label>{/if}
                    </fieldset>
                  </section>
                {/each}
              </div>
            {:else if currentStep===4}
              <div data-testid="step-4"><h2 bind:this={stepHeading} tabindex="-1" aria-describedby="registration-progress">Όροι & Συγκαταθέσεις</h2><p>Διαβάστε τις <a href="/terms" target="_blank" rel="noreferrer">προϋποθέσεις</a> και την <a href="/privacy" target="_blank" rel="noreferrer">πολιτική απορρήτου</a>.</p>
                {@render feeSummary()}
                <fieldset class="registration-consents" disabled={pending}><legend class="sr-only">Συγκαταθέσεις</legend>
                  <section class="registration-consent-section">
                    <div class="registration-consent-heading"><h3>Υποχρεωτικές δηλώσεις</h3><span>Απαιτούνται</span></div>
                    <label class="registration-consent-row"><input type="checkbox" data-field="consent_participation" bind:checked={form.consent_participation} data-testid="consent-participation"/><span>Συμφωνώ με τη συμμετοχή του παίκτη στις δραστηριότητες της Ακαδημίας <span class="required-mark">*</span></span></label>
                    <label class="registration-consent-row"><input type="checkbox" data-field="consent_medical_auth" bind:checked={form.consent_medical_auth} data-testid="consent-medical"/><span>Εξουσιοδοτώ την αναγκαία ιατρική φροντίδα σε περίπτωση έκτακτης ανάγκης <span class="required-mark">*</span></span></label>
                    <label class="registration-consent-row"><input type="checkbox" data-field="consent_gdpr" bind:checked={form.consent_gdpr} data-testid="consent-gdpr"/><span>Έχω διαβάσει την πολιτική προστασίας προσωπικών δεδομένων <span class="required-mark">*</span></span></label>
                    <label class="registration-consent-row"><input type="checkbox" data-field="consent_liability" bind:checked={form.consent_liability} data-testid="consent-liability"/><span>Έχω ενημερωθεί για τους κινδύνους των αθλητικών δραστηριοτήτων και τους σχετικούς όρους <span class="required-mark">*</span></span></label>
                    <label class="registration-consent-row"><input type="checkbox" data-field="consent_financial" disabled={!quote} bind:checked={form.consent_financial} data-testid="consent-financial"/><span>Έχω λάβει γνώση και αποδέχομαι τους ισχύοντες οικονομικούς όρους <span class="required-mark">*</span></span></label>
                  </section>
                  <section class="registration-consent-section">
                    <div class="registration-consent-heading"><h3>Φωτογραφίες & βίντεο</h3><span>Προαιρετική συγκατάθεση</span></div>
                    <fieldset class="registration-media-choice"><legend>Επιτρέπω τη χρήση φωτογραφίας/βίντεο του παίκτη; <span class="required-mark">*</span></legend>
                      <div class="registration-media-options">
                        <label><input type="radio" name="media" value="yes" data-field="consent_media" bind:group={form.consent_media} data-testid="media-yes"/> Ναι</label>
                        <label><input type="radio" name="media" value="no" data-field="consent_media" bind:group={form.consent_media} data-testid="media-no"/> Όχι</label>
                      </div>
                      <p class="registration-notice">Η επιλογή «Όχι» δεν εμποδίζει την αίτηση.</p>
                    </fieldset>
                  </section>
                  <section class="registration-consent-section">
                    <div class="registration-consent-heading"><h3>Επικοινωνία</h3><span>Προαιρετική</span></div>
                    <label class="registration-consent-row"><input type="checkbox" data-field="consent_viber" bind:checked={form.consent_viber} data-testid="consent-viber"/><span>Συναινώ να λαμβάνω μέσω Viber ενημερώσεις εγγραφής και οδηγίες Δελτίου Υγείας ΚΟΑ, μόνο μετά την έγκριση και ένταξη του παίκτη σε ομάδα. Μπορώ να ανακαλέσω τη συγκατάθεση.</span></label>
                    <label class="registration-consent-row"><input type="checkbox" data-field="consent_communications" bind:checked={form.consent_communications} data-testid="consent-comms"/><span>Επιθυμώ να λαμβάνω ενημερώσεις</span></label>
                    {#if form.consent_communications}<div class="registration-consent-channels"><label><input type="checkbox" data-field="comm_email" bind:checked={form.comm_email}/> Email</label><label><input type="checkbox" data-field="comm_sms" bind:checked={form.comm_sms}/> SMS</label></div>{/if}
                    {#if errors.consent_communications}<small role="alert">{errors.consent_communications}</small>{/if}
                    <p class="registration-notice">Η συγκατάθεση για εμπορική επικοινωνία είναι προαιρετική. Η άρνησή της δεν εμποδίζει την αίτηση.</p>
                  </section>
                </fieldset>
              </div>
            {:else}
              <div data-testid="step-5"><h2 bind:this={stepHeading} tabindex="-1" aria-describedby="registration-progress">Πληρωμή & Υπογραφή</h2><p>Η επιλογή πληρωμής αποτελεί προτίμηση· δεν γίνεται αυτόματη χρέωση με την υποβολή.</p>
                {@render feeSummary()}
                <fieldset class="registration-payment" disabled={pending}><legend>Επιθυμητός τρόπος πληρωμής</legend>
                  <label><input type="radio" value="cash" data-field="payment_method" bind:group={form.payment_method} data-testid="payment-cash"/> Μετρητά</label>
                  <label><input type="radio" value="card" data-field="payment_method" bind:group={form.payment_method} data-testid="payment-card"/> Κάρτα</label>
                  <label><input type="radio" value="transfer" data-field="payment_method" bind:group={form.payment_method} data-testid="payment-transfer"/> Μεταφορά</label>
                </fieldset>
                <p>Δηλώνω ότι τα στοιχεία είναι αληθή και υπογράφω ως γονέας ή νόμιμος κηδεμόνας.</p>
                <label class="registration-signature-label" for="registration-signature">Υπογραφή Γονέα / Κηδεμόνα <span>*</span></label>
                <canvas data-field="signature_data" tabindex="-1" id="registration-signature" bind:this={canvas} use:restoreSignature width="600" height="150" class="registration-signature"
                  onpointerdown={beginSignature} onpointermove={drawSignature} onpointerup={finishSignature}
                  onpointercancel={finishSignature} aria-label="Πεδίο υπογραφής" data-testid="signature-canvas"></canvas>
                <button type="button" class="registration-clear" onclick={clearSignature} disabled={pending} data-testid="signature-clear">Καθαρισμός υπογραφής</button>
                {#if signatureError}<p class="registration-errors" role="alert">{signatureError}</p>{/if}
                <label class="registration-signature-label">Ημερομηνία <span>*</span><input type="date" data-field="signature_date" bind:value={form.signature_date} onchange={()=>signatureDateChosen=true} required data-testid="signature-date"/></label>
              </div>
            {/if}
            {#if Object.keys(errors).length}<p class="registration-errors" tabindex="-1" role="alert">Ελέγξτε τα στοιχεία του βήματος. Πεδία που χρειάζονται συμπλήρωση ή διόρθωση · {Object.keys(errors).length}.</p>{/if}
            {#if submissionError}<p class="registration-errors" role="alert" use:focusSection tabindex="-1" data-testid="registration-submit-error">{submissionError}</p>{/if}
            <nav class="registration-actions" aria-label="Μετακίνηση στη φόρμα">
              {#if currentStep===1}<a href="/academy">← Ακαδημία</a>{:else}<button type="button" disabled={pending} onclick={previous} data-testid="prev-step-btn">← Πίσω</button>{/if}
              {#if currentStep<5}<button type="button" class="public-button" disabled={pending||(currentStep===4&&!quote)} onclick={next} data-testid="next-step-btn">Επόμενο <Icon name="arrow" size={16}/></button>
              {:else}<button type="submit" class="public-button" disabled={pending} data-testid="submit-btn">{pending?'Υποβολή…':'Υποβολή Αίτησης'} <Icon name="arrow" size={16}/></button>{/if}
            </nav>
          </form>
        </section>
      {/if}
    </div>
  </div>
</PublicShell>
<style>
  .academy-registration .registration-wrap{width:min(100%,1120px)}
  .academy-registration :is([tabindex],input,select,textarea,button,summary){scroll-margin-block-start:92px}
  .registration-back {display:inline-flex;align-items:center;min-height:44px;color:var(--lf-color-link);font-weight:700}
  .academy-registration .registration-heading {
    text-align:start;
    margin-bottom:18px;
    padding-block:8px 16px;
    border-bottom:1px solid var(--lf-color-border);
  }
  .academy-registration .registration-heading h1 {
    font:italic 800 clamp(38px,4vw,60px)/1.1 var(--club-display);
  }
  .registration-progress {min-width:0;margin-bottom:18px}
  #registration-progress {scroll-margin-block-start:calc(var(--public-header,64px) + 16px)}
  .registration-progress p {
    display:flex;align-items:center;gap:12px;margin:0 0 10px;
    color:var(--public-gold);font:700 15px/1.3 var(--club-display);
  }
  .registration-progress .step-context {color:var(--lf-color-muted);font-weight:500;min-width:0;overflow-wrap:anywhere}
  @media(min-width:1200px) {.registration-progress .step-context {display:none}}
  @media(max-width:1199px) {.registration-progress p {flex-wrap:wrap;gap:4px 12px}}
  .academy-registration .registration-steps {margin:0;padding:0;gap:4px}
  .academy-registration .registration-steps li {display:block;min-width:0}
  .academy-registration .registration-steps li::after {display:none}
  .registration-step {
    display:grid;place-items:center;gap:4px;
    width:100%;height:100%;min-height:44px;
    padding:6px 0 8px;border-block-start:2px solid var(--lf-color-border);
    font:600 clamp(13px,3.6vw,16px)/1.25 var(--club-display);
    color:inherit;background:var(--lf-color-surface);overflow-wrap:anywhere;
  }
  .registration-step:disabled {opacity:1;cursor:default}
  .registration-step small {display:none}
  .registration-step .registration-step-icon {
    width:26px;height:26px;border:none;background:transparent;
    font-size:17px;font-variant-numeric:tabular-nums;
  }
  .registration-progress [aria-current] .registration-step {
    background:var(--public-gold);color:var(--lf-color-on-accent);border-color:var(--public-gold);
  }
  .registration-progress .completed .registration-step {
    color:var(--public-gold);border-color:currentColor;cursor:pointer;
  }
  .registration-step:enabled:is(:hover,:focus-visible) {
    outline:2px solid var(--public-gold);outline-offset:-2px;
  }
  .registration-preparation {
    display:grid;grid-template-columns:auto minmax(0,1fr);gap:10px;
    margin:14px 0 22px;padding:12px;
    border-inline-start:3px solid var(--public-gold);
    background:color-mix(in srgb,var(--public-gold) 6%,transparent);
    color:var(--public-gold);
  }
  .registration-preparation p {margin:0;font-size:16px;line-height:1.45;color:var(--lf-color-text)}
  .registration-preparation small {display:block;margin-top:4px;font-size:14px;color:var(--lf-color-muted)}
  @media(min-width:1024px) {
    .academy-registration :is([tabindex],input,select,textarea,button,summary){scroll-margin-block-start:32px}
  }
  @media(min-width:1200px) {
    .academy-registration .registration-wrap:has(.registration-steps) {
      display:grid;
      grid-template-columns: minmax(168px,19%) minmax(0,1fr);
      column-gap:clamp(16px,2vw,32px);
      align-items:start;
    }
    .registration-heading {grid-column:1/-1}
    .registration-card {scroll-margin-block-start:20px}
    .registration-progress {
      position:sticky;top:20px;max-height:calc(100dvh - 40px);
      overflow:auto;overscroll-behavior:contain;
    }
    .academy-registration .registration-steps {grid-template-columns:minmax(0,1fr)}
    .registration-step {
      grid-template-columns:32px minmax(0,1fr);
      justify-items:start;text-align:start;gap:10px;
      padding:14px 10px;border-block-start:0;border-inline-start:3px solid var(--lf-color-border);
      font-size:18px;
    }
    .registration-step .registration-step-icon {
      width:32px;height:32px;border:1px solid currentColor;border-radius:var(--club-card-radius);
    }
    .registration-step small {display:block;margin-top:3px;font-size:14px;font-weight:400}
    .registration-wrap .registration-card {min-width:0}
  }
  .registration-card {border-radius:var(--club-card-radius);container:registration / inline-size}
  .registration-card h2{font-size:clamp(23px,2vw,30px);margin:0 0 5px}
  .registration-card h3{font-size:22px;margin:8px 0}
  .registration-card>form>div>p{font-size:16px;line-height:1.55;color:var(--lf-color-muted,#a1a1aa);margin:4px 0 22px}
  .academy-registration .registration-card label {font-size:16px;line-height:1.4}
  .academy-registration .registration-card :is(input:not([type=checkbox],[type=radio]),select,textarea) {font-size:16px}
  .registration-card :is(input,textarea,select)[aria-invalid=true]{outline:2px solid var(--lf-feedback-error,#ffb7b7)}
  .registration-card small[role=alert],.registration-card input[aria-invalid=true]+small {
    display:block;margin-block-start:5px;font-size:14px;color:var(--lf-feedback-error,#ffb7b7);
  }
  .registration-card :is(input[type=checkbox],input[type=radio]){width:18px;min-width:18px;height:18px;min-height:18px;margin:0;padding:0;flex-shrink:0;accent-color:var(--public-gold)}
  .registration-fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}
  .registration-full{grid-column:1/-1}
  .registration-fields label{display:block;min-width:0}
  .registration-fields :is(input,select){display:block}
  .registration-choice-card{margin:12px 0;padding:12px;border:1px solid var(--lf-color-border,#333333);background:var(--lf-color-bg,#0d0d0d);border-radius:7px;display:flex;flex-wrap:wrap;gap:10px}
  .registration-choice-card legend{font-weight:700;color:var(--lf-color-text,#ffffff);padding:0 8px}
  .registration-choice-card label,.registration-consents label,.registration-payment label{display:inline-flex;align-items:center;gap:10px;line-height:1.5;color:var(--lf-color-text,#ececec)}
  .registration-choice-card textarea{width:100%;min-height:88px;padding:12px;border:1px solid var(--lf-color-border,#555555);background:var(--lf-color-bg,#101010);color:var(--lf-color-text,white)}
  .registration-player-heading,.registration-subheading{font-size:17px!important;color:var(--public-gold);margin:12px 0!important}
  .registration-hint{min-width:0;font-size:13px;color:var(--lf-color-muted,#b1b1b1);margin:0}
  .registration-hint summary{cursor:pointer;width:fit-content;max-width:100%;min-height:44px;color:var(--public-gold);padding:8px 0;line-height:1.5}
  .registration-hint p{margin:6px 0 0;padding:12px;border-left:2px solid var(--public-gold);line-height:1.65;overflow-wrap:anywhere}
  .registration-medical-player{display:grid;gap:16px;min-width:0;margin:20px 0}
  .registration-medical-player .registration-medical-child{margin:0;font-size:18px}
  .registration-medical-question{margin:0;min-width:0;width:100%;box-sizing:border-box;display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px;padding:18px}
  .registration-medical-question>label:not(.registration-medical-detail){min-height:44px;padding:10px 12px;border:1px solid var(--lf-color-border,#555555);border-radius:8px;cursor:pointer}
  .registration-medical-question>label:not(.registration-medical-detail):has(input:checked){border-color:var(--public-gold)}
  .registration-medical-question .registration-medical-detail{grid-column:1/-1;display:grid;gap:8px;min-width:0;align-items:stretch}
  .registration-medical-detail textarea{display:block;width:100%;max-width:100%;min-width:0;min-height:120px;box-sizing:border-box;resize:vertical;border-radius:8px;line-height:1.5}
  .registration-consents{display:grid;gap:18px;border:0;padding:0;min-width:0}
  .registration-consent-section{border:1px solid var(--lf-color-border,#414141);border-radius:12px;padding:clamp(14px,2.4vw,24px);background:var(--lf-color-surface,#171717);display:grid;gap:0;min-width:0}
  .registration-consent-heading{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;margin-bottom:12px}
  .registration-consent-heading h3{margin:0;font-size:18px}
  .registration-consent-heading>span{font-size:12px;color:var(--lf-color-muted,#aaaaaa)}
  .registration-consents .registration-consent-row{display:grid;grid-template-columns:22px minmax(0,1fr);align-items:start;gap:12px;padding:15px 0;border-top:1px solid var(--lf-color-border,#383838);cursor:pointer}
  .registration-consent-row input{margin:3px 0 0}
  .registration-consent-row>span{color:inherit;line-height:1.6;overflow-wrap:anywhere}
  .registration-media-choice{border:0;padding:8px 0 0;min-width:0;margin:0}
  .registration-media-choice legend{font-size:14px;line-height:1.6}
  .registration-media-options{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;margin:12px 0}
  .registration-media-options label{border:1px solid var(--lf-color-border,#555555);border-radius:8px;padding:12px;min-height:44px;cursor:pointer}
  .registration-media-options label:has(input:checked){border-color:var(--public-gold)}
  .registration-consent-section .registration-consent-channels{padding:10px 0 16px 34px}
  .registration-consent-section .registration-notice{margin:8px 0 0;line-height:1.6}
  .required-mark{color:var(--public-gold)}
  .registration-consent-channels,.registration-payment{display:flex;gap:18px;flex-wrap:wrap}
  .registration-notice{font-size:13px;color:var(--lf-color-muted,#b1b1b1)}
  .registration-card a:not(.public-button){text-decoration:underline;text-underline-offset:3px;color:var(--public-gold)}
  .registration-signature-label{display:block;margin:18px 0 8px}
  .registration-signature{display:block;width:100%;height:150px;max-width:100%;background:var(--lf-color-bg,#0d0d0d);border:1px solid var(--lf-color-border,#535353);touch-action:none;cursor:crosshair;border-radius:7px}
  .registration-clear{color:var(--public-gold);font-size:13px;margin-top:8px}
  .registration-errors{border-left:3px solid var(--lf-color-accent,#eaaa38);padding:12px;margin:18px 0;background:var(--lf-color-surface,#291e0d);color:var(--lf-color-accent,#ffe5b9)}
  .registration-actions{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:12px;margin-top:28px;padding-top:20px;border-top:1px solid var(--lf-color-border,#313131)}
  .registration-actions a,.registration-clear,.registration-hint summary,.registration-consent-channels label {min-height:44px;align-content:center}
  .registration-actions .public-button {margin-inline-start:auto}
  .registration-actions button:not(.public-button){color:var(--lf-color-text,#eeeeee);min-height:44px}
  .registration-card :is(.registration-payment,.registration-koa){min-width:0;gap:10px}
  .registration-card :is(.registration-payment,.registration-koa) label {
    min-height:44px;padding:8px 12px;border:1px solid var(--lf-color-border);cursor:pointer;
  }
  .registration-card :is(.registration-payment,.registration-koa) label:has(input:checked) {
    border-color:var(--public-gold);background:color-mix(in srgb,var(--public-gold) 8%,transparent);
  }
  .registration-child-documents{display:flex;flex-direction:column;align-items:flex-start;
    gap:12px;padding:clamp(15px,2vw,22px);margin:16px 0;border:1px solid var(--lf-color-border,#695127);
    border-radius:10px;background:linear-gradient(135deg,var(--lf-color-surface,#211a0c),var(--lf-color-bg,#101010))}
  .registration-child-documents h3{margin:0;font-size:20px;color:var(--public-gold)}
  .registration-child-documents>p{margin:0;color:var(--lf-color-muted,#d5d5d5);font-size:15px;line-height:1.55}
  .registration-child-documents>label{display:flex;align-items:center;gap:10px;min-height:44px}
  .registration-child-documents .registration-document-file{width:100%;align-items:stretch;flex-direction:column}
  .registration-child-documents input[type=file]{width:100%;min-height:48px;padding:11px;
    border:1px solid var(--lf-color-border,#6e6250);border-radius:7px;background:var(--lf-color-bg,#0d0d0d);color:var(--lf-color-text,white)}
  .registration-doc-error{color:var(--lf-feedback-error,#ffb7b7)}
  .registration-doc-success{color:var(--lf-feedback-success,#b9ebc8)}
  .registration-child{margin:22px 0;border:1px solid var(--lf-color-border,#49402a);border-radius:12px;padding:clamp(16px,3vw,26px);background:linear-gradient(145deg,var(--lf-color-surface,#171510),var(--lf-color-bg,#0e0e0e))}
  .registration-child-head{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:12px;margin-bottom:18px}
  .registration-child-head h3{margin:0}
  .registration-child-head button{color:var(--public-gold);padding:10px 12px;min-height:44px;border:1px solid var(--lf-color-border,#77602f);border-radius:6px}
  .registration-add-child{display:flex;align-items:center;justify-content:center;gap:8px;min-height:52px;width:100%;margin:18px 0;padding:12px 18px;border:1px dashed var(--public-gold);border-radius:9px;background:var(--lf-color-surface,#241d0d);color:var(--public-gold);font-weight:800;cursor:pointer}
  .registration-add-child:hover,.registration-add-child:focus-visible{background:color-mix(in srgb,var(--lf-color-accent,#f6bb38) 12%,var(--lf-color-bg,#35270e));outline-offset:3px}
  .registration-note,.registration-family-note{font-size:13px;line-height:1.65;color:var(--lf-color-muted,#d4cbb4)}
  .registration-koa{display:flex;flex-wrap:wrap;align-items:center;gap:14px;border:1px solid var(--lf-color-border,#65502e);border-radius:9px;padding:16px;margin:16px 0}
  .registration-koa legend{padding:0 8px;font-weight:700;color:var(--public-gold)}
  .registration-koa label{display:inline-flex;align-items:center;gap:8px;min-height:44px}
  .registration-koa>p{width:100%;margin:0}
  .registration-medical-child{margin:20px 0 12px;padding:12px 16px;border-left:4px solid var(--public-gold);background:var(--lf-color-surface,#191710)}
  .registration-costs{padding:clamp(16px,3vw,26px);background:var(--lf-color-surface,#121212);border:1px solid var(--lf-color-border,#59451e);border-radius:12px;margin:24px 0}
  .registration-costs h3{margin:0 0 18px}
  .registration-costs>p[role=alert]{color:var(--public-gold);font-size:16px;margin:0 0 16px}
  .registration-costs>div{display:flex;justify-content:space-between;align-items:flex-start;gap:16px;padding:11px 0;border-bottom:1px solid var(--lf-color-border,#303030)}
  .registration-costs strong{font-variant-numeric:tabular-nums;white-space:nowrap}
  .registration-costs .registration-total{border-top:2px solid var(--public-gold);border-bottom:0;margin-top:10px;font-weight:800}
  .registration-costs .registration-total strong{color:var(--public-gold);font-size:24px}
  .registration-costs>p{margin:15px 0 0;color:var(--lf-color-muted,#bfbfbf);font-size:13px;line-height:1.6}
  .registration-card input:focus-visible,.registration-card select:focus-visible,
  .registration-card textarea:focus-visible{outline:2px solid var(--public-gold);outline-offset:2px}
  .academy-registration .registration-success {
    max-width:680px;margin:clamp(20px,5vw,76px) auto;text-align:start;
    border-block-start:4px solid var(--public-gold);
  }
  .registration-success h1{font:italic 800 clamp(32px,4vw,48px)/1.1 var(--club-display)}
  .academy-registration .registration-success p {margin:16px 0;font-size:17px;line-height:1.5}
  .registration-success .registration-receipt {
    padding:14px 18px;background:var(--lf-color-bg);border:1px dashed var(--lf-color-border);
  }
  .registration-receipt strong {display:block;color:var(--public-gold);overflow-wrap:anywhere;user-select:all;font-size:15px;line-height:1.55}
  .academy-registration .registration-success .registration-doc-error {color:var(--lf-feedback-error,#ffb7b7)}
  .academy-registration .registration-success .registration-doc-success {color:var(--lf-feedback-success,#b9ebc8)}
  @container registration (min-width:780px){
    .registration-fields{grid-template-columns:repeat(4,minmax(0,1fr))}
    .registration-fields>.registration-wide-field{grid-column:span 2}
    .registration-fields>.registration-compact-field{grid-column:auto}
    .registration-medical-player{grid-template-columns:repeat(3,minmax(0,1fr));align-items:start}
    .registration-medical-child{grid-column:1/-1}
    .registration-medical-question{gap:8px;padding:12px}
    .registration-medical-question>label:not(.registration-medical-detail){gap:6px;padding:8px}
    .registration-consents{grid-template-columns:repeat(2,minmax(0,1fr));align-items:start}
    .registration-consent-section:last-child{grid-column:1/-1}
  }
  @media(max-width:600px){
    .registration-fields{grid-template-columns:1fr}
    .registration-actions .public-button{font-size:15px;padding-inline:14px}
    .academy-registration .registration-card {padding:16px}
    .registration-child,.registration-child-documents,.registration-koa,.registration-consent-section {padding:12px}
    .registration-preparation p {font-size:15px}
  }
</style>
