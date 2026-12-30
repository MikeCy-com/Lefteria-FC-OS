<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import {getContext,untrack} from 'svelte';
  import AdminTrainingDrillBuilder from './AdminTrainingDrillBuilder.svelte';
  import AdminTrainingSeriesPanel from './AdminTrainingSeriesPanel.svelte';
  import {methodologyHref,methodologyAges,groupMethodologyAge,selectedMethodology,methodTheme,applyMethodTheme,recommendedMinutes,coachingMethod,type MethodologyAge} from './coaching-methodology.ts';
  import IconAction from '../public/IconAction.svelte';
  import RecordActions from '../public/RecordActions.svelte';
  import {browser} from '$app/env';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {validTrainingPlanPage,validTrainingPlanForm,matchingTrainingPlanWrite,matchingTrainingMetadata,emptyTrainingMetadata,
    validTrainingPlanApprovals,validTrainingPlanApprovalResult,
    validTrainingDistributionPreview,validTrainingPublicationsPage,
    validPublishedTrainingResult,validTrainingCancellationResult,validTrainingSubmission,trainingWorkflowRows,type TrainingWorkflowStatus}
    from './academy-training-plans.ts';
  import type {TrainingPlanDraft,TrainingPlanForm,TrainingDistributionPreview,
    TrainingPublicationRecord} from './academy-training-plans.ts';

  let {groupId,groupName='',from,to,actor,allowed,canWrite,coachMode=false,onTaskChange,onSeriesWrite}:{
    groupId:string;groupName?:string;from:string;to:string;actor:string;
    allowed:boolean;canWrite:boolean;coachMode?:boolean;onTaskChange?:(busy:boolean)=>void;onSeriesWrite?:(active:boolean)=>void;
  }=$props();
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const org='lefteria_fc_academy';
  const canManage=$derived(canWrite&&!coachMode);
  let submitTarget=$state<string|null>(null);
  function deliveryEditable(plan:TrainingPlanDraft){return allowed&&canWrite&&(!coachMode||plan.day>=from&&plan.day<=to)&&plan.status==='draft'&&!publicationRows.find(p=>p.id===plan.id)?.is_cancelled&&plan.day>=new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date());}
  function coachEditable(plan:TrainingPlanDraft){return !coachMode||(!approvedIds.includes(plan.id)&&!publishedIds.includes(plan.id));}
  let rows=$state<TrainingPlanDraft[]>([]);
  let loading=$state(false),saving=$state(false);
  let approvedIds=$state<string[]>([]),publishedIds=$state<string[]>([]);
  let publicationRows=$state<TrainingPublicationRecord[]>([]);
  let workflowFilter=$state<TrainingWorkflowStatus|'all'>('all'),trainingSearch=$state('');
  const workflow=$derived(trainingWorkflowRows(rows,approvedIds,publicationRows,workflowFilter,trainingSearch));
  const workflowTabs:{id:TrainingWorkflowStatus|'all';label:string}[]=[
    {id:'all',label:'Όλες'},{id:'draft',label:'Πρόχειρα'},{id:'submitted',label:'Για έγκριση'},
    {id:'approved',label:'Για δημοσίευση'},{id:'published',label:'Δημοσιευμένες'},
    {id:'cancelled',label:'Ακυρωμένες'},{id:'archived',label:'Αρχείο'}];
  const workflowLabels:Record<TrainingWorkflowStatus,string>={draft:'Πρόχειρο · αναμένει έγκριση',
    submitted:'Υποβλήθηκε για έγκριση',approved:'Εγκρίθηκε · Αναμένει δημοσίευση',
    published:'Δημοσιευμένο στο ημερολόγιο',cancelled:'Ακυρώθηκε στο ημερολόγιο',archived:'Αρχειοθετημένο'};
  let cancellationTarget=$state<TrainingPlanDraft|null>(null);
  let cancellationReason=$state(''),cancellationConfirmed=$state(false);
  let reviewConfirmed=$state<string|null>(null),publishConfirmed=$state(false);
  const reviewKey=(plan:TrainingPlanDraft)=>`${plan.id}:${plan.version}`;
  let drillReviewMode=$state(false);
  let preview=$state<TrainingDistributionPreview|null>(null),previewing=$state(false);
  let error=$state(''),notice=$state(''),refreshNonce=$state(0);
  let editing=$state<TrainingPlanDraft|null>(null);
  let editorOpen=$state(false),seriesOpen=$state(false);
  let drillTarget=$state<TrainingPlanDraft|null>(null);
  let loadFailed=$state(false);
  const taskOpen=$derived(editorOpen||seriesOpen||!!drillTarget||!!preview||!!cancellationTarget);
  $effect(()=>{
    onTaskChange?.(taskOpen||saving||previewing);
    return ()=>onTaskChange?.(false);
  });
  let archiveConfirmed=$state(false);
  let themeText=$state('');
  let methodAge=$state<MethodologyAge|''>('');
  const method=$derived(coachingMethod(methodAge));
  function updateThemes(value:string){themeText=value;form.themes=value.split(',').map(t=>t.trim()).filter(Boolean);}
  function applyMethod(){
    if(!method||!methodAge||!allowed||!canWrite||saving)return;
    const themes=applyMethodTheme(form.themes??[],methodAge);
    if(!themes){error='Υπάρχουν ήδη 12 θέματα. Αφαιρέστε ένα πριν προσθέσετε το πρότυπο.';return;}
    form.themes=themes;themeText=themes.join(', ');
    const duration=recommendedMinutes(methodAge);if(duration!==null)form.duration_minutes=duration;
    error='';
  }
  let form=$state<TrainingPlanForm>({
    day:from,start_time:'17:00',duration_minutes:75,
    title:'',location:'',notes:'',...emptyTrainingMetadata()
  });
  const methodApplied=$derived(selectedMethodology(form.themes)===methodAge&&!!methodAge);
  function reset(){
    themeText='';editing=null;editorOpen=false;archiveConfirmed=false;reviewConfirmed=null;
    publishConfirmed=false;preview=null;notice='';error='';
    cancellationTarget=null;cancellationConfirmed=false;cancellationReason='';
    const age=groupMethodologyAge(groupName);methodAge=age??'';
    form={day:from,start_time:'17:00',duration_minutes:age?recommendedMinutes(age)??75:75,
      title:'',location:'',notes:'',...emptyTrainingMetadata()};
  }
  function edit(row:TrainingPlanDraft){
    if(row.status!=='draft'||!coachEditable(row))return;
    reviewConfirmed=null;
    editing=row;editorOpen=true;seriesOpen=false;archiveConfirmed=false;notice='';error='';
    form={day:row.day,start_time:row.start_time,
      duration_minutes:row.duration_minutes,title:row.title,
      location:row.location,notes:row.notes,intensity:row.intensity??'',arrival_time:row.arrival_time??'',themes:[...(row.themes??[])]};
    themeText=form.themes?.join(', ')??'';
    methodAge=selectedMethodology(row.themes)??groupMethodologyAge(groupName)??'';
  }
  const base='/api/admin/academy/training/plans';
  const ownerQuery='organization_id='+org;
  const validCancellationReason=$derived(
    cancellationReason.length>=8&&cancellationReason.length<=500&&
    cancellationReason.trim()===cancellationReason&&
    !/[\x00-\x1f\x7f]/.test(cancellationReason)
  );

  $effect(()=>{
    const scope=actor+':'+groupId+':'+from+':'+to;
    const valid=allowed&&!!actor&&!!groupId&&!!from&&!!to;
    void refreshNonce;void scope;
    loadFailed=false;
    submitTarget=null;rows=[];approvedIds=[];publishedIds=[];publicationRows=[];
    cancellationTarget=null;cancellationReason='';cancellationConfirmed=false;
    preview=null;editing=null;drillTarget=null;
    archiveConfirmed=false;reviewConfirmed=null;publishConfirmed=false;notice='';error='';
    if(!browser||!valid)return;
    const controller=new AbortController();
    loading=true;
    untrack(()=>{void(async()=>{
      try{
        const params=new URLSearchParams({
          organization_id:org,group_id:groupId,start:from,end:to
        });
        const response=await fetch(base+'?'+params,{
          credentials:'same-origin',cache:'no-store',
          headers:{Accept:'application/json'},signal:controller.signal
        });
        if(controller.signal.aborted)return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');
        }
        if(!response.ok)throw Error('Δεν φορτώθηκαν τα προσωπικά πρόχειρα προπονήσεων.');
        const raw:unknown=await response.json();
        if(!validTrainingPlanPage(raw,groupId,from,to))
          throw Error('Μη επαληθευμένη λίστα προγραμματισμένων προπονήσεων.');
        const approvalResponse=await fetch(base+'/approvals?'+params,{
          credentials:'same-origin',cache:'no-store',
          headers:{Accept:'application/json'},signal:controller.signal
        });
        if(controller.signal.aborted)return;
        if(approvalResponse.status===401||approvalResponse.status===403){
          void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');
        }
        if(!approvalResponse.ok)throw Error('Δεν επιβεβαιώθηκαν οι εγκρίσεις προπονήσεων.');
        const approvals:unknown=await approvalResponse.json();
        if(!validTrainingPlanApprovals(approvals,groupId,from,to,raw.plans))
          throw Error('Μη επαληθευμένες εγκρίσεις προπονήσεων.');
        const publicationResponse=await fetch(base+'/publications?'+params,{
          credentials:'same-origin',cache:'no-store',
          headers:{Accept:'application/json'},signal:controller.signal
        });
        if(controller.signal.aborted)return;
        if(publicationResponse.status===401||publicationResponse.status===403){
          void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');
        }
        if(!publicationResponse.ok)throw Error('Δεν επιβεβαιώθηκε η δημοσίευση προπονήσεων.');
        const published:unknown=await publicationResponse.json();
        if(!validTrainingPublicationsPage(published,groupId,from,to,raw.plans))
          throw Error('Μη επαληθευμένη κατάσταση δημοσίευσης.');
        if(!controller.signal.aborted){
          rows=raw.plans;
          approvedIds=approvals.approvals.map(p=>p.id);
          publishedIds=published.publications.map(p=>p.id);
          publicationRows=published.publications;
        }
      }catch(e){
        if(!controller.signal.aborted){
          loadFailed=true;
          error=e instanceof Error?e.message:'Σφάλμα φόρτωσης προπονήσεων.';
        }
      }finally{if(!controller.signal.aborted)loading=false;}
    })();});
    return()=>controller.abort();
  });

  async function cancelPublished(plan:TrainingPlanDraft){
    if(!browser||!canManage||drillTarget||loading||saving||!cancellationConfirmed||
      !validCancellationReason||cancellationTarget?.id!==plan.id||
      !publishedIds.includes(plan.id)||
      publicationRows.find(row=>row.id===plan.id)?.is_cancelled)return;
    const owner=actor,group=groupId,period=from+':'+to;
    const reason=cancellationReason;
    saving=true;error='';notice='';
    try{
      const response=await fetch(
        base+'/'+encodeURIComponent(plan.id)+'/cancel?'+ownerQuery,{
          method:'POST',credentials:'same-origin',cache:'no-store',
          headers:{'Content-Type':'application/json','Accept':'application/json',
            'X-Lefteria-Admin':'1'},
          body:JSON.stringify({expected_version:plan.version,
            reason,confirm_cancellation:true})
        });
      if(owner!==actor||group!==groupId||period!==from+':'+to||
        !allowed||!canWrite)return;
      if(response.status===401||response.status===403){
        void auth.bootstrap();throw Error('Η εξουσιοδότηση άλλαξε.');
      }
      if(response.status===409){
        refreshNonce++;throw Error('Η προπόνηση έχει ήδη ακυρωθεί ή άλλαξε η έκδοση.');
      }
      if(!response.ok)throw Error('Η ακύρωση δεν καταχωρήθηκε.');
      const raw:unknown=await response.json();
      if(!validTrainingCancellationResult(raw,plan,reason))
        throw Error('Η απόκριση ακύρωσης δεν επαληθεύτηκε.');
      cancellationTarget=null;cancellationReason='';cancellationConfirmed=false;
      notice='Η δημοσιευμένη προπόνηση ακυρώθηκε στο ημερολόγιο του τμήματος. Δεν στάλθηκαν αυτόματες ειδοποιήσεις.';
      refreshNonce++;
    }catch(e){error=e instanceof Error?e.message:'Η ακύρωση απέτυχε.';}
    finally{saving=false;}
  }

  async function publish(plan:TrainingPlanDraft){
    if(!browser||!canManage||drillTarget||typeof plan.drill_count!=='number'||loading||saving||previewing||!publishConfirmed||
      !preview||preview.id!==plan.id||preview.version!==plan.version||
      preview.eligible_player_count<1||!approvedIds.includes(plan.id)||
      publishedIds.includes(plan.id)||plan.status!=='draft')return;
    const owner=actor,group=groupId,period=from+':'+to;
    saving=true;error='';notice='';
    try{
      const response=await fetch(
        base+'/'+encodeURIComponent(plan.id)+'/publish?'+ownerQuery,{
          method:'POST',credentials:'same-origin',cache:'no-store',
          headers:{'Content-Type':'application/json','Accept':'application/json',
            'X-Lefteria-Admin':'1'},
          body:JSON.stringify({expected_version:plan.version,
            confirm_publication:true})
        });
      if(owner!==actor||group!==groupId||period!==from+':'+to||
        !allowed||!canWrite)return;
      if(response.status===401||response.status===403){
        void auth.bootstrap();throw Error('Η εξουσιοδότηση άλλαξε.');
      }
      if(response.status===409){
        refreshNonce++;throw Error('Η έγκριση άλλαξε ή η προπόνηση έχει ήδη δημοσιευτεί.');
      }
      if(!response.ok)throw Error('Δεν ολοκληρώθηκε η δημοσίευση προπόνησης.');
      const raw:unknown=await response.json();
      if(owner!==actor||group!==groupId||period!==from+':'+to||!allowed||!canWrite)return;
      if(!validPublishedTrainingResult(raw,plan))
        throw Error('Η απόκριση δημοσίευσης δεν επαληθεύτηκε.');
      preview=null;publishConfirmed=false;
      notice='Η προπόνηση δημοσιεύτηκε στο επίσημο ημερολόγιο του τμήματος. Δεν στάλθηκαν ειδοποιήσεις.';
      refreshNonce++;
    }catch(e){error=e instanceof Error?e.message:'Η δημοσίευση απέτυχε.';}
    finally{saving=false;}
  }

  async function inspect(plan:TrainingPlanDraft){
    if(!browser||!allowed||coachMode||drillTarget||typeof plan.drill_count!=='number'||loading||saving||previewing||
      !approvedIds.includes(plan.id)||plan.status!=='draft')return;
    const owner=actor,group=groupId,period=from+':'+to;
    previewing=true;preview=null;publishConfirmed=false;error='';
    try{
      const params=new URLSearchParams({organization_id:org,
        version:String(plan.version)});
      const response=await fetch(
        base+'/'+encodeURIComponent(plan.id)+'/publication-preview?'+params,{
          credentials:'same-origin',cache:'no-store',
          headers:{Accept:'application/json'}
        });
      if(owner!==actor||group!==groupId||period!==from+':'+to||!allowed)return;
      if(response.status===401||response.status===403){
        void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');
      }
      if(response.status===409){
        refreshNonce++;throw Error('Η έγκριση δεν αφορά πια αυτή την έκδοση.');
      }
      if(!response.ok)throw Error('Η προεπισκόπηση δεν είναι διαθέσιμη.');
      const raw:unknown=await response.json();
      if(owner!==actor||group!==groupId||period!==from+':'+to||!allowed)return;
      if(!validTrainingDistributionPreview(raw,plan))
        throw Error('Η προεπισκόπηση δεν επαληθεύτηκε.');
      preview=raw;
    }catch(e){error=e instanceof Error?e.message:'Σφάλμα προεπισκόπησης.';}
    finally{previewing=false;}
  }

  async function approve(plan:TrainingPlanDraft){
    if(!browser||!allowed||!canManage||drillTarget||loading||saving||reviewConfirmed!==reviewKey(plan)||
      approvedIds.includes(plan.id)||publishedIds.includes(plan.id)||
      plan.status!=='draft'||!rows.some(row=>row.id===plan.id&&row.version===plan.version&&row.status==='draft'))return;
    const owner=actor,group=groupId,period=from+':'+to;
    reviewConfirmed=null;
    saving=true;error='';notice='';
    try{
      const response=await fetch(
        base+'/'+encodeURIComponent(plan.id)+'/approve?'+ownerQuery,{
          method:'POST',credentials:'same-origin',cache:'no-store',
          headers:{'Content-Type':'application/json','Accept':'application/json',
            'X-Lefteria-Admin':'1'},
          body:JSON.stringify({expected_version:plan.version,
            confirm_human_review:true})
        });
      if(owner!==actor||group!==groupId||period!==from+':'+to||
        !allowed||!canWrite)return;
      if(response.status===401||response.status===403){
        void auth.bootstrap();throw Error('Η εξουσιοδότηση άλλαξε.');
      }
      if(response.status===409){
        refreshNonce++;throw Error('Το πρόχειρο άλλαξε ή εγκρίθηκε. Ελέγξτε τη νέα έκδοση.');
      }
      if(!response.ok)throw Error('Δεν εγκρίθηκε το πρόχειρο.');
      const raw:unknown=await response.json();
      if(owner!==actor||group!==groupId||period!==from+':'+to||!allowed||!canWrite)return;
      if(!validTrainingPlanApprovalResult(raw,plan))
        throw Error('Η έγκριση δεν επαληθεύτηκε.');
      reviewConfirmed=null;
      notice='Η συγκεκριμένη έκδοση εγκρίθηκε από άνθρωπο. ΔΕΝ δημοσιεύτηκε.';
      refreshNonce++;
    }catch(e){error=e instanceof Error?e.message:'Δεν εγκρίθηκε το πρόχειρο.';}
    finally{saving=false;}
  }

  async function submit(plan:TrainingPlanDraft){
    if(!browser||!allowed||!coachMode||!canWrite||saving||loading||drillTarget||submitTarget!==reviewKey(plan)||
      plan.status!=='draft'||!coachEditable(plan)||plan.delivery_complete!==true||plan.submitted_version===plan.version||
      !rows.some(row=>row.id===plan.id&&row.version===plan.version))return;
    const owner=actor,group=groupId,period=from+':'+to;
    submitTarget=null;saving=true;error='';
    try{
      const params=new URLSearchParams({organization_id:org,group_id:group});
      const response=await fetch(base+'/'+encodeURIComponent(plan.id)+'/submit?'+params,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json',Accept:'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({expected_version:plan.version,confirm_submission:true})});
      if(owner!==actor||group!==groupId||period!==from+':'+to||!allowed||!coachMode)return;
      if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Η εξουσιοδότηση άλλαξε.');}
      if(!response.ok)throw Error('Η υποβολή δεν επιβεβαιώθηκε. Ανανεώστε τη λίστα.');
      const raw:unknown=await response.json();
      if(owner!==actor||group!==groupId||period!==from+':'+to||!allowed||!coachMode)return;
      if(!validTrainingSubmission(raw,plan))throw Error('Η απόκριση υποβολής δεν επαληθεύτηκε.');
      refreshNonce++;
    }catch(e){if(owner===actor&&group===groupId&&period===from+':'+to){error=e instanceof Error?e.message:'Αποτυχία υποβολής.';}}
    finally{if(owner===actor&&group===groupId&&period===from+':'+to)saving=false;}
  }
  async function save(archive=false){
    if(!browser||!canWrite||drillTarget||saving||loading||!validTrainingPlanForm(form)||
      form.day<from||form.day>to||form.duration_minutes<20||
      (coachMode&&(archive||(editing&&!coachEditable(editing))))||
      archive&&(!editing||!archiveConfirmed))return;
    const current=editing,expected=current?.version??0;
    const owner=actor,group=groupId,period=from+':'+to;
    const url=current?base+'/'+encodeURIComponent(current.id)+'?'+ownerQuery
      :base+'?'+ownerQuery;
    const body={
      group_id:group,day:form.day,start_time:form.start_time,
      duration_minutes:form.duration_minutes,title:form.title.trim(),
      location:form.location,notes:form.notes,intensity:form.intensity,arrival_time:form.arrival_time,themes:form.themes ? [...form.themes] : undefined,
      expected_version:expected,archive
    };
    saving=true;error='';notice='';
    try{
      const response=await fetch(url,{
        method:current?'PUT':'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','Accept':'application/json',
          'X-Lefteria-Admin':'1'},
        body:JSON.stringify(body)
      });
      if(owner!==actor||group!==groupId||period!==from+':'+to||
        !allowed||!canWrite)return;
      if(response.status===401||response.status===403){
        void auth.bootstrap();throw Error('Η συνεδρία ή τα δικαιώματα άλλαξαν.');
      }
      if(response.status===409){
        refreshNonce++;throw Error('Η ώρα συγκρούεται με άλλο ενεργό πρόχειρο του τμήματος ή άλλαξε η έκδοση. Ελέγξτε το πρόγραμμα και δοκιμάστε ξανά.');
      }
      if(!response.ok)throw Error('Η αλλαγή δεν αποθηκεύτηκε. Δεν έγινε δημοσίευση.');
      const payload:unknown=await response.json();
      if(!matchingTrainingPlanWrite(payload,group,current?.id,
        expected+1,archive?'archived':'draft')||!matchingTrainingMetadata(payload,body))
        throw Error('Δεν επαληθεύτηκε η ενημερωμένη έκδοση.');
      reset();
      notice=archive?'Το πρόχειρο αρχειοθετήθηκε. Δεν δημοσιεύτηκε.'
        :'Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Δεν εμφανίζεται σε γονείς ή αθλητές.';
      refreshNonce++;
    }catch(e){error=e instanceof Error?e.message:'Η αλλαγή δεν αποθηκεύτηκε.';}
    finally{saving=false;}
  }
