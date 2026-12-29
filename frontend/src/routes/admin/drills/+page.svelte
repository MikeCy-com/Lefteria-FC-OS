<script lang="ts">
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import {getContext,untrack} from 'svelte';
  import {browser} from '$app/env';
  import {beforeNavigate,goto} from '$app/navigation';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminDrillAnimation from '../../../lib/admin/AdminDrillAnimation.svelte';
  import AdminDrillPreview from '../../../lib/admin/AdminDrillPreview.svelte';
  import AdminDrillImages from '../../../lib/admin/AdminDrillImages.svelte';
  import AdminDrillContentFields from '../../../lib/admin/AdminDrillContentFields.svelte';
  import {normalizeDrillContent,validDrillCoachingContent,validDrillMediaUrl,type DrillCoachingContent} from '../../../lib/admin/drill-coaching-content.ts';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import IconAction from '../../../lib/public/IconAction.svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import {drillCategories,drillAges,drillDifficulties,type DrillDifficulty,validDrillForm,validDrill,validDrillPage,canReadDrillLibrary,
    type Drill,type DrillForm} from '../../../lib/admin/central-academy-drills.ts';
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const labels:Record<string,string>={technical:'Τεχνική',tactical:'Τακτική',physical:'Φυσική κατάσταση',
    goalkeeping:'Τερματοφύλακες',warmup:'Προθέρμανση',game:'Παιχνίδι',recovery:'Αποκατάσταση',other:'Άλλο',
    draft:'Πρόχειρο',approved:'Εγκεκριμένο',archived:'Αρχείο',beginner:'Αρχάριοι',intermediate:'Μεσαίο επίπεδο',advanced:'Προχωρημένοι'};
  const blank=():DrillForm=>({title:'',category:'technical',age_band:'all',duration_minutes:15,objective:'',instructions:''});
  const allowed=$derived($auth.status==='authenticated'&&!!$auth.session&&
    canReadDrillLibrary($auth.session.user.role,$auth.session.user.organizations)&&
    (hasAdminPermission($auth.session.user.permissions,'training:read')||
      hasAdminPermission($auth.session.user.permissions,'training:read_assigned')));
  const canWrite=$derived(allowed&&$auth.session?.user.role==='super_admin'&&
    hasAdminPermission($auth.session.user.permissions,'training:write'));
  const canPropose=$derived(allowed&&$auth.session?.user.role==='coach'&&hasAdminPermission($auth.session.user.permissions,'training:write_assigned'));
  const canSeeProposals=$derived(canPropose||canWrite);
  let view=$state<'catalogue'|'proposals'>('catalogue');
  const scope=$derived(allowed?$auth.session?.user.id+':'+$auth.session?.user.role:'');
  let search=$state(''),appliedSearch=$state(''),category=$state('all'),age=$state('any'),status=$state('approved');
  let filtersExpanded=$state(false);
  let offset=$state(0),nextOffset=$state<number|null>(null),refresh=$state(0);
  let rows=$state<Drill[]>([]),loading=$state(false),saving=$state(false),loaded=$state(false);
  let openedDetails=$state<Record<string,boolean>>({});
  let error=$state(''),writeError=$state(''),notice=$state('');
  let form=$state<DrillForm>(blank()),editing=$state<Drill|null>(null);
  let editorOpen=$state(false),coachingContent=$state<DrillCoachingContent>({});
  type EditorTab='basic'|'setup'|'coaching'|'steps'|'media'|'animation';
  let editorTab=$state<EditorTab>('basic');
  const editorTabs:{id:EditorTab;label:string}[]=[{id:'basic',label:'Στοιχεία'},{id:'setup',label:'Οργάνωση'},{id:'coaching',label:'Καθοδήγηση'},{id:'steps',label:'Βήματα & δυσκολία'},{id:'media',label:'Πολυμέσα'},{id:'animation',label:'Διάγραμμα & κίνηση'}];
  const normalizedContent=$derived(normalizeDrillContent(coachingContent));
  const contentValid=$derived(validDrillCoachingContent(normalizedContent));
  let source=$state<Drill|null>(null),proposalKind=$state<'revision'|'variant'>('variant'),difficulty=$state<DrillDifficulty>('intermediate');
  const base='/api/admin/academy/drills';
  const activeFilters=$derived(!!appliedSearch||category!=='all'||age!=='any'||(canWrite&&status!=='approved'));
  const statusLabel=$derived(!canWrite||status==='approved'?'Εγκεκριμένες':status==='draft'?'Πρόχειρες':status==='archived'?'Αρχείο':'Όλες οι καταστάσεις');
  const draftState=()=>JSON.stringify([form,coachingContent,proposalKind,difficulty]);
  let initialDraft=$state('');
  const dirty=$derived(editorOpen&&draftState()!==initialDraft);
  const confirmDiscard=()=>!dirty||window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές στην άσκηση;');
  function closeEditor(){if(!saving&&confirmDiscard()){reset();writeError='';}}
  beforeNavigate(navigation=>{
    if(!browser||!allowed||!dirty)return;
    if(navigation.willUnload||!confirmDiscard())navigation.cancel();
  });
  const selectedFilterCount=$derived(Number(category!=='all')+Number(age!=='any')+Number(canWrite&&status!=='approved'));
  const detailFields:{key:keyof DrillCoachingContent;label:string}[]=[
    {key:'setup',label:'Οργάνωση'},{key:'equipment',label:'Εξοπλισμός'},
    {key:'pitch_dimensions',label:'Διαστάσεις χώρου'},{key:'pitch_area',label:'Περιοχή γηπέδου'},
    {key:'work_rest',label:'Εργασία / ανάπαυση'},{key:'phase',label:'Φάση προπόνησης'},
    {key:'technical_principles',label:'Τεχνικές αρχές'},{key:'tactical_principles',label:'Τακτικές αρχές'},
    {key:'key_points',label:'Σημεία καθοδήγησης'},{key:'common_errors',label:'Συνηθισμένα λάθη'},
    {key:'success_criteria',label:'Κριτήρια επιτυχίας'},{key:'regressions',label:'Απλοποίηση'},
    {key:'progressions',label:'Πρόοδος'},{key:'variations',label:'Παραλλαγές'},{key:'safety',label:'Ασφάλεια'}
  ];
  function topicTags(row:Drill){return [...new Set((row.coaching_content?.topic_tags??'').split(/[,;\n]+/).map(tag=>tag.trim()).filter(Boolean))];}
  function playerLabel(row:Drill){
    const content=row.coaching_content;
    if(content?.recommended_players)return `${content.recommended_players} παίκτες`;
    if(content?.min_players&&content?.max_players)return content.min_players===content.max_players?`${content.min_players} παίκτες`:`${content.min_players}–${content.max_players} παίκτες`;
    if(content?.min_players)return `${content.min_players}+ παίκτες`;
    if(content?.max_players)return `Έως ${content.max_players} παίκτες`;
    return '';
  }
  function clearFilters(){search='';appliedSearch='';category='all';age='any';status='approved';offset=0;refresh++;}
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  $effect(()=>{
    void scope;
    untrack(()=>{view='catalogue';search='';appliedSearch='';category='all';age='any';status='approved';offset=0;filtersExpanded=false;
      form=blank();editing=null;source=null;editorOpen=false;editorTab='basic';coachingContent={};proposalKind='variant';difficulty='intermediate';notice='';writeError='';saving=false;});
  });
  $effect(()=>{
    const owner=scope,s=appliedSearch,c=category,a=age,st=canWrite?status:'approved',o=offset,proposals=view==='proposals';
    void refresh;
    rows=[];nextOffset=null;loaded=false;error='';loading=false;openedDetails={};
    untrack(()=>{if(editing){editing=null;form=blank();}});
    if(!browser||!owner||(proposals&&!canSeeProposals))return;
    const controller=new AbortController();
    loading=true;
    untrack(()=>{void(async()=>{
      try{
        const query=new URLSearchParams({search:s,category:c,age:a,status:st,offset:String(o)});
        const response=await fetch(proposals?base+'/proposals?offset='+o:base+'?'+query,{credentials:'same-origin',cache:'no-store',
          headers:{Accept:'application/json'},signal:controller.signal});
        if(controller.signal.aborted||scope!==owner)return;
        if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
        if(!response.ok)throw Error('Η βιβλιοθήκη δεν είναι διαθέσιμη.');
        const value:unknown=await response.json();
        if(controller.signal.aborted||scope!==owner)return;
        if(!validDrillPage(value,proposals?(canWrite?'draft':'all'):st,o,proposals))throw Error('Μη επαληθευμένη απόκριση βιβλιοθήκης.');
        rows=value.drills;nextOffset=value.next_offset;loaded=true;
      }catch(e){if(!controller.signal.aborted&&scope===owner)error=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
      finally{if(!controller.signal.aborted&&scope===owner)loading=false;}
    })();});
    return()=>controller.abort();
  });
  function switchView(next:'catalogue'|'proposals'){reset();view=next;offset=0;notice='';writeError='';refresh++;}
  function searchNow(){appliedSearch=search.trim();offset=0;refresh++;}
  function edit(row:Drill){
    if(!canWrite||saving||loading||row.status==='archived')return;
    editorOpen=true;editorTab='basic';coachingContent=JSON.parse(JSON.stringify(row.coaching_content??{}));
    editing=row;form={title:row.title,category:row.category,age_band:row.age_band,
      duration_minutes:row.duration_minutes,objective:row.objective,instructions:row.instructions};
    initialDraft=draftState();
    notice='';writeError='';
  }
  function reset(){editing=null;source=null;form=blank();difficulty='intermediate';coachingContent={};editorOpen=false;editorTab='basic';}
  function newDrill(){reset();initialDraft=draftState();editorOpen=true;notice='';writeError='';}
  function proposeFrom(row:Drill,kind:'revision'|'variant'){
    if(!canPropose||saving||loading||view!=='catalogue'||row.status!=='approved')return;
    editorOpen=true;editorTab='basic';source=row;proposalKind=kind;difficulty=row.difficulty??'intermediate';coachingContent=JSON.parse(JSON.stringify(row.coaching_content??{}));
    form={title:row.title,category:row.category,age_band:row.age_band,duration_minutes:row.duration_minutes,objective:row.objective,instructions:row.instructions};
    initialDraft=draftState();
    notice='';writeError='';
  }
  async function propose(){
    if(!browser||!canPropose||saving||loading||!scope||!validDrillForm(form)||!contentValid)return;
    if(!window.confirm('Υποβολή της νέας άσκησης για έλεγχο από τον διαχειριστή της κεντρικής βιβλιοθήκης;'))return;
    const owner=scope,baseDrill=source,kind=proposalKind,level=difficulty,body={...form},structured=JSON.stringify(normalizedContent);
    saving=true;notice='';writeError='';
    try{
      const response=await fetch(base+(baseDrill?'/proposals/linked':'/proposals'),{method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json',Accept:'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(baseDrill?{...body,base_drill_id:baseDrill.id,base_version:baseDrill.version,proposal_kind:kind,difficulty:level,coaching_content_json:structured}:{...body,coaching_content_json:structured})});
      if(scope!==owner||!canPropose)return;
      if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
      if(!response.ok)throw Error('Η υποβολή δεν επιβεβαιώθηκε.');
      const value:unknown=await response.json();
      if(scope!==owner||!canPropose)return;
      if(!validDrill(value,!!baseDrill)||value.status!=='draft'||value.version!==1||
        (baseDrill&&(value.base_drill_id!==baseDrill.id||value.base_version!==baseDrill.version||value.proposal_kind!==kind||value.difficulty!==level||value.applied_version!==null))||
        value.title!==body.title||value.category!==body.category||value.age_band!==body.age_band||
        value.duration_minutes!==body.duration_minutes||value.objective!==body.objective||value.instructions!==body.instructions||JSON.stringify(normalizeDrillContent(value.coaching_content??{}))!==structured)
        throw Error('Η νέα πρόταση δεν επαληθεύτηκε.');
      reset();view='proposals';offset=0;notice='Η πρόταση υποβλήθηκε για έλεγχο. Δεν είναι ακόμη διαθέσιμη στην κοινή βιβλιοθήκη.';
    }catch(e){if(scope===owner&&canPropose)writeError=e instanceof Error?e.message:'Η υποβολή δεν επιβεβαιώθηκε.';}
    finally{if(scope===owner){saving=false;refresh++;}}
  }
  async function applyRevision(row:Drill){
    if(!canWrite||saving||loading||view!=='proposals'||row.proposal_kind!=='revision'||row.status!=='draft'||!row.base_version||
      !rows.some(x=>x.id===row.id&&x.version===row.version))return;
    if(!window.confirm('Εφαρμογή της πρότασης στην αρχική άσκηση; Η προηγούμενη εγκεκριμένη έκδοση θα διατηρηθεί στο ιστορικό.'))return;
    const owner=scope;saving=true;writeError='';notice='';
    try{
      const response=await fetch(base+'/proposals/'+encodeURIComponent(row.id)+'/apply-revision',{method:'POST',
        credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json',Accept:'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({expected_version:row.version,base_version:row.base_version,confirm_review:true})});
      if(scope!==owner||!canWrite)return;
      if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
      if(response.status===409)throw Error('Η αρχική άσκηση ή η πρόταση άλλαξε. Απαιτείται νέα πρόταση στην τρέχουσα έκδοση.');
      if(!response.ok)throw Error('Η εφαρμογή της αλλαγής δεν επιβεβαιώθηκε.');
      const value:unknown=await response.json();
      if(scope!==owner||!canWrite)return;
      if(!validDrill(value,true)||value.id!==row.id||value.version!==row.version+1||value.status!=='archived'||
        value.proposal_kind!=='revision'||value.base_drill_id!==row.base_drill_id||value.base_version!==row.base_version||
        value.applied_version!==row.base_version+1)throw Error('Η νέα εγκεκριμένη έκδοση δεν επαληθεύτηκε.');
      reset();notice='Η αλλαγή εγκρίθηκε και εφαρμόστηκε στην αρχική άσκηση.';
    }catch(e){if(scope===owner&&canWrite)writeError=e instanceof Error?e.message:'Η αλλαγή δεν επιβεβαιώθηκε.';}
    finally{if(scope===owner){saving=false;refresh++;}}
  }
  async function write(action:'create'|'edit'|'approve'|'archive'|'restore',row:Drill|null){
    if(!browser||!canWrite||saving||loading||!scope)return;
    const content=action==='create'||action==='edit';
    if(content&&(!validDrillForm(form)||!contentValid))return;
    if((action==='create')!==(row===null))return;
    if(row&&!rows.some(x=>x.id===row.id&&x.version===row.version&&x.status===row.status))return;
    if(!content&&row&&!window.confirm(labels[action==='approve'?'approved':action==='archive'?'archived':'draft']+
      ' — '+row.title+' · έκδοση '+row.version+';'))return;
    const owner=scope,expected=row?.version??0;
    const body={action,expected_version:expected,title:null,category:null,age_band:null,
      duration_minutes:null,objective:null,instructions:null,...(content?{...form,coaching_content_json:JSON.stringify(normalizedContent)}:{})};
    const desired=action==='approve'?'approved':action==='archive'?'archived':'draft';
    saving=true;notice='';writeError='';
    try{
      const response=await fetch(row?base+'/'+encodeURIComponent(row.id):base,{
        method:row?'PUT':'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json',Accept:'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(body)});
      if(scope!==owner||!canWrite)return;
      if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');}
      if(response.status===409)throw Error('Η έκδοση άλλαξε. Ελέγξτε ξανά την άσκηση.');
      if(!response.ok)throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      const value:unknown=await response.json();
      if(scope!==owner||!canWrite)return;
      if(!validDrill(value)||(row&&value.id!==row.id)||value.version!==expected+1||value.status!==desired||
        (content&&(value.title!==body.title||value.category!==body.category||value.age_band!==body.age_band||
          value.duration_minutes!==body.duration_minutes||value.objective!==body.objective||value.instructions!==body.instructions||JSON.stringify(normalizeDrillContent(value.coaching_content??{}))!==body.coaching_content_json)))
        throw Error('Η νέα έκδοση δεν επαληθεύτηκε.');
      reset();notice='Η νέα έκδοση αποθηκεύτηκε: '+labels[desired]+'.';
      status=desired;offset=0;
    }catch(e){if(scope===owner&&canWrite){writeError=e instanceof Error?e.message:'Η αλλαγή δεν επιβεβαιώθηκε.';}}
    finally{if(scope===owner){saving=false;if(!editorOpen)refresh++;}}
  }
</script>

<svelte:head><title>Βιβλιοθήκη ασκήσεων | Λευτεριά FC</title><meta name="robots" content="noindex"/></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="drills" busy={$auth.busy} onLogout={()=>{if(confirmDiscard())void auth.logout();}}>
    <section class="library admin-route-workspace" aria-labelledby="library-title" data-testid="central-academy-drills">
      <header class="admin-workspace-intro library-header" class:editing={editorOpen}>
        <div class="library-heading">
          <h1 id="library-title" class:admin-repeat-title={!editorOpen}>{editorOpen?(editing?.title??'Νέα άσκηση'):'Βιβλιοθήκη ασκήσεων'}</h1>
          {#if allowed&&!editorOpen}
            <ContextHint label="Ποιες ασκήσεις εμφανίζονται;" context={[scope,canWrite,canPropose,view].join(":")}>
              <p>Μόνο οι εγκεκριμένες ασκήσεις διατίθενται στα πλάνα προπόνησης. Οι ασκήσεις από αρχεία σχεδιασμού χρειάζονται καταχώριση και έγκριση.</p>
              {#if canWrite}<p>Από την «Κατάσταση» επιλέξτε πρόχειρες ή αρχειοθετημένες ασκήσεις. Ελέγξτε τις προτάσεις προπονητών χωριστά.</p>
              {:else if canPropose}<p>Οι υποβολές σας εμφανίζονται στις «Προτάσεις μου» μέχρι την έγκρισή τους.</p>{/if}
            </ContextHint>
          {/if}
        </div>
        <div class="actions library-primary-actions">
          {#if allowed&&!editorOpen}<a class="admin-secondary" href="/admin/schedule?view=plans" aria-label="Πλάνα προπόνησης">Πλάνα</a><a class="admin-secondary" href="/admin/academy/methodology" aria-label="Προπονητική μεθοδολογία">Μεθοδολογία</a>{/if}
        {#if !editorOpen&&(canWrite||canPropose)}
          <button type="button" class="admin-primary" data-testid="admin-new-drill" disabled={saving||loading} onclick={newDrill}>+ Νέα άσκηση</button>
        {:else if editorOpen}
          <button type="button" class="admin-secondary" disabled={saving} onclick={closeEditor}>‹ Βιβλιοθήκη</button>
        {/if}
        </div>
      </header>
      {#if !allowed}
        <p role="alert">Δεν έχετε δικαίωμα πρόσβασης στην κεντρική βιβλιοθήκη.</p>
      {:else}
        {#if notice}<p role="status">{notice}</p>{/if}
        {#if writeError}<p role="alert">{writeError}</p>{/if}
        {#if !editorOpen}
        {#if canSeeProposals}<nav class="actions admin-workspace-tabs library-tabs" aria-label="Βιβλιοθήκη και προτάσεις">
          <button type="button" aria-pressed={view==='catalogue'} disabled={saving} onclick={()=>switchView('catalogue')}>Βιβλιοθήκη</button>
          <button type="button" aria-pressed={view==='proposals'} disabled={saving} onclick={()=>switchView('proposals')}>{canPropose?'Οι προτάσεις μου':'Έλεγχος προτάσεων'}</button>
        </nav>{/if}
        {#if view==='catalogue'}
        <form class="filters" class:with-status={canWrite} onsubmit={e=>{e.preventDefault();searchNow();}}>
          <label class="search-field">Αναζήτηση<input type="search" bind:value={search} maxlength="100" disabled={saving} placeholder="Τίτλος ή στόχος άσκησης"/></label>
          <button type="button" class="filter-toggle" aria-expanded={filtersExpanded} aria-controls="drill-library-filter-fields" disabled={saving} onclick={()=>filtersExpanded=!filtersExpanded}>Φίλτρα{selectedFilterCount?' · '+selectedFilterCount:''} <span aria-hidden="true">{filtersExpanded?'−':'+'}</span></button>
          <div class="filter-options" class:expanded={filtersExpanded} id="drill-library-filter-fields">
          <label>Κατηγορία<select bind:value={category} disabled={saving} onchange={()=>{offset=0;}}>
            <option value="all">Όλες</option>{#each drillCategories as c}<option value={c}>{labels[c]}</option>{/each}
          </select></label>
          <label>Ηλικία<select bind:value={age} disabled={saving} onchange={()=>{offset=0;}}>
            <option value="any">Όλες</option>{#each drillAges as a}<option value={a}>{a==='all'?'Κάθε ηλικία':a.toUpperCase()}</option>{/each}
          </select></label>
          {#if canWrite}<label>Κατάσταση<select bind:value={status} disabled={saving} onchange={()=>{offset=0;}}>
            <option value="all">Όλες</option><option value="approved">Εγκεκριμένες</option>
            <option value="draft">Πρόχειρες</option><option value="archived">Αρχείο</option>
          </select></label>{/if}
          </div>
          <button class="filter-submit" type="submit" disabled={saving}>Αναζήτηση</button>
          {#if activeFilters}<button class="filter-clear" type="button" disabled={saving} onclick={clearFilters}>Καθαρισμός φίλτρων</button>{/if}
        </form>
        {/if}
        {#if loading}<p role="status">Φόρτωση βιβλιοθήκης…</p>
        {:else if error}<p role="alert">{error}</p><button type="button" disabled={saving} onclick={()=>refresh++}>Δοκιμή ξανά</button>
        {:else if loaded&&!rows.length}<div class="library-empty" role="status">
          {#if offset>0}
            <h2>Δεν υπάρχουν άλλες καταχωρίσεις.</h2>
          {:else if view==='proposals'}
            <h2>{canPropose?'Δεν έχετε υποβάλει προτάσεις.':'Δεν υπάρχουν προτάσεις για έλεγχο.'}</h2>
          {:else if activeFilters}
            <h2>Δεν βρέθηκαν ασκήσεις.</h2>
            <p class="muted">{statusLabel} · Δοκιμάστε άλλη λέξη, κατηγορία ή ηλικία.</p>
            <button type="button" disabled={saving} onclick={clearFilters}>Προβολή όλων των εγκεκριμένων</button>
          {:else}
            <h2>Δεν υπάρχουν εγκεκριμένες ασκήσεις.</h2>
            {#if canWrite}<button type="button" disabled={saving} onclick={()=>{status='draft';filtersExpanded=true;}}>Προβολή πρόχειρων ασκήσεων</button>
            {:else if canPropose}<button type="button" disabled={saving} onclick={()=>switchView('proposals')}>Προβολή προτάσεών μου</button>{/if}
          {/if}
        </div>
          {#if offset>0}<button type="button" disabled={saving} onclick={()=>offset=Math.max(0,offset-30)}>Προηγούμενη σελίδα</button>{/if}
        {:else if loaded}
          <div class="library-results" role="status"><span>{rows.length} {rows.length===1?'άσκηση':'ασκήσεις'} σε αυτή τη σελίδα</span>
            <span>{#if view==='proposals'}Προτάσεις{:else}{statusLabel} · {category==='all'?'Όλες οι κατηγορίες':labels[category]}{age!=='any'?' · '+(age==='all'?'Κάθε ηλικία':age.toUpperCase()):''}{appliedSearch?' · «'+appliedSearch+'»':''}{/if}</span>
          </div>
          <div class="drill-grid">
            {#each rows as row (row.id)}
              {@const tags=topicTags(row)}
              {@const players=playerLabel(row)}
              <article class="drill" data-testid="drill-library-card">
                <AdminDrillPreview animation={row.coaching_content?.animation} title={row.title}/>
                <div class="drill-heading"><span class="metadata">{labels[row.category]}</span><span class="drill-status">{labels[row.status]}</span></div>
                <h2>{row.title}</h2>
                <div class="drill-facts"><span>{row.duration_minutes}′</span><span>{row.age_band==='all'?'Κάθε ηλικία':row.age_band.toUpperCase()}</span>{#if players}<span>{players}</span>{/if}</div>
                {#if row.difficulty||row.coaching_content?.intensity}<p class="muted">{row.difficulty?labels[row.difficulty]:''}{row.variant_of?' · Παραλλαγή':''}{row.coaching_content?.intensity?(row.difficulty?' · ':'')+({low:'Χαμηλή ένταση',medium:'Μέτρια ένταση',high:'Υψηλή ένταση'}[row.coaching_content.intensity]??''):''}</p>{/if}
                {#if row.proposal_kind}<p class="muted">{row.proposal_kind==='revision'?'Προτεινόμενη αλλαγή':'Νέα παραλλαγή'} · Αρχική έκδοση {row.base_version}</p>{/if}
                {#if tags.length}<ul class="drill-tags" aria-label="Θέματα άσκησης">{#each tags.slice(0,4) as tag}<li>{tag}</li>{/each}{#if tags.length>4}<li title={tags.slice(4).join(', ')}>+{tags.length-4}</li>{/if}</ul>{/if}
                <p class="drill-summary">{row.coaching_content?.summary||row.objective}</p>
                <details open={openedDetails[row.id]??false} ontoggle={event=>openedDetails={...openedDetails,[row.id]:event.currentTarget.open}}>
                  <summary>Οδηγίες άσκησης</summary>
                  {#if openedDetails[row.id]}
                  {#if row.coaching_content?.summary}<h3>Περιγραφή</h3><p class="drill-detail-summary">{row.coaching_content.summary}</p>{/if}
                  <h3>Στόχος</h3><p>{row.objective}</p>
                  <h3>Οδηγίες</h3><p>{row.instructions}</p>
                  {#if tags.length>4}<p class="muted">Θέματα: {tags.join(', ')}</p>{/if}
                  <dl class="drill-detail-fields">{#each detailFields as field}
                    {#if row.coaching_content?.[field.key]}<div><dt>{field.label}</dt><dd>{row.coaching_content[field.key]}</dd></div>{/if}
                  {/each}</dl>
                  {#if row.coaching_content?.steps?.length}
                    <h3>Βήματα</h3>
                    <ol>{#each row.coaching_content.steps as step}
                      <li><strong>{step.title}</strong> · {labels[step.difficulty]}<p>{step.instructions}</p>
                        {#if step.image_url&&validDrillMediaUrl(step.image_url)}<a href={step.image_url} target="_blank" rel="noopener noreferrer">Εικόνα</a>{/if}
                        {#if step.video_url&&validDrillMediaUrl(step.video_url)} <a href={step.video_url} target="_blank" rel="noopener noreferrer">Βίντεο</a>{/if}
                      </li>
                    {/each}</ol>
                  {/if}
                  {#if row.coaching_content?.image_url&&validDrillMediaUrl(row.coaching_content.image_url)}<a href={row.coaching_content.image_url} target="_blank" rel="noopener noreferrer">Διάγραμμα</a>{/if}
                  {#if row.coaching_content?.video_url&&validDrillMediaUrl(row.coaching_content.video_url)} <a href={row.coaching_content.video_url} target="_blank" rel="noopener noreferrer">Βίντεο άσκησης</a>{/if}
                  {#if view==='catalogue'}
                    {#key scope+':'+row.id+':'+row.version}
                      <AdminDrillImages drillId={row.id} version={row.version} canUpload={false} onAuthorityChanged={()=>void auth.bootstrap()}/>
                    {/key}
                  {/if}
                  {#if row.coaching_content?.animation}
                    <AdminDrillAnimation animation={row.coaching_content.animation} readonly/>
                  {/if}
                  {/if}
                </details>
                {#if view==='proposals'&&canPropose}<p class="muted">{row.applied_version?'Εφαρμόστηκε στην αρχική άσκηση · έκδοση '+row.applied_version:row.status==='draft'?'Αναμένει έλεγχο':row.status==='approved'?'Εγκρίθηκε για κοινή χρήση':'Αρχειοθετήθηκε'} · Έκδοση {row.version}</p>{/if}
                {#if canWrite}<p class="muted">{labels[row.status]} · Έκδοση {row.version}</p>{/if}
                {#if canWrite||(canPropose&&view==='catalogue'&&row.status==='approved')}
                  <RecordActions label={'Ενέργειες άσκησης: '+row.title} context={[scope,$auth.session?.user.permissions.join(','),'lefteria_fc_academy',row.id,row.version,row.status,view,canWrite,canPropose].join(':')} disabled={saving}>
                    {#snippet primary()}
                      {#if canWrite&&row.status!=='archived'}
                        <IconAction action="edit" label="Επεξεργασία" aria-label={'Επεξεργασία άσκησης '+row.title} type="button" disabled={saving} onclick={()=>edit(row)}/>
                      {/if}
                    {/snippet}
                    {#snippet more()}
                      {#if canPropose&&view==='catalogue'&&row.status==='approved'}
                        <button type="button" disabled={saving||loading} onclick={()=>proposeFrom(row,'revision')}>Πρόταση αλλαγής</button>
                        <button type="button" disabled={saving||loading} onclick={()=>proposeFrom(row,'variant')}>Νέα παραλλαγή</button>
                      {/if}
                      {#if canWrite}
                        {#if row.status!=='archived'}
                          {#if row.status==='draft'&&row.proposal_kind==='revision'}<button type="button" disabled={saving} onclick={()=>void applyRevision(row)}>Έγκριση αλλαγής αρχικής άσκησης</button>
                          {:else if row.status==='draft'}<button type="button" disabled={saving} onclick={()=>void write('approve',row)}>Έγκριση έκδοσης</button>{/if}
                          <button type="button" disabled={saving} data-danger onclick={()=>void write('archive',row)}>Αρχειοθέτηση</button>
                        {:else if !row.applied_version}<button type="button" disabled={saving} onclick={()=>void write('restore',row)}>Επαναφορά ως πρόχειρο</button>{/if}
                      {/if}
                    {/snippet}
                  </RecordActions>
                {/if}
              </article>
            {/each}
          </div>
          <nav class="admin-pager actions" aria-label="Σελίδες βιβλιοθήκης">
            <button type="button" disabled={saving||offset===0} onclick={()=>offset=Math.max(0,offset-30)}>Προηγούμενη</button>
            <span>Σελίδα {Math.floor(offset/30)+1}</span>
            <button type="button" disabled={saving||nextOffset===null} onclick={()=>{if(nextOffset!==null)offset=nextOffset;}}>Επόμενη</button>
          </nav>
        {/if}
        {/if}
        {#if editorOpen&&(canWrite||canPropose)}
          <section class="editor" aria-labelledby="editor-title">
            <h2 id="editor-title">{editing?'Επεξεργασία · έκδοση '+editing.version:canPropose?(source?(proposalKind==='revision'?'Πρόταση αλλαγής':'Νέα παραλλαγή'):'Πρόταση νέας άσκησης'):'Νέα άσκηση'}</h2>
            {#if canWrite||canPropose}<nav class="admin-workspace-tabs" aria-label="Ενότητες άσκησης">
              {#each editorTabs as tab (tab.id)}<button type="button" aria-pressed={editorTab===tab.id} disabled={saving} onclick={()=>editorTab=tab.id}>{tab.label}</button>{/each}
            </nav>{/if}
            <form class="fields" onsubmit={e=>{e.preventDefault();if(canPropose)void propose();else void write(editing?'edit':'create',editing);}}>
              <div class="basic-fields wide" hidden={editorTab!=='basic'}>
              {#if source}<p class="wide muted">Αρχική άσκηση: {source.title} · έκδοση {source.version}</p>
                <label>Είδος πρότασης<select bind:value={proposalKind} disabled={saving}><option value="revision">Αλλαγή της αρχικής</option><option value="variant">Ξεχωριστή παραλλαγή</option></select></label>
                <label>Επίπεδο δυσκολίας<select bind:value={difficulty} disabled={saving}>{#each drillDifficulties as level}<option value={level}>{labels[level]}</option>{/each}</select></label>
              {/if}
              <label>Τίτλος<input bind:value={form.title} maxlength="180" required disabled={saving}/></label>
              <label>Κατηγορία<select bind:value={form.category} disabled={saving}>{#each drillCategories as c}<option value={c}>{labels[c]}</option>{/each}</select></label>
              <label>Ηλικία<select bind:value={form.age_band} disabled={saving}>{#each drillAges as a}<option value={a}>{a==='all'?'Κάθε ηλικία':a.toUpperCase()}</option>{/each}</select></label>
              <label>Διάρκεια (λεπτά)<input type="number" bind:value={form.duration_minutes} min="1" max="120" required disabled={saving}/></label>
              {#if canWrite||canPropose}<label class="wide">Σύντομη περιγραφή<textarea rows="2" maxlength="2000" bind:value={coachingContent.summary} disabled={saving}></textarea></label>{/if}
              <label class="wide">Στόχος<input bind:value={form.objective} maxlength="1000" required disabled={saving}/></label>
              <label class="wide">Οδηγίες<textarea bind:value={form.instructions} maxlength="4000" rows="5" required disabled={saving}></textarea></label>
              </div>
              {#if (canWrite||canPropose)&&editorTab==='animation'}
                <div class="wide"><AdminDrillAnimation bind:animation={coachingContent.animation} disabled={saving}/></div>
              {:else if (canWrite||canPropose)&&(editorTab==='setup'||editorTab==='coaching'||editorTab==='steps'||editorTab==='media')}
                <div class="wide"><AdminDrillContentFields bind:content={coachingContent} section={editorTab} disabled={saving}/></div>
                {#if editorTab==='media'&&canWrite}
                  <div class="wide">
                    {#if editing&&view==='catalogue'}
                      {#key scope+':'+editing.id+':'+editing.version}
                        <AdminDrillImages drillId={editing.id} version={editing.version} canUpload={!saving&&!loading}
                          onAuthorityChanged={()=>void auth.bootstrap()}/>
                      {/key}
                    {:else}<p class="muted">Αποθηκεύστε πρώτα την άσκηση και ανοίξτε την από την κεντρική βιβλιοθήκη για μεταφόρτωση εικόνων.</p>{/if}
                  </div>
                {/if}
              {/if}
              {#if !contentValid}<p class="wide" role="alert">Ελέγξτε τα βήματα, τους αριθμούς παικτών, το διάγραμμα και τους συνδέσμους πολυμέσων.</p>{/if}
              {#if !validDrillForm(form)&&editorTab!=='basic'}<p class="wide muted">Συμπληρώστε τα υποχρεωτικά στοιχεία στην καρτέλα Στοιχεία.</p>{/if}
              <div class="actions wide editor-actions"><button type="submit" class="admin-primary" disabled={saving||loading||!validDrillForm(form)||!contentValid}>{canPropose?'Υποβολή για κεντρικό έλεγχο':'Αποθήκευση πρόχειρου'}</button>
                <button type="button" class="admin-secondary" disabled={saving} onclick={closeEditor}>Ακύρωση</button></div>
            </form>
          </section>
        {/if}
      {/if}
    </section>
  </AdminFrame>
{:else}<AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
  error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>{/if}
<style>
  .library>*+*{margin-top:12px}
  .library-header{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap}
  .library-heading{display:flex;align-items:center;justify-content:space-between;gap:8px;min-width:0}
  @media screen and (min-width:1024px){
    :global(.admin-workspace[data-admin-location]) .library-header:not(.editing) .library-heading{margin-inline-start:auto}
    :global(.admin-workspace[data-admin-location]) .library-header:not(.editing) .library-primary-actions{flex:0 1 auto}
  }
  .library .library-header:not(.editing){margin-bottom:0;padding-bottom:0;border-bottom:0}
  .library-primary-actions{flex:1 0 auto;justify-content:flex-end}
  .library-primary-actions .admin-primary{background:var(--admin-gold);color:var(--admin-ink);font-weight:700}
  .library-tabs button{min-height:44px}
  .library-primary-actions a{display:inline-flex;align-items:center;padding:9px 14px;text-decoration:none;box-sizing:border-box}
  .basic-fields{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,200px),1fr));gap:12px}
  .basic-fields[hidden]{display:none}
  .editor-actions{justify-content:flex-end;padding-top:12px;border-top:1px solid var(--admin-ui-line)}
  h2{margin:.35rem 0}
  p{overflow-wrap:anywhere}.muted{color:var(--admin-muted);font-size:.9rem;margin:0}
  .filters,.fields{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,180px),1fr));gap:.75rem;align-items:end}
  .filters{padding-bottom:12px;border-bottom:1px solid var(--admin-line);grid-template-columns:minmax(0,1.6fr) repeat(2,minmax(0,1fr)) auto}
  .filters label{min-width:0}
  @media(min-width:761px){.filters.with-status{grid-template-columns:minmax(0,1.6fr) repeat(3,minmax(0,1fr)) auto}}
  .filter-clear{grid-column:1/-1;justify-self:start}
  .filter-toggle{display:none}.filter-options{display:contents}
  .library-results{display:flex;justify-content:space-between;gap:8px 20px;flex-wrap:wrap;color:var(--admin-muted);font-size:.8125rem}
  .library-empty{display:grid;gap:8px;padding:12px 0}.library-empty button{justify-self:start}
  label{display:grid;gap:.35rem;font-size:.85rem;color:var(--admin-text)}
  input,select,button,textarea{box-sizing:border-box;min-width:0;min-height:44px;border:1px solid var(--admin-line);background:var(--admin-soft);color:var(--admin-text);padding:.5rem .65rem;border-radius:6px;font:inherit}
  button{cursor:pointer;color:var(--admin-accent);border-color:var(--admin-line)}button[aria-pressed=true]{background:var(--admin-gold);color:#141414;border-color:var(--admin-accent-border)}button:disabled{opacity:.5;cursor:not-allowed}
  button:focus-visible,input:focus-visible,select:focus-visible,textarea:focus-visible,summary:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:3px}
  .drill-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,290px),1fr));gap:16px;align-items:start}
  .drill{min-width:0;display:grid;gap:8px;padding-block-end:12px;border-block-end:1px solid var(--admin-ui-line)}
  .drill h2{margin:0;overflow-wrap:anywhere}.drill-heading{display:flex;justify-content:space-between;align-items:center;gap:10px}
  .drill-status{font-size:.75rem;color:var(--admin-muted)}.drill-facts{display:flex;flex-wrap:wrap;gap:6px 12px;color:var(--admin-text);font-size:.8125rem;font-variant-numeric:tabular-nums}
  .drill-facts span+span{border-inline-start:1px solid var(--admin-border);padding-inline-start:12px}
  .drill-tags{list-style:none;padding:0;margin:0;display:flex;flex-wrap:wrap;gap:6px}.drill-tags li{max-width:100%;overflow-wrap:anywhere;font-size:.75rem;padding:3px 8px;background:var(--admin-tint);color:var(--admin-accent);border-radius:var(--admin-radius)}
  .drill-summary{margin:0;color:var(--admin-muted);font-size:.875rem;display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;line-clamp:3;overflow:hidden}
  .drill-detail-fields{margin:12px 0;display:grid;gap:12px}.drill-detail-fields dt{font-weight:700;color:var(--admin-text)}.drill-detail-fields dd{margin:4px 0 0;white-space:pre-wrap;overflow-wrap:anywhere;color:var(--admin-muted)}
  .editor{background:var(--admin-ui-surface);border:1px solid var(--admin-ui-line);border-radius:var(--admin-ui-radius);padding:1rem;min-width:0}
  .drill details p{white-space:pre-wrap}.metadata{font-size:.8rem;color:var(--admin-accent)}.actions{display:flex;align-items:center;flex-wrap:wrap;gap:.5rem}
  summary{cursor:pointer;color:var(--admin-accent)}.wide{grid-column:1/-1}
  [role=alert]{color:var(--admin-error-ink)}
  @media(max-width:760px){
    .filters{grid-template-columns:minmax(0,1fr) auto;gap:8px}
    .filters .search-field{grid-column:1/-1}
    .filter-toggle{display:flex;justify-content:space-between;align-items:center;gap:12px;grid-column:1;grid-row:2}
    .filter-submit{grid-column:2;grid-row:2}.filter-clear{width:100%}
    .filter-options{display:none}.filter-options.expanded{display:grid;grid-template-columns:minmax(0,1fr);gap:12px;grid-column:1/-1}
    .library-primary-actions{width:100%;display:flex;align-items:stretch;gap:6px;flex-wrap:nowrap}
    .library-primary-actions :is(a,button){justify-content:center;text-align:center;min-height:44px;font-size:.875rem;padding:6px;flex:1 1 auto;min-width:0;overflow-wrap:anywhere}
    .library-header:not(.editing) .library-heading{flex-basis:100%}
    .library-header.editing .library-heading{flex:1 1 min(140px,100%);overflow-wrap:anywhere}
    .library-header.editing .library-primary-actions{flex:0 0 auto;width:auto}
    .library .library-tabs{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.25fr);gap:4px}
    .library .library-tabs button{padding-inline:6px;font-size:.875rem}
    .library-results{gap:4px 10px}
  }
</style>
