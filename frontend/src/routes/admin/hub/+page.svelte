<script lang="ts">
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import {flushSync,getContext,onMount,tick,untrack} from 'svelte';
  import {browser} from '$app/env';
  import {beforeNavigate,goto} from '$app/navigation';
  import {page} from '$app/state';
  import {resolveWorkspaceSection} from '../../../lib/admin/workspace-sections.ts';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import {hubEditorialOrganizations,schoolManagementOrganizations,trainingHubOrganizations,hubOrganizationHint} from '../../../lib/admin/hub-workspace-access.ts';
  import {validHubList,validHubDetail,validHubTransition,
    type HubOrganization,type HubEditorialItem,type HubEditorialDetail,type HubState
  } from '../../../lib/admin/hub-editorial.ts';
  import PublicIcon from '../../../lib/public/PublicIcon.svelte';
  import type { PublicIconName } from '../../../lib/public/icon-types.ts';
  import PlayerXCatalog from '../../../lib/admin/PlayerXCatalog.svelte';
  import PlayerXLearners from '../../../lib/admin/PlayerXLearners.svelte';
  import PlayerXAgents from '../../../lib/admin/PlayerXAgents.svelte';
  import PlayerXStudio from '../../../lib/admin/PlayerXStudio.svelte';
  import PlayerXReading from '../../../lib/admin/PlayerXReading.svelte';
  import {schoolOperator,takeSchoolDraft,type Selection} from '../../../lib/admin/playerx-catalog.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import { scopedAdminOrganization } from '../../../lib/admin/admin-organization.ts';
  import AdminClassroomCurriculum from '../../../lib/admin/AdminClassroomCurriculum.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import AdminTrainingReview from '../../../lib/admin/AdminTrainingReview.svelte';
  import AdminTrainingSchoolSettings from '../../../lib/admin/AdminTrainingSchoolSettings.svelte';
  import AdminTrainingAdultEditorial from '../../../lib/admin/AdminTrainingAdultEditorial.svelte';
  import AcademyPairedCutoffOperator from '../../../lib/admin/AcademyPairedCutoffOperator.svelte';
  import type {PageProps} from './$types';

  let {data}:PageProps=$props();

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const workspaceUser=$derived($auth.status==='authenticated'?$auth.session?.user??null:null);
  const editorialOrganizations=$derived(hubEditorialOrganizations(workspaceUser));
  const schoolOrganizations=$derived(schoolManagementOrganizations(workspaceUser));
  const permitted=$derived(trainingHubOrganizations(workspaceUser));
  const hintedOrganization=$derived(hubOrganizationHint(page.url.searchParams,permitted));
  const invalidOwner=$derived(page.url.searchParams.has('organization_id')&&hintedOrganization===null);
  let organization=$state<HubOrganization|null>(null);
  const canReadEditorial=$derived(organization!==null&&editorialOrganizations.includes(organization));
  const schoolManager=$derived(workspaceUser?.role==='school_manager');
  const dedicated=$derived(schoolManager||page.url.pathname==='/admin/playerx');
  const quizPath=$derived(dedicated?'/admin/playerx/quizzes':'/admin/hub/player-quizzes');
  const schoolPath=$derived(dedicated?'/admin/playerx':'/admin/hub');
  const schoolWriter=$derived(schoolManager&&workspaceUser?.permissions.includes('playerx:write')===true);
  const manager=$derived(canReadEditorial&&$auth.status==='authenticated'&&
    (schoolWriter||$auth.session?.user.role==='manager'||$auth.session?.user.role==='super_admin'));
  const canWrite=$derived(canReadEditorial&&
    (schoolWriter||hasAdminPermission($auth.session?.user.permissions??[],'news:write'))&&
    (manager||$auth.session?.user.role==='editor'));
  const operator=$derived(dedicated&&canReadEditorial&&schoolOperator(workspaceUser,organization));
  const schoolAccessWrite=$derived(operator&&hasAdminPermission(workspaceUser?.permissions??[],'playerx:write'));
  const scopeKey=$derived(JSON.stringify([workspaceUser?.id,workspaceUser?.role,workspaceUser?.permissions,
    workspaceUser?.organizations.map(org=>org.id),organization,dedicated]));
  let menuOpen=$state(false);
  let librarySelection=$state<Selection>('all'),libraryVersion=$state(0);
  let requestedDraft=$state('');
  type Section='px-overview'|'px-learners'|'px-reading'|'px-studio'|'px-agents'|'hub-settings'|'hub-library'|'hub-create'|'hub-ai'|'hub-curriculum'|'hub-review'|'hub-adult'|'hub-fans';
  const canReviewAcademy=$derived(organization==='lefteria_fc_academy'&&$auth.status==='authenticated'&&
    $auth.session?.user.role==='super_admin'&&hasAdminPermission($auth.session.user.permissions,'academy:write')&&
    $auth.session.user.organizations.some(o=>o.id==='lefteria_fc_academy'));
  const canSchoolSettings=$derived(organization!==null&&schoolOrganizations.includes(organization));
  let documentVisible=$state(false), adultSuspended=$state(false);
  let adultInitialInspect=$state(true), adultEntry=$state(0);
  const sectionLabels:Record<Section,string>={
    'px-overview':'Επισκόπηση','px-learners':'Μαθητές','px-agents':'Βοηθοί AI',
    'px-reading':'Φάσεις εβδομάδας','px-studio':'Unity & AI',
    'hub-library':'Βιβλιοθήκη','hub-create':'Νέο υλικό','hub-ai':'Εντολές AI',
    'hub-curriculum':'Μαθήματα','hub-settings':'Ρυθμίσεις σχολής',
    'hub-review':'Έλεγχος πρόσβασης','hub-adult':'Εκπαίδευση 18+','hub-fans':'Συνδρομές'
  };
  const sectionIcons:Record<Section,PublicIconName>={
    'px-overview':'home','px-learners':'users','px-agents':'zap','hub-library':'file',
    'px-reading':'eye','px-studio':'target',
    'hub-create':'pencil','hub-ai':'star','hub-curriculum':'academy','hub-settings':'calendar',
    'hub-review':'shield','hub-adult':'user','hub-fans':'bag'
  };
  const sections=$derived<Section[]>([
    ...(operator?['px-overview' as const,'px-learners' as const,'px-reading' as const,'px-studio' as const,'px-agents' as const]:[]),
    ...(canReadEditorial?['hub-library' as const,...(canWrite?['hub-create' as const,'hub-ai' as const]:[]),
      ...((schoolWriter||$auth.session?.user.role==='super_admin')&&organization?['hub-curriculum' as const]:[])]:[]),
    ...(canSchoolSettings?['hub-settings' as const]:[]),
    ...(canReadEditorial&&canReviewAcademy?['hub-review' as const,'hub-adult' as const]:[]),
    ...(canReadEditorial&&!schoolManager?['hub-fans' as const]:[])]);
  let sectionHash=$state(browser?window.location.hash:'');
  onMount(()=>{
    const sync=()=>{sectionHash=window.location.hash;};sync();
    window.addEventListener('hashchange',sync);window.addEventListener('popstate',sync);
    const conceal=()=>{flushSync(()=>{documentVisible=false;adultInitialInspect=false;});};
    const visibility=()=>{
      if(document.visibilityState==='hidden')conceal();
      else documentVisible=true;
    };
    const pagehide=()=>{
      // BFCache may snapshot this exact document before the event returns.
      // Unmount only this private panel synchronously, including its inputs.
      flushSync(()=>{adultSuspended=true;documentVisible=false;adultInitialInspect=false;});
    };
    const pageshow=(event:PageTransitionEvent)=>{
      if(!event.persisted||!adultSuspended)return;
      // Restore an empty shell; only a deliberate refresh or tab entry can
      // request either private inspector after a visibility/page suspension.
      adultSuspended=false;visibility();
    };
    visibility();
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',pagehide);window.addEventListener('pageshow',pageshow);
    return()=>{
      window.removeEventListener('hashchange',sync);window.removeEventListener('popstate',sync);
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',pagehide);window.removeEventListener('pageshow',pageshow);
    };
  });
  $effect(()=>{void page.url.href;if(browser)sectionHash=window.location.hash;});
  const activeSection=$derived(operator&&(!sectionHash||sectionHash==='#playerx-panel')?'px-overview':resolveWorkspaceSection(sectionHash,sections,canReadEditorial?'hub-library':'hub-settings'));
  // Defer panels that issue requests on mount. Keep their work when switching
  // tabs, but never carry it across a changed identity, grant or organization.
  let opened=$state<Partial<Record<Section,boolean>>>({});
  $effect(()=>{
    void scopeKey;
    opened={};
  });
  $effect(()=>{
    if(sections.includes(activeSection))opened[activeSection]=true;
  });
  function selectSection(event:MouseEvent,section:Section){
    if(event.button!==0||event.ctrlKey||event.metaKey||event.altKey||event.shiftKey)return;
    event.preventDefault();if(!sections.includes(section))return;
    menuOpen=false;
    if(section==='hub-adult'&&!adultInitialInspect&&documentVisible&&!adultSuspended){
      adultInitialInspect=true;adultEntry++;
    }
    switchSection(section);
  }
  function switchSection(section:Section){
    if(activeSection==='px-studio'&&section!==activeSection&&studioPanel?.editing()&&
      !window.confirm('Να φύγετε από το Unity; Οι μη αποθηκευμένες αλλαγές θα χαθούν.'))return;
    if(activeSection==='px-reading'&&section!==activeSection&&readingPanel?.editing()&&
      !window.confirm('Να φύγετε από την εβδομάδα; Το πρόχειρο της φάσης θα χαθεί.'))return;
    menuOpen=false;
    window.location.hash=section;sectionHash=window.location.hash;
    if(operator)void tick().then(()=>document.getElementById('px-heading')?.focus({preventScroll:true}));
  }
  function showLibrary(status:Selection){
    if(busy||!mayCloseDetail())return;
    if(detail||inspecting){detailRequest++;detail=null;inspecting=false;inspected=[];showPreview=null;imageFile=null;imageAlt='';}
    librarySelection=status;libraryVersion++;switchSection('hub-library');
  }
  function newLesson(){
    if(!canWrite||busy)return;
    if(!humanDirty||!humanTitle&&!humanBody){
      humanKind='course';humanParent=false;humanPlayer=true;
    }
    switchSection('hub-create');
  }
  function openReview(item:HubEditorialItem,source:HTMLButtonElement){
    if(busy)return;
    if(activeSection!=='hub-library')switchSection('hub-library');
    void selectItem(item,source);
  }
  function closeMobileMenu(){
    menuOpen=false;
  }
  let items=$state<HubEditorialItem[]>([]);
  let detail=$state<HubEditorialDetail|null>(null);
  let loading=$state(false),busy=$state(false);
  let listIssue=$state<'denied'|'failed'|null>(null);
  let inspecting=$state(false);
  let reviewHeading=$state<HTMLHeadingElement>();
  let lastSelection:HTMLButtonElement|undefined;
  let error=$state<string|null>(null),success=$state<string|null>(null);
  let reload=$state(0),detailRequest=0;
  let audience=$state<'parent'|'player'>('parent');
  let topic=$state('support');
  let language=$state<'el'|'en'>('el');
  let ageMin=$state(6),ageMax=$state(12);
  let humanKind=$state<'article'|'drill'|'video'|'visual'|'course'>('article');
  let humanTitle=$state(''),humanBody=$state('');
  let humanParent=$state(true),humanPlayer=$state(false);
  let humanAgeRestricted=$state(false),humanAgeMin=$state(6),humanAgeMax=$state(18);
  let statusFilter=$state<'all'|HubState>('all');
  let revisionTitle=$state(''),revisionBody=$state('');
  let imageAlt=$state(''),imageFile=$state<File|null>(null),imageInputKey=$state(0);
  const filteredItems=$derived(items.filter(item=>statusFilter==='all'||item.status===statusFilter));
  const statusLabels:Record<HubState,string>={
    ai_draft:'Πρόχειρο',review_required:'Για έλεγχο',approved:'Εγκεκριμένο',
    published:'Δημοσιευμένο',rejected:'Απορρίφθηκε'
  };
  const kindLabels:Record<string,string>={article:'Άρθρο',drill:'Άσκηση',course:'Μάθημα',video:'Βίντεο',visual:'Εικαστικό'};
  const reviewLabels={pending:'Σε αναμονή',passed:'Εγκρίθηκε',rejected:'Απορρίφθηκε'};
  const topicLabels:Record<string,string>={
    support:'Υποστήριξη',communication:'Επικοινωνία',development:'Ανάπτυξη',wellbeing:'Ευεξία',
    confidence:'Αυτοπεποίθηση',teamwork:'Συνεργασία',resilience:'Ανθεκτικότητα',
    learning:'Μάθηση',passing_decisions:'Επιλογές πάσας',passing_execution:'Εκτέλεση πάσας'
  };
  const textDirty=$derived(detail!==null&&detail.status==='ai_draft'&&
    (revisionTitle!==detail.title||revisionBody!==detail.body));
  const imageDirty=$derived(imageFile!==null||!!imageAlt);
  const revisionDirty=$derived(textDirty||imageDirty);
  const draftDefaults=$derived(operator
    ?{kind:'course' as const,parent:false,player:true}
    :{kind:'article' as const,parent:true,player:false});
  const humanDirty=$derived(!!humanTitle||!!humanBody||humanKind!==draftDefaults.kind||
    humanParent!==draftDefaults.parent||humanPlayer!==draftDefaults.player||humanAgeRestricted);
  let agentPanel=$state<{hasUnsavedSettings:()=>boolean}>();
  const agentDirty=$derived(agentPanel?.hasUnsavedSettings()===true);
  let studioPanel=$state<{editing:()=>boolean}>();
  let readingPanel=$state<{editing:()=>boolean}>();
  const hasUnsavedWork=$derived($auth.status==='authenticated'&&canWrite&&(revisionDirty||humanDirty||agentDirty||readingPanel?.editing()||studioPanel?.editing()));
  const mayLeaveHub=()=>!hasUnsavedWork||window.confirm('Να φύγετε από τη σχολή; Οι μη αποθηκευμένες αλλαγές θα χαθούν.');
  const defaultOwners=$derived(dedicated&&permitted.includes('lefteria_fc_academy')
    ?['lefteria_fc_academy' as const]:permitted);
  let confirmedDestination:string|null=null;
  beforeNavigate(navigation=>{
    if(!browser||!hasUnsavedWork)return;
    // Let the browser display its native prompt for reload and tab close.
    if(navigation.type==='leave'){navigation.cancel();return;}
    const target=navigation.to?.url;
    if(!navigation.willUnload&&target?.pathname===page.url.pathname){
      // The selector has already asked. History and direct links must still
      // check the effective owner, including a link without an explicit hint.
      if(navigation.type==='goto'&&target.href===confirmedDestination)return;
      const owner=target.searchParams.has('organization_id')
        ?hubOrganizationHint(target.searchParams,permitted)
        :scopedAdminOrganization(workspaceUser,defaultOwners);
      if(owner===organization)return;
    }
    if(!mayLeaveHub())navigation.cancel();
  });
  function resetHumanDraft(){
    humanTitle='';humanBody='';humanKind=draftDefaults.kind;
    humanParent=draftDefaults.parent;humanPlayer=draftDefaults.player;humanAgeRestricted=false;
    humanAgeMin=6;humanAgeMax=18;
  }
  function mayCloseDetail(){
    return !revisionDirty||window.confirm('Να κλείσει η επεξεργασία; Οι μη αποθηκευμένες αλλαγές θα χαθούν.');
  }
  function closeDetail(){
    if(busy||!mayCloseDetail())return;
    detailRequest++;detail=null;inspecting=false;inspected=[];showPreview=null;
    revisionTitle='';revisionBody='';imageFile=null;imageAlt='';imageInputKey++;
    void tick().then(()=>lastSelection?.focus());
  }
  function refreshLibrary(){
    if(!busy&&mayCloseDetail())reload++;
  }
  function accessDenied(request:number){
    if(request!==detailRequest)return;
    error='Δεν έχετε πρόσβαση σε αυτή την ενέργεια. Ελέγξτε τον οργανισμό και τον ρόλο σας.';
    void auth.bootstrap();
  }
  // Inspection proofs are bound to a single revision, not a reusable media ID.
  let inspected=$state<string[]>([]);
  const inspectionKey=(source:HubEditorialDetail,mediaId:string)=>
    [source.organization_id,source.id,source.revision_id,source.version,mediaId].join(':');
  let showPreview=$state<string|null>(null);
  const topics=$derived(audience==='parent'?
    ['support','communication','development','wellbeing']:
    ['confidence','teamwork','resilience','learning','wellbeing',...(organization==='lefteria_fc_academy'?['passing_decisions','passing_execution']:[])]);
  $effect(()=>{
    // A changed identity or grant must not retain an editor's private inputs
    // while the same organization remains accessible through School settings.
    void scopeKey;
    success=null;error=null;
    resetHumanDraft();statusFilter='all';
    librarySelection='all';requestedDraft='';closeMobileMenu();
    audience=operator?'player':'parent';topic=operator?'confidence':'support';language='el';ageMin=6;ageMax=12;
  });
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  $effect(()=>{
    const selected=invalidOwner?null:hintedOrganization??scopedAdminOrganization(workspaceUser,defaultOwners);
    if(organization!==selected)organization=selected;
  });
  async function changeOrganization(event:Event){
    const input=event.currentTarget as HTMLSelectElement;
    const next=input.value as HubOrganization;
    if(next===organization)return;
    if(busy||!permitted.includes(next)||!mayLeaveHub()){
      input.value=organization??'';return;
    }
    // Reset inputs only after navigation succeeds and the owner actually changes.
    const destination=new URL(page.url.href);
    destination.searchParams.set('organization_id',next);
    destination.searchParams.delete('draft_id');
    destination.hash=sectionHash;
    confirmedDestination=destination.href;
    try{
      await goto(destination,{reset:false});
    }catch{
      input.value=organization??'';
      error='Δεν ήταν δυνατή η αλλαγή οργανισμού. Δοκιμάστε ξανά.';
    }finally{confirmedDestination=null;}
  }
  $effect(()=>{
    void scopeKey;void reload;
    items=[];detail=null;detailRequest++;inspected=[];showPreview=null;error=null;loading=false;
    listIssue=null;inspecting=false;lastSelection=undefined;
    revisionTitle='';revisionBody='';imageFile=null;imageAlt='';
    // The file-input remount counter is an output, never a load dependency.
    untrack(()=>{imageInputKey++;});
  });
  $effect(()=>{
    const owner=organization;
    if(!browser||!owner||!operator)return;
    const link=takeSchoolDraft(page.url,owner);
    if(!link){requestedDraft='';return;}
    if(activeSection!=='hub-library'||busy)return;
    const key=scopeKey+link.id;
    if(requestedDraft===key)return;
    requestedDraft=key;
    untrack(()=>{
      void selectItem({id:link.id,organization_id:owner});
      void goto(link.clean,{state:page.state,replace:true,reset:false})
        .catch(()=>{error='Δεν ενημερώθηκε ο σύνδεσμος. Επιστρέψτε στον κατάλογο πριν από την ανανέωση.';});
    });
  });
  $effect(()=>{
    // Visiting the library for the first time must not invalidate an in-flight
    // save initiated from the direct draft or AI link.
    const owner=organization;
    void reload;
    if(!browser||!owner||!editorialOrganizations.includes(owner))return;
    if(operator||!opened['hub-library'])return;
    const abort=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const response=await fetch('/api/admin/hub/editorial?organization_id='+owner,{
          credentials:'same-origin',cache:'no-store',signal:abort.signal
        });
        if(abort.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){listIssue='denied';void auth.bootstrap();return;}
        if(!response.ok)throw new Error();
        const data:unknown=await response.json();
        if(!validHubList(data,owner))throw new Error();
        if(!abort.signal.aborted)items=data.items;
      }catch{
        if(!abort.signal.aborted)listIssue='failed';
      }finally{if(!abort.signal.aborted)loading=false;}
    })();
    return()=>abort.abort();
  });
  async function selectItem(item:Pick<HubEditorialItem,'organization_id'|'id'>,button?:HTMLButtonElement){
    const owner=organization,actor=$auth.session?.user.id;
    if(!owner||!canReadEditorial||item.organization_id!==owner||busy)return;
    if(!mayCloseDetail())return;
    const request=++detailRequest;detail=null;inspected=[];showPreview=null;
    inspecting=true;lastSelection=button;
    void tick().then(()=>{if(activeSection==='hub-library')reviewHeading?.focus();});
    revisionTitle='';revisionBody='';imageFile=null;imageAlt='';imageInputKey++;
    error=null;success=null;
    try{
      const reply=await fetch('/api/admin/hub/editorial/'+encodeURIComponent(item.id)+
        '?organization_id='+owner,{credentials:'same-origin',cache:'no-store'});
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      if(reply.status===401){auth.invalidateSession();return;}
      if(reply.status===403){error='Δεν έχετε πρόσβαση σε αυτή την εγγραφή.';void auth.bootstrap();return;}
      if(!reply.ok)throw new Error();
      const data:unknown=await reply.json();
      if(!validHubDetail(data,owner)||data.id!==item.id)throw new Error();
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      detail=data;revisionTitle=data.title;revisionBody=data.body;
    }catch{
      if(request===detailRequest)error='Η εγγραφή δεν φόρτωσε. Επιλέξτε την ξανά.';
    }finally{if(request===detailRequest)inspecting=false;}
  }
  async function runAction(action:'submit-review'|'text-review'|'visual-approve'|'final-approve'|'publish',
      resulting:HubState,decision?:'passed'|'rejected'){
    const source=detail,owner=organization,actor=$auth.session?.user.id;
    if(!source||!owner||source.organization_id!==owner||!manager||busy)return;
    if(revisionDirty){error='Αποθηκεύστε τις αλλαγές πριν από την υποβολή για έλεγχο.';return;}
    const request=detailRequest;
    if(action==='visual-approve'&&source.visuals.some(v=>!inspected.includes(inspectionKey(source,v.id)))){
      error='Ελέγξτε πρώτα κάθε πραγματική εικόνα.';return;
    }
    if(action==='publish'&&!confirm('Να δημοσιευθεί αυτό το εγκεκριμένο άρθρο στην εφαρμογή;'))return;
    busy=true;error=null;success=null;
    try{
      const reply=await fetch('/api/admin/hub/editorial/'+encodeURIComponent(source.id)+
        '/'+action+'?organization_id='+owner,{
          method:'POST',credentials:'same-origin',cache:'no-store',
          headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
          body:JSON.stringify(decision?{version:source.version,decision}:{version:source.version})
        });
      if(reply.status===401){auth.invalidateSession();return;}
      if(reply.status===403){accessDenied(request);return;}
      if(!reply.ok)throw new Error();
      const result:unknown=await reply.json();
      if(!validHubTransition(result,owner,source.id,source.version,resulting))throw new Error();
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      success='Η ενέργεια επιβεβαιώθηκε από το σύστημα.';
      detail=null;inspected=[];showPreview=null;detailRequest++;reload++;
    }catch{if(request===detailRequest)error='Η έγκριση δεν επιβεβαιώθηκε. Ανανεώστε τα στοιχεία πριν ξαναδοκιμάσετε.';}
    finally{busy=false;}
  }
  async function requestAiBrief(){
    const owner=organization,actor=$auth.session?.user.id;
    if(!owner||!canWrite||busy||!Number.isInteger(ageMin)||!Number.isInteger(ageMax)||
       ageMin<6||ageMax>18||ageMax<ageMin||!topics.includes(topic)){
      error='Ελέγξτε την ηλικία και το θέμα της εκπαιδευτικής εντολής.';return;
    }
    const request=detailRequest;
    busy=true;error=null;success=null;
    try{
      const reply=await fetch('/api/admin/hub/ai/education-briefs?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({audience,age_min:ageMin,age_max:ageMax,topic,language})
      });
      if(reply.status===401){auth.invalidateSession();return;}
      if(reply.status===403){accessDenied(request);return;}
      if(!reply.ok)throw new Error();
      const result:unknown=await reply.json();
      if(!result||typeof result!=='object'||Array.isArray(result)||
         (result as Record<string,unknown>).organization_id!==owner||
         (result as Record<string,unknown>).status!=='pending')throw new Error();
      if(request===detailRequest&&organization===owner&&$auth.session?.user.id===actor)
        success='Η εντολή καταχωρίστηκε. Η παραγωγή AI είναι ανενεργή μέχρι να ενεργοποιηθεί με ασφάλεια στο δοκιμαστικό περιβάλλον.';
    }catch{if(request===detailRequest)error='Η εντολή δεν καταχωρίστηκε ή δεν επιβεβαιώθηκε.';}
    finally{busy=false;}
  }

  async function createHumanDraft(){
    const owner=organization,actor=$auth.session?.user.id;
    if(!owner||!canWrite||busy)return;
    const request=detailRequest;
    const title=humanTitle.trim(),body=humanBody.trim();
    const unsafe=(value:string)=>Array.from(value).some(char=>/\p{Cc}/u.test(char));
    if(!title||title.length>180||unsafe(title)||!body||body.length>20000||unsafe(body)||
       !(humanParent||humanPlayer)||
       (humanAgeRestricted&&(!Number.isInteger(humanAgeMin)||!Number.isInteger(humanAgeMax)||
         humanAgeMin<4||humanAgeMax>99||humanAgeMin>humanAgeMax))){
      error='Συμπληρώστε τίτλο και κείμενο χωρίς χαρακτήρες ελέγχου ή αλλαγές γραμμής, επιλέξτε κοινό και ελέγξτε τυχόν όρια ηλικίας.';
      return;
    }
    if(!mayCloseDetail())return;
    busy=true;error=null;success=null;
    try{
      const response=await fetch('/api/admin/hub/editorial?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({
          kind:humanKind,title,body,audience_parent:humanParent,audience_player:humanPlayer,
          age_min:humanAgeRestricted?humanAgeMin:null,age_max:humanAgeRestricted?humanAgeMax:null
        })
      });
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){accessDenied(request);return;}
      if(response.status!==201)throw new Error();
      const result:unknown=await response.json();
      if(!result||typeof result!=='object'||Array.isArray(result)||
         (result as Record<string,unknown>).organization_id!==owner||
         (result as Record<string,unknown>).status!=='ai_draft'||
         (result as Record<string,unknown>).kind!==humanKind)throw new Error();
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      resetHumanDraft();success='Το ανθρώπινο πρόχειρο αποθηκεύτηκε ιδιωτικά. Απαιτείται ξεχωριστός έλεγχος και δημοσίευση.';
      statusFilter='ai_draft';reload++;
      if(operator){librarySelection='ai_draft';libraryVersion++;switchSection('hub-library');}
    }catch{if(request===detailRequest)error='Η αποθήκευση του προχείρου δεν επιβεβαιώθηκε. Ελέγξτε τα στοιχεία και ανανεώστε.';}
    finally{busy=false;}
  }

  function reviewInputValid(title:string,body:string):boolean{
    return title.length>=1&&title.length<=180&&body.length>=1&&body.length<=20000&&
      !Array.from(title+body).some(char=>/\p{Cc}/u.test(char));
  }
  async function reviseDraft(){
    const source=detail,owner=organization,actor=$auth.session?.user.id;
    if(!source||!owner||!canWrite||busy||source.status!=='ai_draft'||source.organization_id!==owner)return;
    const request=detailRequest;
    const title=revisionTitle.trim(),body=revisionBody.trim();
    if(!reviewInputValid(title,body)){
      error='Ο τίτλος ή το κείμενο είναι άκυρο. Το υπάρχον API δεν υποστηρίζει αλλαγές γραμμής.';return;
    }
    if(title===source.title&&body===source.body){error='Δεν υπάρχουν αλλαγές προς αποθήκευση.';return;}
    if(imageDirty&&!confirm('Να αποθηκευτεί μόνο το κείμενο; Η επιλογή εικόνας θα διαγραφεί.'))return;
    busy=true;error=null;success=null;
    try{
      const response=await fetch('/api/admin/hub/editorial/'+encodeURIComponent(source.id)+
        '/revise?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({version:source.version,title,body})
      });
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){accessDenied(request);return;}
      if(!response.ok)throw new Error();
      const result:unknown=await response.json();
      if(!validHubTransition(result,owner,source.id,source.version,'ai_draft'))throw new Error();
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      success='Η νέα έκδοση του προχείρου αποθηκεύτηκε και απαιτεί νέο έλεγχο.';
      detail=null;inspected=[];showPreview=null;detailRequest++;reload++;
    }catch{if(request===detailRequest)error='Η αναθεώρηση δεν επιβεβαιώθηκε. Ανακτήστε πρώτα τη νεότερη έκδοση.';}
    finally{busy=false;}
  }
  async function quarantineImage(){
    const source=detail,owner=organization,actor=$auth.session?.user.id;
    if(!source||!owner||!canWrite||busy||source.status!=='ai_draft'||source.organization_id!==owner)return;
    const request=detailRequest;
    const file=imageFile,alt=imageAlt.trim();
    if(!file||file.type!=='image/jpeg'||file.size<4||file.size>1048576||
       !alt||alt.length>500||Array.from(alt).some(char=>/\p{Cc}/u.test(char))){
      error='Απαιτείται εικόνα JPEG έως 1 MB και περιγραφή χωρίς χαρακτήρες ελέγχου.';return;
    }
    if(textDirty&&!confirm('Να σταλεί μόνο η εικόνα; Οι αλλαγές στο κείμενο θα χαθούν.'))return;
    busy=true;error=null;success=null;
    try{
      const bytes=new Uint8Array(await file.arrayBuffer());
      if(request!==detailRequest||!canWrite||organization!==owner||$auth.session?.user.id!==actor)return;
      if(bytes.length!==file.size||bytes[0]!==255||bytes[1]!==216||
         bytes[bytes.length-2]!==255||bytes[bytes.length-1]!==217)throw new Error();
      const chunks:string[]=[];
      for(let start=0;start<bytes.length;start+=8192)
        chunks.push(String.fromCharCode(...bytes.subarray(start,start+8192)));
      const response=await fetch('/api/admin/hub/editorial/'+encodeURIComponent(source.id)+
        '/images/quarantine?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({version:source.version,base64:btoa(chunks.join('')),alt_text:alt})
      });
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){accessDenied(request);return;}
      if(response.status!==201)throw new Error();
      const result:unknown=await response.json();
      if(!result||typeof result!=='object'||Array.isArray(result)||
         (result as Record<string,unknown>).content_id!==source.id||
         (result as Record<string,unknown>).organization_id!==owner||
         (result as Record<string,unknown>).status!=='quarantined')throw new Error();
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      imageFile=null;imageAlt='';imageInputKey++;
      success='Η εικόνα αποθηκεύτηκε σε καραντίνα. Απαιτείται ξεχωριστός πραγματικός έλεγχος.';
      detail=null;inspected=[];showPreview=null;detailRequest++;reload++;
    }catch{if(request===detailRequest)error='Η μεταφόρτωση δεν επιβεβαιώθηκε. Ελέγξτε το JPEG και την τρέχουσα έκδοση.';}
    finally{busy=false;}
  }
  async function returnRejectedForRevision(){
    const source=detail,owner=organization,actor=$auth.session?.user.id;
    if(!source||!owner||!manager||busy||source.organization_id!==owner||
       source.status!=='review_required'||
       (source.text_review!=='rejected'&&source.visual_review!=='rejected'))return;
    const request=detailRequest;
    if(!confirm('Να επιστραφεί το απορριφθέν περιεχόμενο για διόρθωση;'))return;
    busy=true;error=null;success=null;
    try{
      const response=await fetch('/api/admin/hub/editorial/'+encodeURIComponent(source.id)+
        '/return-for-revision?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({version:source.version})
      });
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){accessDenied(request);return;}
      if(!response.ok)throw new Error();
      const result:unknown=await response.json();
      if(!validHubTransition(result,owner,source.id,source.version,'ai_draft')||
         (result as Record<string,unknown>).requires_revision!==true)throw new Error();
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      success='Το άρθρο επιστράφηκε ως πρόχειρο για νέα επεξεργασία.';
      detail=null;inspected=[];showPreview=null;detailRequest++;reload++;
    }catch{if(request===detailRequest)error='Η επιστροφή για διόρθωση δεν επιβεβαιώθηκε.';}
    finally{busy=false;}
  }
  async function rejectImage(mediaId:string){
    const source=detail,owner=organization,actor=$auth.session?.user.id;
    if(!source||!owner||!manager||busy||source.organization_id!==owner||
       source.status!=='review_required'||
       !source.visuals.some(media=>media.id===mediaId&&media.moderation==='quarantined'))return;
    const request=detailRequest;
    if(!confirm('Να απορριφθεί αυτή η εικόνα και να απαιτηθεί διόρθωση;'))return;
    busy=true;error=null;success=null;
    try{
      const response=await fetch('/api/admin/hub/editorial/'+encodeURIComponent(source.id)+
        '/images/'+encodeURIComponent(mediaId)+'/reject?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({version:source.version})
      });
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){accessDenied(request);return;}
      if(!response.ok)throw new Error();
      const result:unknown=await response.json();
      if(!validHubTransition(result,owner,source.id,source.version,'review_required')||
         (result as Record<string,unknown>).media_id!==mediaId||
         (result as Record<string,unknown>).visual_review!=='rejected')throw new Error();
      if(request!==detailRequest||organization!==owner||$auth.session?.user.id!==actor)return;
      success='Η εικόνα απορρίφθηκε. Επιστρέψτε το άρθρο για διόρθωση.';
      detail=null;inspected=[];showPreview=null;detailRequest++;reload++;
    }catch{if(request===detailRequest)error='Δεν επιβεβαιώθηκε η απόρριψη εικόνας.';}
    finally{busy=false;}
  }