</script>

<section class="plan-drafts" aria-labelledby="training-plan-heading" data-testid="academy-private-training-plans">
  <header class="plan-header">
    <div class="admin-with-hint"><h2 id="training-plan-heading">Πλάνα προπόνησης</h2>
      {#if !taskOpen}<ContextHint label="Έγκριση προπονήσεων" text="Τα πρόχειρα είναι ιδιωτικά μέχρι την έγκριση και δημοσίευση. Η ακύρωση δεν αποστέλλει αυτόματη ειδοποίηση."/>{/if}
    </div>
    {#if allowed}<a class="admin-secondary" href={methodologyHref}>Προπονητική μεθοδολογία</a>{/if}
    {#if !taskOpen&&!loadFailed}
    <div class="plan-toolbar">
      {#if canWrite}
        <button type="button" class="admin-primary" data-testid="admin-new-training" disabled={saving||loading||previewing} onclick={()=>{reset();editorOpen=true;seriesOpen=false;}}>+ Νέα προπόνηση</button>
      {/if}
      {#if canManage&&allowed}
        <button type="button" data-testid="admin-new-training-series" aria-expanded={seriesOpen} disabled={saving||loading||previewing} onclick={()=>{seriesOpen=!seriesOpen;editorOpen=false;editing=null;}}>+ Πρόγραμμα σεζόν</button>
      {/if}
    </div>
    {/if}
  </header>
  {#if error}<p class="plan-error" role="alert">{error}</p>{/if}
  {#if loadFailed&&!taskOpen}<button type="button" disabled={loading||saving} onclick={()=>refreshNonce++}>Δοκιμή ξανά</button>{/if}
  {#if notice}<p class="plan-notice" role="status">{notice}</p>{/if}
  {#if !taskOpen}
  {#if loading}
    <p role="status">Επαλήθευση ιδιωτικών προπονήσεων…</p>
  {:else if previewing}
    <p role="status">Επαλήθευση αποδεκτών…</p>
  {:else}
    {#if !rows.length&&!error}<p class="plan-note" role="status">Δεν υπάρχουν πλάνα για {groupName||'το επιλεγμένο τμήμα'} από {from} έως {to}.</p>{/if}
    {#if rows.length}
      <div class="workflow-toolbar" data-testid="academy-training-workflow-filters">
        <div class="workflow-tabs" role="group" aria-label="Κατάσταση προπόνησης">
          {#each workflowTabs as item (item.id)}
            <button type="button" aria-pressed={workflowFilter===item.id} disabled={saving||previewing}
              onclick={()=>{workflowFilter=item.id;}}>{item.label} <small>{workflow.counts[item.id]}</small></button>
          {/each}
        </div>
        <label>Αναζήτηση <input type="search" bind:value={trainingSearch} maxlength="120" placeholder="Τίτλος, θέμα, ημερομηνία ή γήπεδο" disabled={saving||previewing}/></label>
        <small role="status">{workflow.rows.length} / {rows.length} προπονήσεις</small>
      </div>
      {#if !workflow.rows.length}
        <p class="plan-note">Δεν υπάρχουν προπονήσεις με αυτά τα φίλτρα.</p>
        <button type="button" disabled={saving} onclick={()=>{workflowFilter='all';trainingSearch='';}}>Καθαρισμός φίλτρων</button>
      {/if}
    {/if}
    <ul class="plan-list">
      {#each workflow.rows as entry (entry.plan.id)}
        {@const plan=entry.plan}
        {@const hasDrills=allowed&&typeof plan.delivery_drill_count==='number'}
        {@const canEditDraft=canWrite&&plan.status==='draft'&&!publishedIds.includes(plan.id)&&coachEditable(plan)}
        {@const canCancelPlan=canManage&&publishedIds.includes(plan.id)&&!publicationRows.find(p=>p.id===plan.id)?.is_cancelled}
        <li class:archived={plan.status==='archived'} data-status={entry.status}>
          <div class="plan-overview">
            <time class="plan-date" datetime={plan.day+'T'+plan.start_time}>
              <strong>{plan.day.slice(8,10)}/{plan.day.slice(5,7)}</strong>
              <small>{plan.day.slice(0,4)}</small>
              <span>{plan.start_time}</span>
            </time>
            <div class="plan-description">
              <div class="plan-title-row"><h3>{plan.title}</h3><span class="workflow-status">{workflowLabels[entry.status]}</span></div>
              <dl class="plan-facts">
                <div><dt>Διάρκεια</dt><dd>{plan.duration_minutes}′</dd></div>
                {#if plan.location}<div><dt>Γήπεδο</dt><dd>{plan.location}</dd></div>{/if}
                {#if plan.arrival_time}<div><dt>Προσέλευση</dt><dd>{plan.arrival_time}</dd></div>{/if}
                {#if plan.intensity}<div><dt>Ένταση</dt><dd>{plan.intensity==='low'?'Χαμηλή':plan.intensity==='medium'?'Μέτρια':'Υψηλή'}</dd></div>{/if}
                {#if hasDrills}<div><dt>Ασκήσεις</dt><dd>{plan.delivery_drill_count}</dd></div>{/if}
              </dl>
              {#if plan.themes?.length}<ul class="plan-themes" aria-label="Θέματα προπόνησης">{#each plan.themes as theme}<li>{theme}</li>{/each}</ul>{/if}
              <small>Έκδοση {plan.version}</small>
              {#if publicationRows.find(p=>p.id===plan.id)?.is_cancelled}
                <small class="cancelled-reason" data-testid="academy-native-training-cancel-reason">Λόγος ακύρωσης: {publicationRows.find(p=>p.id===plan.id)?.cancel_reason}</small>
              {/if}
            </div>
          </div>
          {#if typeof plan.delivery_complete==='boolean'}<small class="delivery-status" class:complete={plan.delivery_complete}><strong>{plan.delivery_complete?'Πλήρες πλάνο':'Ελλιπές πλάνο'}</strong><span>Παιχνίδι {plan.delivery_game_minutes??0}/20′</span></small>{/if}
          <div class="plan-actions">
          {#if hasDrills||canCancelPlan||canEditDraft}
            <RecordActions label={'Ενέργειες προπόνησης: '+plan.title} context={[actor,$auth.session?.user.role,$auth.session?.user.permissions.join(','),org,groupId,plan.id,plan.version,entry.status,allowed,canWrite,coachMode].join(':')} disabled={saving}>
              {#snippet primary()}
                {#if hasDrills}
                  <IconAction action={deliveryEditable(plan)?'edit':'view'} label={(deliveryEditable(plan)?'Σχεδιασμός ασκήσεων':'Προβολή ασκήσεων')+' · '+plan.delivery_drill_count} aria-label={(deliveryEditable(plan)?'Σχεδιασμός ασκήσεων: ':'Προβολή ασκήσεων: ')+plan.title} type="button" disabled={saving||loading||previewing||!!drillTarget}
                    onclick={()=>{drillTarget=plan;drillReviewMode=false;editing=null;preview=null;submitTarget=null;reviewConfirmed=null;publishConfirmed=false;}}/>
                {/if}
                {#if !hasDrills&&canEditDraft}
                  <IconAction action="edit" label="Επεξεργασία προπόνησης" aria-label={'Επεξεργασία προπόνησης '+plan.title} type="button" disabled={saving||!!drillTarget} onclick={()=>edit(plan)}/>
                {/if}
              {/snippet}
              {#snippet more()}
                {#if hasDrills&&canEditDraft}
                  <button type="button" aria-label={'Επεξεργασία προπόνησης '+plan.title} disabled={saving||!!drillTarget} onclick={()=>edit(plan)}>Επεξεργασία προπόνησης</button>
                {/if}
                {#if canCancelPlan}
                  <button type="button" disabled={saving||loading}
                    onclick={()=>{cancellationTarget=plan;cancellationReason='';cancellationConfirmed=false;preview=null;}}
                    data-danger data-testid="academy-native-cancel-open">Ακύρωση δημοσιευμένης</button>
                {/if}
              {/snippet}
            </RecordActions>
          {/if}
          {#if canEditDraft}
            {#if coachMode}
              {#if plan.delivery_complete!==true}<small>Συμπληρώστε όλη τη διάρκεια και τουλάχιστον 20′ παιχνιδιού.</small>{/if}
              {#if plan.submitted_version!==plan.version}
                <label class="review-confirm"><input type="checkbox" checked={submitTarget===reviewKey(plan)}
                  disabled={saving||loading||!!drillTarget||plan.delivery_complete!==true} onchange={e=>submitTarget=e.currentTarget.checked?reviewKey(plan):null}/>
                  Έλεγξα την έκδοση {plan.version} για υποβολή.</label>
                <button type="button" disabled={saving||loading||!!drillTarget||plan.delivery_complete!==true||submitTarget!==reviewKey(plan)}
                  onclick={()=>void submit(plan)}>Υποβολή προγράμματος για έγκριση</button>
              {:else}<small>Η αλλαγή του πρόχειρου απαιτεί νέα υποβολή.</small>{/if}
            {:else if !approvedIds.includes(plan.id)}
              {#if typeof plan.drill_count==='number'&&plan.drill_count>0}
                <IconAction action="view" label="Προαιρετικός έλεγχος περίληψης μελών" aria-label={'Προαιρετικός έλεγχος περίληψης μελών: '+plan.title} type="button" disabled={saving||previewing||!!drillTarget} onclick={()=>{drillTarget=plan;drillReviewMode=true;editing=null;preview=null;reviewConfirmed=null;publishConfirmed=false;cancellationTarget=null;}}/>
              {/if}
              <label class="review-confirm"><input type="checkbox"
                checked={reviewConfirmed===reviewKey(plan)} disabled={saving||loading||!!drillTarget}
                onchange={e=>{reviewConfirmed=e.currentTarget.checked?reviewKey(plan):null;}}/>
                Εξέτασα το επίσημο πρόγραμμα αυτής της έκδοσης (όχι τις ιδιωτικές ασκήσεις).
              </label>
              <button type="button" disabled={saving||loading||!!drillTarget||reviewConfirmed!==reviewKey(plan)}
                onclick={()=>void approve(plan)}>Έγκριση προγράμματος {plan.version}</button>
            {:else}
              <IconAction action="view" label="Προεπισκόπηση αποδεκτών" aria-label={'Προεπισκόπηση αποδεκτών: '+plan.title} type="button" disabled={saving||previewing||!!drillTarget}
                onclick={()=>void inspect(plan)}/>
            {/if}
          {/if}
          </div>
        </li>
      {/each}
    </ul>
  {/if}
  {/if}
  {#if drillTarget}
    {#key actor+':'+groupId+':'+drillTarget.id+':'+drillTarget.version}
      <AdminTrainingDrillBuilder plan={drillTarget} {actor} {groupName} canWrite={drillReviewMode?canManage&&allowed:deliveryEditable(drillTarget)} reviewMode={canManage&&drillReviewMode} deliveryMode={!drillReviewMode}
        onSaved={()=>{drillTarget=null;refreshNonce++;}} onClose={()=>{drillTarget=null;refreshNonce++;}}/>
    {/key}
  {/if}
  {#if canManage&&cancellationTarget}
    <section class="training-distribution" data-testid="academy-native-cancel-panel"
      aria-label="Ακύρωση δημοσιευμένης προπόνησης">
      <h3>Ακύρωση δημοσιευμένης προπόνησης</h3>
      <p><strong>{cancellationTarget.title}</strong> · {cancellationTarget.day} {cancellationTarget.start_time}</p>
      <p class="plan-note">Ο δημόσιος λόγος θα φαίνεται στους γονείς και αθλητές του τμήματος. Οι παλιές απαντήσεις RSVP και παρουσίες διατηρούνται. Οι νέες απαντήσεις αποκλείονται. Δεν αποστέλλεται ειδοποίηση push/SMS.</p>
      <label class="cancel-reason">Δημόσιος λόγος ακύρωσης
        <textarea data-testid="academy-native-cancel-reason" bind:value={cancellationReason} maxlength="500" rows="3"
          disabled={saving} placeholder="Π.χ. Ακύρωση λόγω ακαταλληλότητας γηπέδου" />
      </label>
      <label class="review-confirm"><input type="checkbox"
        bind:checked={cancellationConfirmed} disabled={saving}/>
        Επιβεβαιώνω την ακύρωση στο ημερολόγιο του συγκεκριμένου τμήματος.
      </label>
      <button type="button" class="publish" disabled={!validCancellationReason||!cancellationConfirmed||saving}
        onclick={()=>{if(cancellationTarget)void cancelPublished(cancellationTarget);}}>
        Επιβεβαίωση ακύρωσης
      </button>
      <button type="button" disabled={saving}
        onclick={()=>{cancellationTarget=null;cancellationReason='';cancellationConfirmed=false;}}>
        Επιστροφή χωρίς ακύρωση
      </button>
    </section>
  {/if}
  {#if !coachMode&&preview}
    <section class="training-distribution" aria-label="Προεπισκόπηση αποδεκτών" data-testid="training-distribution-preview">
      <h3>Προεπισκόπηση · χωρίς δημοσίευση</h3>
      <p><strong>{preview.title}</strong> · {preview.day} {preview.start_time} · {preview.duration_minutes} λεπτά</p>
      <p>Τμήμα: {groupId} · Τοποθεσία: {preview.location||'Δεν ορίστηκε'}</p>
      {#if preview.member_summary}<h4>Εγκεκριμένη περίληψη για τα μέλη</h4><p class="member-summary">{preview.member_summary}</p>{/if}
      <p>Τρέχοντες επιλέξιμοι αθλητές: <strong>{preview.eligible_player_count}</strong></p>
      {#if preview.eligible_player_count===0}
        <p class="plan-error">Δεν υπάρχουν επιλέξιμοι αθλητές στο τμήμα.</p>
      {/if}
      <p class="plan-note">Εγκρίθηκε από άνθρωπο · Δεν δημοσιεύτηκε ακόμη. Ο αριθμός αθλητών μπορεί να αλλάξει με τις αναθέσεις.</p>
      {#if canManage&&preview.eligible_player_count>0&&!publishedIds.includes(preview.id)}
        <label class="review-confirm"><input type="checkbox"
          bind:checked={publishConfirmed} disabled={saving||previewing}/>
          Επιβεβαιώνω τη δημοσίευση στο ημερολόγιο του τμήματος. Οι γονείς και οι αθλητές θα μπορούν να τη δουν και να απαντήσουν. Δεν θα σταλούν αυτόματες ειδοποιήσεις.
        </label>
        <button class="publish" type="button"
          disabled={!publishConfirmed||saving||previewing}
          onclick={()=>{const selected=rows.find(p=>p.id===preview?.id);if(selected)void publish(selected);}}>
          Δημοσίευση αυτής της εγκεκριμένης έκδοσης
        </button>
      {/if}
      <button type="button" onclick={()=>{preview=null;publishConfirmed=false;}}>Κλείσιμο προεπισκόπησης</button>
    </section>
  {/if}
  {#if canManage && allowed && seriesOpen}
    <AdminTrainingSeriesPanel {groupId} {groupName} {actor} onWriting={onSeriesWrite} {from} {to} allowed={canManage&&allowed}
      onSaved={()=>refreshNonce++} onClose={()=>seriesOpen=false}/>
  {/if}
  {#if canWrite && editorOpen && !drillTarget}
    <form class="plan-form" onsubmit={e=>{e.preventDefault();void save();}}>
      <div class="plan-header">
        <h3>{editing?'Επεξεργασία προπόνησης':'Νέα προπόνηση'}</h3>
        <button type="button" onclick={reset} disabled={saving}>Ακύρωση</button>
      </div>
      <fieldset class="methodology-preset" data-testid="training-methodology-preset" disabled={saving}>
        <legend>Πρότυπο προπόνησης ΛΕΥΤΕΡΙΑ <ContextHint label="Πώς ορίζεται η διάρκεια;" text="Η ηλικία του τμήματος προτείνει την αρχική διάρκεια. Η επεξεργασία διατηρεί την αποθηκευμένη διάρκεια μέχρι να εφαρμόσετε πρότυπο."/></legend>
        <label>Ηλικιακή ομάδα <select bind:value={methodAge} data-testid="training-methodology-age">
          <option value="">Επιλέξτε ηλικία</option>
          {#each methodologyAges as age}<option value={age}>{age}</option>{/each}
        </select></label>
        {#if method}
          <p><strong>{method.method}</strong>{#if method.duration} · {method.duration.map(n=>n+'′').join(' / ')} · {recommendedMinutes(method.age)}′ συνολικά{/if}</p>
          <p>{method.purpose}</p>
          <button type="button" class="admin-secondary" onclick={applyMethod}>Εφαρμογή προτύπου</button>
          {#if methodApplied}<p role="status">Το πρότυπο {methodTheme(method.age)} περιλαμβάνεται στα θέματα του πρόχειρου.</p>{/if}
        {/if}
        {#if method}<small>Η εφαρμογή προσθέτει το πρότυπο στα θέματα και αλλάζει τη διάρκεια όπου ορίζεται. Δεν δημοσιεύει προπόνηση.</small>{/if}
      </fieldset>
      <div class="plan-fields">
        <label>Ημερομηνία <input type="date" bind:value={form.day} min={from} max={to} required disabled={saving}/></label>
        <label>Ώρα έναρξης <input type="time" bind:value={form.start_time} required disabled={saving}/></label>
        <label>Διάρκεια (λεπτά) <input type="number" bind:value={form.duration_minutes} min="20" max="240" step="5" required disabled={saving}/></label>
        <label>Τίτλος <input type="text" bind:value={form.title} maxlength="180" required disabled={saving}/></label>
        <label>Γήπεδο / τοποθεσία <input type="text" bind:value={form.location} maxlength="200" disabled={saving}/></label>
        <label>Ένταση <select bind:value={form.intensity} disabled={saving}><option value="">Δεν ορίστηκε</option><option value="low">Χαμηλή</option><option value="medium">Μέτρια</option><option value="high">Υψηλή</option></select></label>
        <label>Ώρα προσέλευσης <input type="time" max={form.start_time} value={form.arrival_time??''} oninput={event=>form.arrival_time=event.currentTarget.value} disabled={saving}/></label>
        <label class="full">Θέματα προπόνησης <input value={themeText} oninput={event=>updateThemes(event.currentTarget.value)} maxlength="972" placeholder="Πάσα, πρώτη επαφή, κατοχή" disabled={saving}/><small>Έως 12 θέματα, χωρισμένα με κόμμα.</small></label>
        <label class="full">Σημειώσεις σχεδιασμού <textarea bind:value={form.notes} maxlength="2000" rows="3" disabled={saving}/></label>
      </div>
      <button class="save" type="submit"
        disabled={loading||saving||!!drillTarget||!validTrainingPlanForm(form)||form.day<from||form.day>to}>
        {saving?'Αποθήκευση…':editing?'Ενημέρωση πρόχειρου':'Δημιουργία ιδιωτικού πρόχειρου'}
      </button>
    </form>
    {#if editing&&!coachMode}
      <div class="archive-actions">
        <label><input type="checkbox" bind:checked={archiveConfirmed} disabled={saving}/>
          Επιβεβαιώνω την αρχειοθέτηση του συγκεκριμένου πρόχειρου.</label>
        <button type="button" disabled={!archiveConfirmed||saving||loading}
          onclick={()=>void save(true)}>Αρχειοθέτηση · έκδοση {editing.version}</button>
      </div>
    {/if}
  {/if}
</section>

<style>
  .methodology-preset{display:grid;gap:8px;min-width:0;margin:0 0 16px;padding:12px;border:1px solid var(--admin-line);border-radius:8px}.methodology-preset legend{font-weight:700}.methodology-preset p{margin:0}.methodology-preset small{color:var(--admin-muted)}.methodology-preset button{justify-self:start}
  .plan-drafts{margin:25px 0;min-width:0;border-top:1px solid var(--admin-line);padding:20px 0;color:var(--admin-text)}
  .plan-header{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}
  .plan-toolbar{display:flex;gap:8px;flex-wrap:wrap}
  h2{font-size:22px;line-height:1.2;margin:6px 0}h3{font-size:17px;margin:0}
  .plan-note{font-size:12px;color:var(--admin-muted);line-height:1.6}
  .plan-error{color:var(--admin-error-ink)}.plan-notice{color:var(--admin-success-ink)}
  button{min-height:44px;border:1px solid var(--admin-line);border-radius:8px;background:var(--admin-elevated);color:var(--admin-accent);padding:9px 12px;cursor:pointer}
  button:disabled{opacity:.45;cursor:not-allowed}
  button:focus-visible,input:focus-visible,textarea:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:3px}
  .workflow-toolbar{display:grid;gap:10px;margin:12px 0}
  .workflow-tabs{display:flex;gap:6px;flex-wrap:wrap}
  .workflow-tabs button[aria-pressed=true]{background:var(--admin-gold);color:#111;border-color:var(--admin-accent-border)}
  .workflow-tabs small{font-variant-numeric:tabular-nums;margin-left:4px}
  .workflow-toolbar label{display:grid;gap:5px;font-size:12px;max-width:460px}
  .workflow-toolbar input{min-height:44px;background:var(--admin-surface);color:inherit;border:1px solid var(--admin-line);border-radius:7px;padding:8px;min-width:0;width:100%;box-sizing:border-box}
  .plan-list{list-style:none;margin:20px 0;padding:0;display:grid;gap:0;min-width:0}
  .plan-list>li{border-top:1px solid var(--admin-line);padding:20px 0;display:grid;gap:14px;min-width:0}
  .plan-list>li:last-child{border-bottom:1px solid var(--admin-line)}
  .plan-overview{display:grid;grid-template-columns:78px minmax(0,1fr);gap:20px;align-items:start;min-width:0}
  .plan-date{display:grid;gap:4px;padding-right:14px;border-right:1px solid var(--admin-line);text-align:center;font-variant-numeric:tabular-nums;color:var(--admin-accent)}
  .plan-date strong{font-size:22px;line-height:1.2;white-space:nowrap}.plan-date span{font-size:15px;font-weight:700;margin-top:4px}
  .plan-description{display:grid;gap:10px;min-width:0}.plan-title-row{display:flex;align-items:start;justify-content:space-between;gap:10px;flex-wrap:wrap}
  .plan-title-row h3{line-height:1.35;overflow-wrap:anywhere;flex:1 1 200px}
  .workflow-status{display:inline-flex;font-size:11px;line-height:1.5;color:var(--admin-accent);padding:4px 8px;border:1px solid var(--admin-line);border-radius:6px;max-width:100%;box-sizing:border-box}
  .plan-list>li[data-status=published] .workflow-status{border-color:var(--admin-accent-border);background:var(--admin-tint)}
  .plan-list>li[data-status=cancelled] .workflow-status{color:var(--admin-error-ink)}
  .plan-facts{display:flex;flex-wrap:wrap;gap:10px 24px;margin:0;min-width:0}.plan-facts>div{display:grid;gap:3px;min-width:0;max-width:100%}
  .plan-facts dt{color:var(--admin-muted);font-size:11px}.plan-facts dd{margin:0;font-size:13px;overflow-wrap:anywhere}
  .plan-themes{list-style:none;display:flex;gap:6px;flex-wrap:wrap;margin:0;padding:0}
  .plan-themes li{font-size:11px;color:var(--admin-muted);border:1px solid var(--admin-line);border-radius:6px;padding:3px 7px;overflow-wrap:anywhere;max-width:100%;box-sizing:border-box}
  .plan-list small{color:var(--admin-muted);font-size:11px;line-height:1.5}.plan-list .cancelled-reason{color:var(--admin-error-ink);overflow-wrap:anywhere}
  .delivery-status{display:flex;gap:12px;align-items:center;flex-wrap:wrap;padding-top:4px}.delivery-status strong{font-weight:600}.delivery-status.complete strong{color:var(--admin-accent)}
  .plan-actions{display:flex;gap:8px;align-items:center;flex-wrap:wrap;min-width:0}.plan-actions:empty{display:none}
  .plan-actions button{max-width:100%;overflow-wrap:anywhere}.plan-actions .review-confirm{flex:1 1 100%;margin:4px 0}.plan-actions>small{flex:1 1 100%}
  .archived{opacity:.65}
  .plan-form{border-top:1px solid var(--admin-line);padding-top:18px;margin-top:16px}
  .plan-fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:14px;margin:14px 0}
  .plan-fields label{display:grid;gap:6px;font-size:12px;color:var(--admin-accent)}
  .plan-fields label.full{grid-column:1/-1}
  .plan-fields input,.plan-fields textarea{min-height:44px;border:1px solid var(--admin-line);border-radius:7px;background:var(--admin-surface);color:var(--admin-text);padding:9px;font:inherit;max-width:100%;min-width:0}
  .save{border-color:var(--admin-accent-border);background:var(--admin-tint);color:var(--admin-text);font-weight:700}
  .training-distribution{border:1px solid var(--admin-accent-border);background:var(--admin-soft);border-radius:9px;padding:14px;margin:16px 0}
  .training-distribution h3{color:var(--admin-accent)}
  .training-distribution p{font-size:12px;line-height:1.6}
  .cancel-reason{display:grid;gap:8px;font-size:12px;color:var(--admin-accent)}
  .cancel-reason textarea{background:var(--admin-surface);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:7px;padding:10px;font:inherit;max-width:100%}
  .publish{background:var(--admin-tint);border-color:var(--admin-accent-border);color:var(--admin-text);font-weight:700;margin-right:8px}
  .member-summary{white-space:pre-wrap;overflow-wrap:anywhere}
  .review-confirm{display:flex;gap:9px;align-items:center;font-size:12px;margin:14px 0;color:var(--admin-accent)}
  .review-confirm input{accent-color:var(--admin-accent);min-width:18px;min-height:18px}
  .archive-actions{display:flex;gap:12px;align-items:center;flex-wrap:wrap;margin-top:15px}
  .archive-actions label{font-size:12px}.archive-actions input{accent-color:var(--admin-accent)}
  @media(max-width:650px){.plan-fields{grid-template-columns:1fr}.plan-overview{grid-template-columns:76px minmax(0,1fr);gap:12px}.plan-date{padding-right:10px}.plan-date strong{font-size:19px}.plan-title-row{gap:7px}.plan-title-row h3{flex-basis:100%}.plan-facts{gap:10px 16px}.plan-actions>button{width:100%;text-align:left}.plan-actions .review-confirm{align-items:start}.plan-actions .review-confirm input{flex:0 0 18px}}
</style>