</script>
<svelte:head><title>PlayerX · Διαχείριση σχολής</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame active="hub" user={$auth.session.user} busy={$auth.busy||busy}
    onLogout={()=>{if(mayLeaveHub())void auth.logout();}}>
    <div class="hub-editor" class:school={operator} data-testid="hub-editorial-workspace">
      {#if !operator}
      <header class="admin-workspace-intro">
        <h1>Σχολή Ποδοσφαίρου</h1>
        {#if !dedicated&&organization&&!invalidOwner}
          <a class="task-link" href={'/admin/playerx?organization_id='+organization+sectionHash}>Πίνακας PlayerX</a>
        {/if}
      </header>
      {/if}
      {#if permitted.length&&invalidOwner}
        <p class="error" role="alert">Ο οργανισμός στον σύνδεσμο δεν είναι διαθέσιμος για τον λογαριασμό σας.</p>
        <a class="task-link" href={schoolPath}>Άνοιγμα διαθέσιμου οργανισμού</a>
      {:else if permitted.length}
        <div class="toolbar" class:schooltools={operator}>
          {#if operator}
            <div class="title"><span>Σχολή Ποδοσφαίρου</span><h1 id="px-heading" tabindex="-1">{sectionLabels[activeSection]}</h1></div>
          {/if}
          {#if permitted.length>1}
            <label>Οργανισμός<select data-testid="admin-hub-organization-select" value={organization??''} onchange={changeOrganization} disabled={busy}>
              {#each permitted as org}<option value={org}>{org==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC · Πρώτη ομάδα':'ΛΕΥΤΕΡΙΑ FC Academy'}</option>{/each}
            </select></label>
          {:else}<span class="admin-organization-context-label" data-testid="admin-hub-organization">{organization==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC · Πρώτη ομάδα':organization==='lefteria_fc_academy'?'ΛΕΥΤΕΡΙΑ FC Academy':'Δεν υπάρχει εξουσιοδοτημένος οργανισμός'}</span>{/if}

        </div>

        <div class:schoolgrid={operator}>
        {#if operator}
          <button type="button" class="schoolmenu" aria-controls="schoolnav" aria-expanded={menuOpen}
            onclick={()=>menuOpen=!menuOpen}><PublicIcon name={menuOpen?'close':'menu'} size={18}/> Μενού σχολής</button>
        {/if}
        <nav class={operator?'schoolnav':'admin-workspace-tabs'} class:open={menuOpen}
          id="schoolnav" aria-label="Εργασίες Σχολής Ποδοσφαίρου" data-testid="admin-hub-workspace-navigation">
          {#each sections as section}
            <a href={'#'+section} class:create-lesson={section==='hub-create'&&!operator}
              aria-current={activeSection===section?'page':undefined} onclick={event=>selectSection(event,section)}>
              {#if operator}<PublicIcon name={sectionIcons[section]} size={18}/>{/if}
              {operator&&section==='hub-ai'?'Μεμονωμένη εντολή':sectionLabels[section]}
            </a>
          {/each}
          {#if canReadEditorial}
            <a href={quizPath+'?organization_id='+organization} aria-label="Εβδομαδιαία κουίζ ποδοσφαίρου">
              {#if operator}<PublicIcon name="target" size={18}/>{/if}Κουίζ
            </a>
          {/if}
        </nav>
        <div class:schoolbody={operator}>
        {#if operator&&organization}
          {#key scopeKey}
            {#if activeSection==='px-overview'}
              {#if canWrite}
                <div class="quick">
                  <button type="button" class="addlesson" disabled={busy} onclick={newLesson}><PublicIcon name="pencil" size={17}/> {humanTitle||humanBody?'Συνέχεια προχείρου':'Νέο μάθημα'}</button>
                  <button type="button" onclick={()=>switchSection('px-studio')}><PublicIcon name="target" size={18}/> Unity & AI</button>
                  <button type="button" onclick={()=>switchSection('px-reading')}><PublicIcon name="eye" size={18}/> Φάσεις εβδομάδας</button>
                  <a href={quizPath+'?organization_id='+organization}><PublicIcon name="target" size={18}/> Κουίζ & τεστ</a>
                  {#if canReviewAcademy}<button type="button" onclick={()=>switchSection('hub-review')}>Σύνδεση μαθήματος & τεστ</button>{/if}
                  <button type="button" onclick={()=>switchSection('hub-curriculum')}>Αίθουσες μαθημάτων</button>
                </div>
              {/if}
              {#key reload}
                <PlayerXCatalog {organization} overview {busy} {canWrite} onOpen={openReview} onFilter={showLibrary}
                  onCreate={newLesson} onExpired={()=>auth.invalidateSession()} onRevoked={()=>void auth.bootstrap()}/>
              {/key}
            {:else if activeSection==='px-studio'&&documentVisible&&!adultSuspended}
              <PlayerXStudio bind:this={studioPanel} {organization} canWrite={schoolAccessWrite} {quizPath}
                openAgents={()=>switchSection('px-agents')} openLibrary={()=>showLibrary('all')}
                onExpired={()=>auth.invalidateSession()} onRevoked={()=>void auth.bootstrap()}/>
            {:else if activeSection==='px-reading'&&documentVisible&&!adultSuspended}
              <PlayerXReading bind:this={readingPanel} {organization} canWrite={schoolAccessWrite}
                onExpired={()=>auth.invalidateSession()} onRevoked={()=>void auth.bootstrap()}/>
            {:else if activeSection==='px-learners'&&documentVisible&&!adultSuspended}
              <PlayerXLearners {organization} canWrite={schoolAccessWrite}
                onExpired={()=>auth.invalidateSession()} onRevoked={()=>void auth.bootstrap()}/>
            {/if}
            {#if activeSection==='px-agents'||agentDirty}
              <div hidden={activeSection!=='px-agents'}>
                <PlayerXAgents bind:this={agentPanel} organizationId={organization} canWrite={schoolAccessWrite}
                  onExpired={()=>auth.invalidateSession()} onRevoked={()=>void auth.bootstrap()}/>
              </div>
            {/if}
          {/key}
        {/if}
        {#if success}<p class="success" role="status">{success}</p>{/if}
        {#if error}<p class="error" role="alert">{error}</p>{/if}
        {#if canSchoolSettings&&activeSection==='hub-settings'&&documentVisible&&!adultSuspended}
          <div id="hub-settings" data-workspace-panel>
            {#key JSON.stringify([$auth.session.user.id,$auth.session.user.role,organization])}
              <AdminTrainingSchoolSettings actorId={$auth.session.user.id} canEdit={canReviewAcademy||schoolWriter} {schoolManager}
                canReview={canReviewAcademy} canReadContent={canReadEditorial} canWriteContent={canWrite} {quizPath}
                onExpired={()=>auth.invalidateSession()} onRevoked={()=>void auth.bootstrap()}/>
            {/key}
          </div>
        {/if}
        {#if canReadEditorial}
        {#if organization==='lefteria_fc_academy'&&$auth.session.user.role==='super_admin'&&hasAdminPermission($auth.session.user.permissions,'academy:write')}
          <div id="hub-review" data-workspace-panel hidden={activeSection!=='hub-review'}>
            {#if opened['hub-review']}{#key $auth.session.user.id}<AdminTrainingReview/>{/key}{/if}
          </div>
        {/if}
        {#if canReviewAcademy&&activeSection==='hub-adult'&&documentVisible&&!adultSuspended}
          <div id="hub-adult" data-workspace-panel>
            {#key $auth.session}{#key adultEntry}
              <AdminTrainingAdultEditorial initialInspect={adultInitialInspect}/>
              {#if data.academyWebAdminAgeOperatorEnabled===true}
                {#key reload}<AcademyPairedCutoffOperator/>{/key}
              {/if}
            {/key}{/key}
          </div>
        {/if}
        {#if canWrite}
          <section id="hub-create" data-workspace-panel hidden={activeSection!=='hub-create'} class="panel" aria-labelledby="human-draft-title">
            <h2 id="human-draft-title">Νέο πρόχειρο</h2>
            <p class="hint">Το υλικό σας παραμένει ιδιωτικό μέχρι να εγκριθεί και να δημοσιευτεί.</p>
            <div class="fields">
              <label>Τύπος περιεχομένου
                <select bind:value={humanKind} disabled={busy}>
                  <option value="article">Άρθρο</option>
                  <option value="drill">Άσκηση</option>
                  <option value="course">Μάθημα</option>
                  <option value="video">Βίντεο · κείμενο</option>
                  <option value="visual">Εικαστικό · περιγραφή</option>
                </select>
              </label>
              <label><span>Τίτλος (μέχρι 180 χαρακτήρες)</span>
                <input bind:value={humanTitle} disabled={busy} maxlength="180" placeholder="Τίτλος μαθήματος"/>
              </label>
            </div>
            <label>Περιεχόμενο (μέχρι 20.000 χαρακτήρες)
              <textarea bind:value={humanBody} disabled={busy} maxlength="20000" rows="5" placeholder="Κείμενο προς ανθρώπινο έλεγχο"></textarea>
            </label>
            <p class="hint">Μία παράγραφος, χωρίς αλλαγές γραμμής.</p>
            <div class="fields">
              <label class="check"><input type="checkbox" bind:checked={humanParent} disabled={busy}/> Θεματολογία γονέων</label>
              <label class="check"><input type="checkbox" bind:checked={humanPlayer} disabled={busy}/> Θεματολογία αθλητών</label>
              <ContextHint label="Πώς επηρεάζει το κοινό τη δημοσίευση;" context={[$auth.session?.user.id,organization,activeSection].join(":")} text="Χωρίς ηλικιακό περιορισμό το εγκεκριμένο άρθρο μπορεί να προταθεί και σε συνδρομητές. Η επιλογή κοινού δεν δίνει δικαιώματα πρόσβασης σε στοιχεία παιδιών."/>
              <label class="check"><input type="checkbox" bind:checked={humanAgeRestricted} disabled={busy}/> Ειδικό ηλικιακό εύρος</label>
              {#if humanAgeRestricted}
                <label>Από <input type="number" min="4" max="99" bind:value={humanAgeMin} disabled={busy}/></label>
                <label>Έως <input type="number" min="4" max="99" bind:value={humanAgeMax} disabled={busy}/></label>
              {/if}
            </div>
            <button type="button" disabled={busy||!humanTitle.trim()||!humanBody.trim()||!(humanParent||humanPlayer)}
              onclick={()=>void createHumanDraft()}>Αποθήκευση ιδιωτικού προχείρου</button>
          </section>
        {/if}
        {#if canWrite}
          <section id="hub-ai" data-workspace-panel hidden={activeSection!=='hub-ai'} class="panel">
            <h2>Νέα εντολή AI</h2>
            <p class="hint">Η εντολή καταχωρίζεται για επεξεργασία. Δεν δημοσιεύει υλικό ούτε περιλαμβάνει στοιχεία παιδιών ή προπονητών.</p>
            <div class="fields">
              <label>Για ποιον
                <select bind:value={audience} onchange={()=>topic=audience==='parent'?'support':'confidence'}>
                  <option value="parent">Γονείς</option><option value="player">Αθλητές</option>
                </select>
              </label>
              <label>Θέμα
                <select bind:value={topic}>{#each topics as item}<option value={item}>{topicLabels[item]}</option>{/each}</select>
              </label>
              <label>Γλώσσα
                <select bind:value={language}><option value="el">Ελληνικά</option><option value="en">English</option></select>
              </label>
              <label>Ηλικία από<input type="number" min="6" max="18" bind:value={ageMin}/></label>
              <label>Ηλικία έως<input type="number" min="6" max="18" bind:value={ageMax}/></label>
            </div>
            <button type="button" disabled={busy} onclick={()=>void requestAiBrief()}>Καταχώριση πρόχειρης εντολής</button>
          </section>
        {/if}
        <div id="hub-library" data-workspace-panel hidden={activeSection!=='hub-library'} class="layout" class:reading={!!detail||inspecting}>
          {#if operator&&organization}
            {#if activeSection==='hub-library'}
              {#key [scopeKey,reload,libraryVersion].join(':')}
                <div class="library">
                  <PlayerXCatalog {organization} {busy} {canWrite} initial={librarySelection} selected={detail?.id}
                    onOpen={openReview} onFilter={showLibrary} onCreate={newLesson}
                    onExpired={()=>auth.invalidateSession()} onRevoked={()=>void auth.bootstrap()}/>
                </div>
              {/key}
            {/if}
          {:else}
          <section class="panel library" aria-labelledby="editor-list-title">
            <h2 id="editor-list-title">Πρόχειρα & δημοσιεύσεις</h2>
            {#if loading||!opened['hub-library']}
              <p role="status">Φόρτωση υλικού…</p>
            {:else if listIssue==='denied'}
              <p class="error" role="alert" data-testid="hub-library-denied">Δεν έχετε πρόσβαση στο υλικό αυτού του οργανισμού.</p>
              <button type="button" disabled={busy} onclick={refreshLibrary}>Επανέλεγχος πρόσβασης</button>
            {:else if listIssue==='failed'}
              <p class="error" role="alert" data-testid="hub-library-error">Η βιβλιοθήκη δεν φόρτωσε. Δοκιμάστε ξανά.</p>
              <button type="button" disabled={busy} onclick={refreshLibrary}>Νέα προσπάθεια</button>
            {:else}
              <div class="fields">
                {#if items.length}
                  <label>Κατάσταση
                    <select bind:value={statusFilter} disabled={busy}>
                      <option value="all">Όλες ({items.length})</option>
                      {#each Object.entries(statusLabels) as [key,value]}
                        <option value={key}>{value} ({items.filter(item=>item.status===key).length})</option>
                      {/each}
                    </select>
                  </label>
                {/if}
                <button type="button" disabled={busy} onclick={refreshLibrary}>Ανανέωση</button>
              </div>
              {#if items.length===0}
                <div class="admin-hint-row">
                  <p role="status" data-testid="hub-library-empty">Δεν υπάρχουν καταχωρίσεις.</p>
                  <ContextHint label="Καταχώριση υλικού" context={[$auth.session?.user.id,organization,activeSection].join(':')}
                    text="Τα αρχεία προετοιμασίας χρειάζονται καταχώριση και έλεγχο."/>
                </div>
              {:else}
                <p class="hint" role="status">{filteredItems.length} από {items.length} εγγραφές · έως 100 πιο πρόσφατες</p>
                {#if statusFilter!=='all'}
                  {#if filteredItems.length===0}
                    <p data-testid="hub-library-filtered">Δεν υπάρχουν εγγραφές με αυτή την κατάσταση.</p>
                  {/if}
                  <button type="button" disabled={busy} onclick={()=>statusFilter='all'}>Εμφάνιση όλων</button>
                {/if}
              {/if}
            <ul class="drafts">
              {#each filteredItems as item (item.id)}
                <li>
                  <button type="button" disabled={busy} aria-current={detail?.id===item.id?'true':undefined} onclick={event=>void selectItem(item,event.currentTarget)}>
                    <strong>{item.title}</strong>
                    <span>{kindLabels[item.kind]} · {statusLabels[item.status]} · {item.audience_parent?'Γονείς ':''}{item.audience_player?'Αθλητές':''}</span>
                  </button>
                </li>
              {/each}
            </ul>
            {/if}
          </section>
          {/if}
          {#if inspecting||detail}
          <section class="panel" aria-labelledby="editor-review-title">
            <button type="button" disabled={busy} onclick={closeDetail}>Επιστροφή στη λίστα</button>
            <h2 id="editor-review-title" tabindex="-1" bind:this={reviewHeading}>Έλεγχος υλικού</h2>
            {#if detail}
              <p class="meta">{kindLabels[detail.kind]} · {statusLabels[detail.status]} · Έκδοση {detail.version} · {detail.provenance==='ai'?'AI':'Συντάκτης'}</p>
              <h3>{detail.title}</h3>
              <p class="article-body">{detail.body}</p>
              <p>Κείμενο · <strong>{reviewLabels[detail.text_review]}</strong> · Εικόνες · <strong>{reviewLabels[detail.visual_review]}</strong></p>
              {#if canWrite&&detail.status==='ai_draft'}
                <section class="revision" aria-labelledby="hub-revision-title">
                  <h3 id="hub-revision-title">Διόρθωση ιδιωτικού προχείρου</h3>
                  <label>Τίτλος <input maxlength="180" bind:value={revisionTitle} disabled={busy}/></label>
                  <label>Κείμενο <textarea maxlength="20000" rows="6" bind:value={revisionBody} disabled={busy}></textarea></label>
                  <p class="hint">Κάθε αλλαγή δημιουργεί νέα έκδοση. Οι προηγούμενες εγκρίσεις δεν μεταφέρονται.</p>
                  <button type="button" disabled={busy||!revisionTitle.trim()||!revisionBody.trim()}
                    onclick={()=>void reviseDraft()}>Αποθήκευση νέας έκδοσης</button>
                </section>
                <section class="revision" aria-labelledby="hub-image-title">
                  <h3 id="hub-image-title">Προσθήκη εικόνας για έλεγχο</h3>
                  <p class="hint">JPEG έως 1 MB. Ο διακομιστής αφαιρεί μη ασφαλή μεταδεδομένα και κρατά την εικόνα σε καραντίνα μέχρι ανθρώπινη έγκριση.</p>
                  {#key imageInputKey}
                    <label>Εικόνα JPEG
                      <input type="file" accept="image/jpeg" disabled={busy} onchange={event=>imageFile=event.currentTarget.files?.[0]??null}/>
                    </label>
                  {/key}
                  <label>Εναλλακτικό κείμενο
                    <input maxlength="500" bind:value={imageAlt} disabled={busy} placeholder="Περιγράψτε τι απεικονίζεται"/>
                  </label>
                  <button type="button" disabled={busy||!imageFile||!imageAlt.trim()}
                    onclick={()=>void quarantineImage()}>Αποστολή για έλεγχο εικόνας</button>
                </section>
              {/if}
              {#if detail.visuals.length}
                <h3>Εικαστικά προς έλεγχο</h3>
                {#each detail.visuals as media (media.id)}
                  {@const proof=inspectionKey(detail,media.id)}
                  <div class="image-review">
                    <p>{media.alt_text??'Χωρίς εναλλακτικό κείμενο'} · {media.moderation==='quarantined'?'Σε αναμονή ελέγχου':media.moderation==='reviewed'?'Ελέγχθηκε':'Απορρίφθηκε'}</p>
                    {#if media.moderation==='quarantined'}
                      <button type="button" onclick={()=>{showPreview=proof;inspected=inspected.filter(id=>id!==proof);}}>Άνοιγμα πραγματικής εικόνας για έλεγχο</button>
                      {#if manager&&detail.status==='review_required'}
                        <button type="button" disabled={busy} onclick={()=>void rejectImage(media.id)}>Απόρριψη εικόνας</button>
                      {/if}
                      {#if showPreview===proof}
                        <img alt={media.alt_text??'Εικαστικό προς έλεγχο'} loading="lazy"
                          src={'/api/admin/hub/editorial/'+detail.id+'/images/'+media.id+'/preview?organization_id='+detail.organization_id+'&revision_id='+detail.revision_id+'&version='+detail.version}
                          onload={()=>{
                            if(detail&&organization===detail.organization_id&&
                               showPreview===proof&&inspectionKey(detail,media.id)===proof)
                              inspected=[...new Set([...inspected,proof])];
                          }}
                          onerror={()=>{inspected=inspected.filter(id=>id!==proof);}}/>
                      {/if}
                    {/if}
                  </div>
                {/each}
              {/if}
              {#if manager&&detail.status==='ai_draft'}
                <button type="button" disabled={busy} onclick={()=>void runAction('submit-review','review_required')}>Υποβολή για έλεγχο</button>
              {/if}
              {#if manager&&detail.status==='review_required'}
                {#if detail.text_review==='pending'}
                  <button type="button" disabled={busy} onclick={()=>void runAction('text-review','review_required','passed')}>Έγκριση κειμένου</button>
                  <button type="button" disabled={busy} onclick={()=>void runAction('text-review','review_required','rejected')}>Απόρριψη κειμένου</button>
                {/if}
                {#if detail.visual_review==='pending'}
                  <button type="button" disabled={busy} onclick={()=>void runAction('visual-approve','review_required')}>Έγκριση οπτικού ελέγχου</button>
                {/if}
                {#if detail.visual_review==='passed'&&detail.text_review==='passed'}
                  <button type="button" disabled={busy} onclick={()=>void runAction('final-approve','approved')}>Τελική ανθρώπινη έγκριση</button>
                {/if}
              {/if}
              {#if manager&&detail.status==='review_required'&&
                (detail.text_review==='rejected'||detail.visual_review==='rejected')}
                <button type="button" disabled={busy} onclick={()=>void returnRejectedForRevision()}>Επιστροφή για διόρθωση</button>
              {/if}
              {#if manager&&detail.status==='approved'}
                <button type="button" disabled={busy} onclick={()=>void runAction('publish','published')}>Δημοσίευση στην εφαρμογή</button>
              {/if}
            {:else}
              <p role="status">Φόρτωση εγγραφής…</p>
            {/if}
          </section>
          {/if}
        </div>
        {#if ($auth.session.user.role==='super_admin'||schoolWriter) && organization}
          <div id="hub-curriculum" data-workspace-panel hidden={activeSection!=='hub-curriculum'}>{#if opened['hub-curriculum']}{#key $auth.session.user.id+':'+organization}
            <AdminClassroomCurriculum {organization} actorId={$auth.session.user.id}
              onExpired={()=>auth.invalidateSession()}
              onRevoked={()=>void auth.bootstrap()}/>
          {/key}{/if}</div>
        {/if}
        {#if !schoolManager}
        <section id="hub-fans" data-workspace-panel hidden={activeSection!=='hub-fans'} class="panel fan-note" aria-labelledby="fan-title">
          <div class="toolbar">
            <h2 id="fan-title">Συνδρομές φιλάθλων</h2>
            <ContextHint label="Τι περιλαμβάνει η συνδρομή;" context={[$auth.session?.user.id,organization,activeSection].join(":")}>
            <p>Η επιλογή θεματολογίας γονέα ή αθλητή παρέχει πρόσβαση σε υλικό, <strong>όχι αλλαγή ρόλου ή εξουσιοδότηση κηδεμόνα.</strong></p>
            <p>Η επισκόπηση συνδρομών είναι διαθέσιμη μόνο σε Super Admin, χωρίς στοιχεία συνδρομητών. Η σελίδα δεν πραγματοποιεί επαναλαμβανόμενες χρεώσεις.</p>
          </ContextHint>
          </div>
          {#if $auth.session.user.role==='super_admin'&&
            hasAdminPermission($auth.session.user.permissions,'finance:read')}
            <p><a href={'/admin/hub/subscriptions?organization_id='+organization}>Συγκεντρωτική επισκόπηση συνδρομών & επαληθευμένων πληρωμών</a></p>
          {/if}
          <p>Λειτουργεί μόνο η δοκιμαστική ροή Payabl. Μόνο οι επιβεβαιωμένες πληρωμές ενεργοποιούν συνδρομές.</p>
        </section>
        {/if}
        {/if}
        </div>
        </div>
      {:else}
        <p>Δεν έχετε δικαιώματα διαχείρισης Σχολής Ποδοσφαίρου ή εκπαιδευτικού υλικού σε κάποιον οργανισμό.</p>
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
  .schoolgrid{display:grid;grid-template-columns:clamp(190px,17vw,235px) minmax(0,1fr);align-items:start;gap:clamp(18px,2.6vw,42px)}
  .school .schooltools{margin:0 0 24px;gap:12px;padding-bottom:18px;border-bottom:1px solid var(--admin-line)}
  .schooltools label{display:flex;align-items:center;gap:10px}
  .title span{font-size:.875rem;color:var(--admin-muted)}
  .school .title h1{font-size:clamp(1.7rem,2.8vw,2.35rem);line-height:1.12;margin:4px 0 0}
  .schoolnav{display:grid;gap:4px;position:sticky;top:14px;max-height:calc(100dvh - 28px);overflow:auto}
  .schoolnav a,.quick a,.quick button,.school button.schoolmenu{display:flex;gap:10px;align-items:center;color:var(--admin-muted);font:600 .9375rem/1.3 var(--admin-type);min-height:46px;padding:10px 12px;border-radius:var(--admin-radius);text-decoration:none}
  .schoolnav a:hover,.quick a:hover,.quick button:hover{background:var(--admin-soft);color:var(--admin-text)}
  .schoolnav a[aria-current]{background:var(--admin-tint);color:var(--playerx-green);box-shadow:inset 3px 0 var(--playerx-green)}
  .schoolbody,.school .library{min-width:0}
  .quick{display:flex;flex-wrap:wrap;gap:8px;margin-bottom:16px}
  .quick a,.quick button{margin:0;border:1px solid var(--admin-line);color:var(--admin-text);background:var(--admin-surface)}
  .quick button.addlesson{background:var(--playerx-green);color:var(--playerx-black);border-color:var(--playerx-green)}
  .quick button.addlesson:hover{background:var(--admin-tint);color:var(--playerx-green)}
  .school button.schoolmenu{display:none}
  .school .layout{margin-top:0}
  @media(max-width:1020px){
    .schoolgrid{grid-template-columns:minmax(0,1fr);gap:14px}
    .school button.schoolmenu{display:flex;width:100%;margin:0;background:var(--admin-surface);border-color:var(--admin-line);color:var(--admin-text)}
    .schoolnav{position:static;max-height:none;grid-template-columns:repeat(2,minmax(0,1fr))}
    .schoolnav:not(.open){display:none}
    .schoolnav a{padding:10px 6px;font-size:.875rem;overflow-wrap:anywhere}
    .school .schooltools{margin-bottom:14px;padding-bottom:12px}
    .quick a,.quick button{font-size:.875rem;padding:8px 12px}
    .school .quick{gap:6px;margin-bottom:10px}
  }
  .hub-editor{width:100%;max-width:none;min-width:0;box-sizing:border-box;margin:0;padding:0;color:var(--admin-text)}
  .hub-editor p{line-height:1.6}
  [data-workspace-panel][hidden]{display:none!important}
  .toolbar,.fields{display:flex;gap:14px;flex-wrap:wrap;align-items:end;margin:16px 0}
  .toolbar{justify-content:space-between;align-items:center}
  .task-link{align-content:center;min-height:44px;cursor:pointer;color:var(--admin-accent);font-weight:600}
  .task-link{display:inline-flex;align-items:center;text-underline-offset:.2em}
  .create-lesson::before{content:'+';margin-inline-end:4px}
  .library .hint{font-size:.875rem;max-width:62ch}
  label{display:grid;gap:7px;font-size:13px;min-width:0;max-width:100%}
  select,input:not([type="checkbox"]),textarea{box-sizing:border-box;min-height:44px;min-width:0;max-width:100%;padding:9px;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:8px}
  textarea{width:100%;max-width:100%;resize:vertical;font:inherit;line-height:1.55}
  .check{display:flex;align-items:center;gap:9px;min-height:44px}
  .check input{width:18px;height:18px;accent-color:var(--admin-accent)}
  .hint{font-size:12px;color:var(--admin-muted)}
  .fan-note{margin-top:18px}
  .revision{border:1px solid var(--admin-line);padding:14px;border-radius:10px;margin:15px 0;display:grid;gap:10px}
  button{min-height:44px;padding:10px 14px;border:1px solid var(--admin-accent-border);border-radius:8px;background:var(--admin-tint);color:var(--admin-accent);font-weight:600;cursor:pointer;margin:3px}
  button:disabled{opacity:.45;cursor:default}
  :is(button,a):focus-visible{outline:2px solid var(--admin-accent);outline-offset:3px}
  .layout{display:grid;grid-template-columns:minmax(0,1fr);gap:18px;margin-top:18px}
  .layout.reading{grid-template-columns:minmax(260px,1fr) minmax(0,1.6fr)}
  .panel{min-width:0;overflow-wrap:anywhere;padding:18px;background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius)}
  .panel h2{margin-top:0}
  .drafts{list-style:none;padding:0;display:grid;gap:10px;max-height:600px;overflow:auto;grid-template-columns:minmax(0,1fr)}
  .drafts button[aria-current]{background:var(--admin-tint);border-color:var(--admin-accent)}
  .drafts button:focus-visible{outline-offset:-3px}
  .drafts button{width:100%;text-align:left;display:grid;gap:7px;background:var(--admin-elevated);margin:0}
  .drafts span,.meta{font-size:12px;color:var(--admin-muted)}
  .article-body{white-space:pre-wrap;overflow-wrap:anywhere;font-size:14px;line-height:1.7}
  .image-review{border:1px solid var(--admin-line);padding:12px;border-radius:10px;margin:12px 0}
  .image-review img{display:block;max-width:100%;max-height:450px;object-fit:contain;margin-top:12px}
  .error,.success{padding:14px;border-radius:10px;border:1px solid var(--admin-line)}
  .error{color:var(--admin-error-ink)}.success{color:var(--admin-success-ink)}
  @media(max-width:780px){
    .layout.reading{grid-template-columns:minmax(0,1fr)}
    .reading .library{display:none}
    .panel{padding:14px}
    .toolbar,.fields{gap:10px}
    .fields label:not(.check),.toolbar label{flex:1 1 100%}
    .hub-editor .admin-workspace-tabs{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:4px}
    .hub-editor .admin-workspace-tabs a{padding:7px 3px;font-size:.875rem;line-height:1.25;text-align:center;border-radius:var(--admin-radius)}
    .hub-editor .admin-workspace-tabs a:not([aria-current]):not(:hover){background:var(--admin-surface)}
    .toolbar{margin:8px 0}
  }
</style>
