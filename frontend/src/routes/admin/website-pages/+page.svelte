<script lang="ts">
  import StadiumBoards from '../../../lib/admin/StadiumBoards.svelte';
  import {BOARD_OWNER,BOARD_SLUG,initialBoards,boardSettings} from '../../../lib/playerx/board-settings.ts';
  import {publicationChanged} from '../../../lib/public/publication-updates';
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';
  import { getContext, tick, onDestroy } from 'svelte';
  import ImageFilePicker from '../../../lib/ui/ImageFilePicker.svelte';
  import ImageResolutionHint from '../../../lib/ui/ImageResolutionHint.svelte';
  import { websiteImageRecommendation } from '../../../lib/ui/image-recommendations.ts';
  import { validWebsiteMediaAlt, parseWebsiteMediaUpload, websiteMediaUploadError } from '../../../lib/admin/website-media-upload.ts';
  import { browser } from '$app/env';
  import { beforeNavigate, goto } from '$app/navigation';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import { adminSectionsFor } from '../../../lib/admin/module-catalog.ts';
  import PublicCreativePicker from '../../../lib/admin/PublicCreativePicker.svelte';
  import MatchReportPicker from '../../../lib/admin/MatchReportPicker.svelte';
  import HeroImagePreview from '../../../lib/admin/HeroImagePreview.svelte';
  import WebsiteHealth from '../../../lib/admin/WebsiteHealth.svelte';
  import {validHeroImage} from '../../../lib/public/homepage-editorial.ts';
  import PublishedMediaBrowser from '../../../lib/admin/PublishedMediaBrowser.svelte';
  import { publishedMediaUrl, type PublishedMediaAsset } from '../../../lib/admin/published-media.ts';
  import { duplicateWebsiteBlock, moveWebsiteBlock } from '../../../lib/admin/website-block-editor.ts';
  import WebsitePageBlocks from '../../../lib/public/WebsitePageBlocks.svelte';
  import WebsiteVisualCanvas from '../../../lib/admin/WebsiteVisualCanvas.svelte';
  import WebsiteGlobalDesignEditor from '../../../lib/admin/WebsiteGlobalDesignEditor.svelte';
  import WebsiteNavigationEditor from '../../../lib/admin/WebsiteNavigationEditor.svelte';
  import NativeRoutePreview from '../../../lib/admin/NativeRoutePreview.svelte';
  import { previousNativeLayout } from '../../../lib/public/website-pages';
  import { moveSlots } from '../../../lib/admin/native-section-order';
  import NativeSectionCanvas from '../../../lib/admin/NativeSectionCanvas.svelte';
  import {parseNavigationDesign} from '../../../lib/public/navigation-design.ts';
  import {DEFAULT_GLOBAL_DESIGN,globalDesignCssVars,globalPageDefaults,parseGlobalDesign} from '../../../lib/public/global-design.ts';
  import { websitePagePath, websiteMenuParentAllowed, HOMEPAGE_HERO_SLUGS, HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG, CANONICAL_ABOUT_INTRO_SLUG, CANONICAL_CONTACT_LEAD_SLUG, CANONICAL_ABOUT_HISTORY_SLUG, CANONICAL_ACADEMY_INTRO_SLUG, CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG, CANONICAL_ACADEMY_GROUPS_LEAD_SLUG, CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG, CANONICAL_SHOP_LEAD_SLUG, CANONICAL_GLOBAL_DESIGN_SLUG, CANONICAL_NAVIGATION_DESIGN_SLUG, NATIVE_EDITORIAL_REGIONS, NATIVE_EDITORIAL_LABELS as nativeRegionLabels, NATIVE_SECTION_CATALOG, defaultNativeSectionLayout, resolveNativeSectionLayout, validNativeSectionLayout, nativeEditorialOwnerAllowed, nativeEditorialPublicPath, type NativeEditorialRegion, PAGE_LAYOUT_CHOICES, resolveWebsitePageLayout, DEFAULT_BLOCK_LAYOUT, validPageLayout, validBlockLayout, validHeadingLevel, type WebsitePageLayout, type WebsiteBlockLayout, type WebsiteBlock, type WebsitePageContent, type WebsitePageRecord } from '../../../lib/public/website-pages.ts';
  import type { PublicOrganization } from '../../../lib/public/types.ts';

  const auth = getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const blank = (): WebsitePageContent => ({
    title:'', summary:'', seo_title:'', seo_description:'',
    menu_parent:'hidden', menu_order:0,
    blocks:[{type:'heading',text:'',url:null}]
  });
  const parents = [
    {value:'hidden',label:'Δεν εμφανίζεται στο μενού'},
    {value:'root',label:'Κεντρικό μενού · νέα ενότητα'},
    {value:'club',label:'Σύλλογος'},
    {value:'team',label:'Πρώτη ομάδα'},
    {value:'academy',label:'Ακαδημία'},
    {value:'matches',label:'Πρώτη ομάδα · προηγούμενη θέση'},
    {value:'news',label:'Νέα'},
    {value:'events',label:'Εκδηλώσεις'},
    {value:'shop',label:'Κατάστημα'},
    {value:'contact',label:'Επικοινωνία'}
  ] as const;

  const permitted = $derived($auth.status==='authenticated' && !!$auth.session &&
    hasAdminPermission($auth.session.user.permissions,'news:read') ?
    $auth.session.user.organizations.filter(o=>o.id==='lefteria_fc' || o.id==='lefteria_fc_academy') : []);
  let organization = $state<PublicOrganization|null>(null);
  let records = $state<WebsitePageRecord[]>([]);
  // Keep the opened revision independent of the catalog. A list refresh must
  // not grant an older local draft the latest optimistic-concurrency version.
  let selected = $state<WebsitePageRecord|null>(null);
  const picked = $derived(selected?.slug ?? null);
  let creating = $state(false);
  let slug = $state('');
  let draft = $state<WebsitePageContent>(blank());
  const visibleParents = $derived(parents.filter(parent =>
    (!organization || websiteMenuParentAllowed(organization,parent.value)) &&
    (parent.value!=='matches' || (selected?.draft.menu_parent==='matches' && draft.menu_parent==='matches'))
  ));
  const publishedDesign=$derived(parseGlobalDesign(
    records.find(row=>row.slug===CANONICAL_GLOBAL_DESIGN_SLUG)?.published?.blocks[0]?.text??''
  ));
  const publishedPageDefaults=$derived(globalPageDefaults(publishedDesign));
  let loading = $state(false);
  let saving = $state(false);
  let retry = $state(0);
  let notice = $state('');
  let problem = $state('');
  let listProblem = $state('');
  let canvasMode = $state<'edit'|'design'|'preview'>('edit');
  type Placements = NonNullable<WebsitePageContent['native_sections']>['placements'];
  let undoStack=$state.raw<Placements[]>([]);
  let redoStack=$state.raw<Placements[]>([]);
  $effect(()=>{
    // History belongs to this single in-memory draft, never another
    // account, page or an accepted revision returned by the backend.
    void draft;
    undoStack=[];redoStack=[];
  });
  let viewportMode = $state<'desktop'|'tablet'|'mobile'>('desktop');
  let libraryOpen = $state(false);
  let pageQuery = $state('');
  let publicationFilter=$state<'all'|'draft'|'published'>('all');
  let pageSearch=$state<HTMLInputElement>();
  function resetPageFilters(){
    pageQuery='';
    publicationFilter='all';
  }
  $effect(()=>{
    void organization;
    resetPageFilters();
  });
  const searchText = (value:string)=>value.normalize('NFD').replace(/\p{Diacritic}/gu,'').toLocaleLowerCase('el');
  const normalizedQuery = $derived(searchText(pageQuery.trim()));
  const filteredPages = $derived(records.filter(page=>
    (publicationFilter==='all'||(publicationFilter==='published'?!!page.published:!page.published))&&
    searchText(page.draft.title+' '+page.slug).includes(normalizedQuery)));
  let draggingBlock = $state<number|null>(null);
  let dropTarget = $state<number|null>(null);
  let blockMessage = $state('');
  let mediaPickerIndex = $state<number|null>(null);
  type MediaAttempt={file:File;key:string;index:number;scope:string;block:WebsiteBlock;alt:string;url:string|null};
  let mediaAttempt=$state.raw<MediaAttempt|null>(null);
  let mediaController:AbortController|null=null;
  let uploadingMedia=$state(false);
  let mediaProblem=$state('');
  let selectedCanvasBlock=$state<number|null>(0);
  $effect(() => {
    void picked; void creating; void organization;
    selectedCanvasBlock=0; canvasMode='edit'; libraryOpen=!picked&&!creating;
  });
  const canonicalPages=[
    {module:'pages',name:'Αρχική σελίδα',href:'/',editor:'Επεξεργασία Hero / Spotlight παρακάτω'},
    {module:'club',name:'Σύλλογος · Επικοινωνία',href:'/admin/club',editor:'Ταυτότητα & στοιχεία συλλόγου'},
    {module:'groups',name:'Πρώτη ομάδα',href:'/admin/groups?organization_id=lefteria_fc',editor:'Ομάδες, ρόστερ, αγώνες'},
    {module:'groups',name:'Ακαδημία',href:'/admin/groups?organization_id=lefteria_fc_academy',editor:'Τμήματα, προπονήσεις, περιεχόμενο'},
    {module:'published_fixtures',name:'Αγώνες πρώτης ομάδας',href:'/admin/matches?organization_id=lefteria_fc',editor:'Δημοσιευμένοι αγώνες και αποτελέσματα'},
    {module:'schedule',name:'Ημερολόγιο προπονήσεων',href:'/admin/schedule',editor:'Ιδιωτικό πρόγραμμα για τα μέλη των τμημάτων'},
    {module:'hub_editorial',name:'Σχολή Ποδοσφαίρου',href:'/admin/hub',editor:'Μαθήματα και εγκρίσεις στο Training Hub'},
    {module:'news',name:'Νέα',href:'/admin/news',editor:'Άρθρα & νέα'},
    {module:'sponsors',name:'Χορηγοί',href:'/admin/sponsors',editor:'Χορηγοί & συνεργάτες'}
  ] as const;
  const visibleCanonicalPages=$derived.by(()=>{
    const user=$auth.status==='authenticated'?$auth.session?.user:null;
    if(!user)return [];
    const available=new Set(adminSectionsFor(user).flatMap(section=>section.modules)
      .filter(module=>module.status==='live').map(module=>module.id));
    return canonicalPages.filter(destination=>available.has(destination.module) &&
      (destination.module!=='published_fixtures' ||
        hasAdminPermission(user.permissions,'fixtures:read') && hasAdminPermission(user.permissions,'teams:read')) &&
      (destination.href.includes('organization_id=lefteria_fc_academy')
        ? user.organizations.some(org=>org.id==='lefteria_fc_academy')
        : destination.href.includes('organization_id=lefteria_fc')
          ? user.organizations.some(org=>org.id==='lefteria_fc') : true));
  });
  const sourceLinks = $derived.by(()=>{
    const links:Record<string,string>={};
    if(!organization||!$auth.session?.user.organizations.some(row=>row.id===organization))return links;
    for(const page of visibleCanonicalPages){
      if(page.module==='groups'&&page.href.endsWith('='+organization)){
        if(organization==='lefteria_fc_academy'){
          for(const id of ['academy-groups','academy-program','academy-fixtures'])links[id]=page.href;
        }else links['team-content']=page.href;
      }
      if(page.module==='published_fixtures'&&organization==='lefteria_fc'){
        links.hero=links['match-center']=page.href;
        if(slug==='canonical-team-schedule-sections'||slug==='canonical-team-results-sections')links['team-content']=page.href;
      }
      if(page.module==='news')links.news=links['news-content']=page.href+'?organization_id='+organization;
      if(page.module==='club')links['contact-content']=page.href+'?organization_id='+organization;
      if(page.module==='sponsors')links.sponsors=links['academy-sponsors']=page.href+'?organization_id='+organization;
    }
    return links;
  });
  const canWrite = $derived(!!organization && $auth.status==='authenticated' && !!$auth.session &&
    hasAdminPermission($auth.session.user.permissions,'news:write') &&
    $auth.session.user.organizations.some(o=>o.id===organization));
  const canPublish = $derived(canWrite && ['manager','super_admin'].includes($auth.session?.user.role ?? ''));
  const dirty = $derived(creating || !!selected && JSON.stringify(draft)!==JSON.stringify(selected.draft));
  const editing = $derived(creating || !!selected);
  const isHero = $derived(organization !== null && slug === HOMEPAGE_HERO_SLUGS[organization]);
  const isSpotlight = $derived(organization === 'lefteria_fc_academy' && slug === HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG);
  const isAboutIntro = $derived(slug === CANONICAL_ABOUT_INTRO_SLUG);
  const isContactLead = $derived(slug === CANONICAL_CONTACT_LEAD_SLUG);
  const isAboutHistory = $derived(slug === CANONICAL_ABOUT_HISTORY_SLUG);
  const isShopLead = $derived(slug === CANONICAL_SHOP_LEAD_SLUG);
  const isStadium = $derived(slug===BOARD_SLUG);
  const isGlobalDesign = $derived(slug === CANONICAL_GLOBAL_DESIGN_SLUG);
  const isNavigationDesign = $derived(slug === CANONICAL_NAVIGATION_DESIGN_SLUG);
  const isNativeRegion = $derived(organization!==null && nativeEditorialOwnerAllowed(slug,organization));
  const maxBlocks = $derived(isNativeRegion ? 12 : 40);
  const nativeSectionDefinitions = $derived(NATIVE_SECTION_CATALOG[slug as NativeEditorialRegion] ?? []);
  const previousLayout = $derived(previousNativeLayout(selected,organization,slug,draft.native_sections));
  const nativeSectionRows = $derived.by(()=>{
    const layout=resolveNativeSectionLayout(slug as NativeEditorialRegion,draft.native_sections);
    if(!layout)return [];
    const definitions=new Map(nativeSectionDefinitions.map(section=>[section.id,section]));
    return layout.placements.map(item=>({...definitions.get(item.id)!,enabled:item.enabled}));
  });
  const nativeRegionOptions = $derived(organization ? (Object.keys(NATIVE_EDITORIAL_REGIONS) as NativeEditorialRegion[]).filter(key=>nativeEditorialOwnerAllowed(key,organization!)) : []);
  const isAcademyLead = $derived(slug === CANONICAL_ACADEMY_INTRO_SLUG || slug === CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG || slug === CANONICAL_ACADEMY_GROUPS_LEAD_SLUG || slug === CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG);
  const isLockedRegion = $derived(isStadium || isHero || isSpotlight || isAboutIntro || isContactLead || isAboutHistory || isAcademyLead || isShopLead || isGlobalDesign || isNavigationDesign);
  const publicPreviewHref = $derived.by(()=>{
    if(!selected?.published||!organization)return null;
    const publishedSlug=selected.slug;
    if(publishedSlug===BOARD_SLUG)return null;
    if(nativeEditorialOwnerAllowed(publishedSlug,organization))return nativeEditorialPublicPath(publishedSlug,organization);
    const academyScope=organization==='lefteria_fc_academy'?'?organization_id=lefteria_fc_academy':'';
    if(isAboutIntro||isAboutHistory)return '/about'+academyScope;
    if(isContactLead)return '/contact'+academyScope;
    if(isShopLead)return '/shop';
    if(isAcademyLead){
      if(publishedSlug===CANONICAL_ACADEMY_GROUPS_LEAD_SLUG)return '/academy/groups';
      if(publishedSlug===CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG)return '/academy/registration';
      if(publishedSlug===CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG)return '/academy/philosophy';
      return '/academy';
    }
    return isLockedRegion?'/':websitePagePath(publishedSlug,organization);
  });

  function mayLeaveDraft() {
    return !saving && (!dirty || window.confirm('Υπάρχουν μη αποθηκευμένες αλλαγές. Θέλετε να τις απορρίψετε;'));
  }

  beforeNavigate(navigation => {
    if (!browser || $auth.status !== 'authenticated' || (!dirty && !saving)) return;
    // A same-page jump to the inspector keeps the current draft open.
    if (!navigation.willUnload && navigation.from?.url.pathname === navigation.to?.url.pathname &&
      navigation.from?.url.search === navigation.to?.url.search) return;
    if (navigation.type === 'leave' || !mayLeaveDraft()) navigation.cancel();
  });

  function logout() {
    if (mayLeaveDraft()) void auth.logout();
  }

  function clearDraft() {
    cancelMediaUpload();
    selected=null; creating=false; slug=''; draft=blank(); notice=''; problem=''; mediaPickerIndex=null;
  }

  $effect(() => {
    if (browser && $auth.status==='anonymous') void goto('/admin/login',{replace:true});
  });
  $effect(() => {
    if (!permitted.some(o=>o.id===organization)) {
      organization = permitted[0]?.id as PublicOrganization ?? null;
      clearDraft();
    }
  });
  let editorActor: string|null = null;
  $effect(() => {
    const owner=organization, ticket=retry, actor=$auth.session?.user.id??null;
    void ticket;
    if (actor!==editorActor) { editorActor=actor; clearDraft(); resetPageFilters(); }
    records=[];loading=false;listProblem='';
    if (!browser || !owner || $auth.status!=='authenticated' ||
        !permitted.some(o=>o.id===owner)) return;
    const controller=new AbortController();
    loading=true;
    void (async()=>{
      try {
        const response=await fetch('/api/admin/website/pages?organization_id='+owner,{
          credentials:'same-origin',cache:'no-store',signal:controller.signal
        });
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
        if(!response.ok)throw Error('Δεν φορτώθηκαν οι σελίδες. Ελέγξτε τη βάση δεδομένων και τα δικαιώματα.');
        const data:unknown=await response.json();
        if(!Array.isArray(data) || data.length>100 || !data.every(p=>p &&
           p.organization_id===owner && typeof p.slug==='string' &&
           Number.isSafeInteger(p.version) && p.version>0 && p.draft &&
           Array.isArray(p.draft.blocks) && (p.published===null || p.published &&
           Array.isArray(p.published.blocks))))
          throw Error('Η απόκριση των σελίδων δεν επαληθεύτηκε.');
        if(!controller.signal.aborted)records=data;
      } catch(e) {
        if(!controller.signal.aborted)listProblem=e instanceof Error?e.message:'Αδύνατη φόρτωση.';
      } finally {if(!controller.signal.aborted)loading=false;}
    })();
    return ()=>controller.abort();
  });

  function setOrganization(next: PublicOrganization) {
    if(next===organization || !permitted.some(o=>o.id===next))return;
    if(!mayLeaveDraft())return;
    organization=next;clearDraft();
  }
  function openPage(page: WebsitePageRecord) {
    if(!mayLeaveDraft())return;
    selected=$state.snapshot(page);slug=page.slug;draft=$state.snapshot(page.draft);
    libraryOpen=false;
    creating=false;problem='';notice='';mediaPickerIndex=null;
  }
  function newPage() {
    if(!mayLeaveDraft())return;
    clearDraft();creating=true;libraryOpen=false;
  }
  function openNativeRegion(target:NativeEditorialRegion) {
    if(!organization||!nativeEditorialOwnerAllowed(target,organization)||!canWrite||saving)return;
    const existing=records.find(page=>page.slug===target);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=target;mediaPickerIndex=null;
    draft={title:nativeRegionLabels[target],
      summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'heading',text:'',url:null}],native_sections:defaultNativeSectionLayout(target)};
    notice='';problem='';
  }
  function openStadium() {
    if(organization!==BOARD_OWNER||!canWrite||saving)return;
    const existing=records.find(row=>row.slug===BOARD_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=BOARD_SLUG;mediaPickerIndex=null;
    draft={title:'Πινακίδες γηπέδου PlayerX',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'paragraph',text:JSON.stringify(initialBoards()),url:null}]};
    notice='';problem='';
  }
  function openNavigationDesign() {
    if(!organization||!canWrite||saving)return;
    const existing=records.find(row=>row.slug===CANONICAL_NAVIGATION_DESIGN_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=CANONICAL_NAVIGATION_DESIGN_SLUG;mediaPickerIndex=null;
    draft={title:'Πλοήγηση · προσαρμοσμένοι σύνδεσμοι',summary:'Εγκεκριμένο μενού και υπομενού οργανισμού',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'paragraph',text:JSON.stringify({links:[]}),url:null}]};
    notice='';problem='';
  }
  function openGlobalDesign() {
    if(!organization||!canWrite||saving)return;
    const existing=records.find(row=>row.slug===CANONICAL_GLOBAL_DESIGN_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=CANONICAL_GLOBAL_DESIGN_SLUG;mediaPickerIndex=null;
    draft={title:'Γενικό σύστημα σχεδιασμού',summary:'Τυπογραφία και χρώματα όλου του δημόσιου ιστοτόπου',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'paragraph',text:JSON.stringify(DEFAULT_GLOBAL_DESIGN),url:null}]};
    notice='';problem='';
  }
  function openShopEditorialLead() {
    if(organization!=='lefteria_fc'||!canWrite||saving)return;
    const existing=records.find(page=>page.slug===CANONICAL_SHOP_LEAD_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=CANONICAL_SHOP_LEAD_SLUG;mediaPickerIndex=null;
    draft={title:'Εισαγωγή · Κατάστημα',summary:'Επεξηγηματικό κείμενο καταστήματος χωρίς αλλαγή προϊόντων, εισιτηρίων ή πληρωμών',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'paragraph',text:'Εισιτήρια αγώνων και επίσημα προϊόντα ΛΕΥΤΕΡΙΑ FC.',url:null}]};
    notice='';problem='';
  }
  function openAcademyEditorialLead(target: typeof CANONICAL_ACADEMY_INTRO_SLUG | typeof CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG | typeof CANONICAL_ACADEMY_GROUPS_LEAD_SLUG | typeof CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG) {
    if(organization!=='lefteria_fc_academy'||!canWrite||saving)return;
    const existing=records.find(page=>page.slug===target);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    const isPhilosophy=target===CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG;
    const isGroups=target===CANONICAL_ACADEMY_GROUPS_LEAD_SLUG;
    const isRegistration=target===CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG;
    creating=true;selected=null;slug=target;mediaPickerIndex=null;
    draft={title:isRegistration?'Εισαγωγή · Εγγραφές Ακαδημίας':isGroups?'Εισαγωγή · Τμήματα Ακαδημίας':isPhilosophy?'Εισαγωγή · Φιλοσοφία Ακαδημίας':'Εισαγωγή · Ακαδημία',
      summary:'Εγκεκριμένο εισαγωγικό κείμενο στην υπάρχουσα σελίδα',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'paragraph',text:isPhilosophy
        ?'Πιστευουμε οτι καθε νεος αθλητης αξιζει ενα περιβαλλον που τον αναπτυσσει ολοπλευρα — τεχνικα, τακτικα, σωματικα και ψυχολογικα.'
        :isRegistration?'Συμπληρώστε τη φόρμα για να αιτηθείτε την εγγραφή του αθλητή στην ακαδημία.'
        :isGroups?'Γνώρισε τα τμήματά μας και βρες τις πληροφορίες προπονήσεων και αγώνων για κάθε ηλικιακή ομάδα.'
        :'Η Ακαδημία της Λευτεριάς FC είναι αφιερωμένη στην ανάπτυξη νέων ποδοσφαιριστών. Χτίζουμε χαρακτήρα, πειθαρχία και αγάπη για το άθλημα μέσα από ένα δομημένο πρόγραμμα προπόνησης.',url:null}]};
    notice='';problem='';
  }
  function openCanonicalAboutHistory() {
    if(!organization || !canWrite || saving)return;
    const existing=records.find(page=>page.slug===CANONICAL_ABOUT_HISTORY_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=CANONICAL_ABOUT_HISTORY_SLUG;mediaPickerIndex=null;
    draft={title:'Ιστορία συλλόγου · Σχετικά',summary:'Επεξεργάσιμη ενότητα ιστορίας στην υπάρχουσα σελίδα',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[
        {type:'heading',text:'Η Ιστορία μας',url:null},
        {type:'paragraph',text:'Η ΛΕΥΤΕΡΙΑ FC ιδρύθηκε με όραμα να δημιουργήσει έναν ποδοσφαιρικό σύλλογο που συνδυάζει την επαγγελματική αριστεία με τις κοινοτικές αξίες.',url:null},
        {type:'paragraph',text:"Με έδρα τη Λεμεσό της Κύπρου, αγωνιζόμαστε στον Α' Όμιλο του ΠΑΑΟΚ.",url:null},
        {type:'paragraph',text:'Το όνομά μας "ΛΕΥΤΕΡΙΑ" σημαίνει "Ελευθερία" στα ελληνικά, αντιπροσωπεύοντας τη φιλοσοφία μας για ελεύθερο, επιθετικό ποδόσφαιρο.',url:null}
      ]};
    notice='';problem='';
  }
  function openCanonicalContactLead() {
    if(!organization || !canWrite || saving)return;
    const existing=records.find(page=>page.slug===CANONICAL_CONTACT_LEAD_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=CANONICAL_CONTACT_LEAD_SLUG;mediaPickerIndex=null;
    draft={title:'Εισαγωγή · Επικοινωνία',summary:'Κείμενο πάνω από τα επίσημα στοιχεία επικοινωνίας',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'paragraph',text:'Εδώ θα βρείτε τους επίσημους τρόπους επικοινωνίας με τη Λευτεριά FC και την Ακαδημία.',url:null}]};
    notice='';problem='';
  }
  function openCanonicalAboutIntro() {
    if(!organization || !canWrite || saving)return;
    const existing=records.find(page=>page.slug===CANONICAL_ABOUT_INTRO_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=CANONICAL_ABOUT_INTRO_SLUG;mediaPickerIndex=null;
    draft={title:'Εισαγωγή · Σχετικά με τον σύλλογο',
      summary:'Κείμενο της υπάρχουσας σελίδας Σχετικά με τον σύλλογο',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[
        {type:'heading',text:'Σχετικά με τη ΛΕΥΤΕΡΙΑ FC',url:null},
        {type:'paragraph',text:'Ιδρύθηκε το 2024, η ΛΕΥΤΕΡΙΑ FC ενσαρκώνει το πνεύμα του πάθους, της αριστείας και της κοινότητας στο κυπριακό ποδόσφαιρο.',url:null}
      ]};
    notice='';problem='';
  }
  function openHomepageHero() {
    if(!organization || !canWrite)return;
    const target=HOMEPAGE_HERO_SLUGS[organization];
    const existing=records.find(page=>page.slug===target);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    const academy=organization==='lefteria_fc_academy';
    creating=true;selected=null;slug=target;mediaPickerIndex=null;
    draft={title:academy?'Hero αρχικής · Ακαδημία':'Hero αρχικής · Πρώτη ομάδα',
      summary:'Εγκεκριμένο κείμενο κεντρικής προβολής',seo_title:'',seo_description:'',
      menu_parent:'hidden',menu_order:0,
      blocks:[
        {type:'heading',text:academy?'Η ΠΟΛΗ ΜΑΣ.\nΤΑ ΠΑΙΔΙΑ ΜΑΣ.\nΤΟ ΜΕΛΛΟΝ ΤΟΥΣ.':'ΤΑ ΧΡΩΜΑΤΑ ΜΑΣ.\nΗ ΠΕΡΗΦΑΝΙΑ ΜΑΣ.',url:null},
        {type:'paragraph',text:academy?'Χτίζουμε πρωταθλητές μέσα από το πάθος, την πειθαρχία και την ομαδικότητα. Ελάτε μαζί μας στο ταξίδι προς την κορυφή.':'Στο πλευρό της ομάδας μας, σε κάθε αγώνα.',url:null}
      ]};
    notice='';problem='';
  }
  function openAcademySpotlight() {
    if(organization!=='lefteria_fc_academy' || !canWrite || saving)return;
    const existing=records.find(page=>page.slug===HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG);
    if(existing){openPage(existing);return;}
    if(!mayLeaveDraft())return;
    creating=true;selected=null;slug=HOMEPAGE_ACADEMY_SPOTLIGHT_SLUG;mediaPickerIndex=null;
    draft={title:'Spotlight αρχικής · Ακαδημία',summary:'Εγκεκριμένο περιεχόμενο αρχικής Ακαδημίας',
      seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[
        {type:'heading',text:'ΑΝΑΠΤΥΞΗ · ΠΑΙΔΕΙΑ · ΟΝΕΙΡΑ',url:null},
        {type:'paragraph',text:'Κάθε παιδί έχει τη δική του διαδρομή. Γνώρισε τα τμήματα, τους ανθρώπους και την ποδοσφαιρική φιλοσοφία της Ακαδημίας μας.',url:null}
      ]};
    notice='';problem='';
  }
  function insertBlock(index:number,type:WebsiteBlock['type']){
    if(!canWrite||saving||isLockedRegion||draft.blocks.length>=maxBlocks||
      index<0||index>draft.blocks.length)return;
    const next={type,text:'',
      url:type==='image'||type==='button'?'':null} as WebsiteBlock;
    draft.blocks=[...draft.blocks.slice(0,index),next,...draft.blocks.slice(index)];
    selectedCanvasBlock=index;
    mediaPickerIndex=null;
    blockMessage='Προστέθηκε νέα ενότητα '+(index+1)+'.';
  }
  function applyPlacements(placements:Placements, action:'edit'|'undo'|'redo'='edit'){
    if(!canWrite||saving||!validNativeSectionLayout(slug as NativeEditorialRegion,{version:1,placements}))return;
    const layout=resolveNativeSectionLayout(slug as NativeEditorialRegion,draft.native_sections);
    if(!layout)return;
    const before=layout.placements.map(({id,enabled})=>({id,enabled}));
    const after=placements.map(({id,enabled})=>({id,enabled}));
    if(JSON.stringify(before)===JSON.stringify(after))return;
    if(action==='undo'){
      undoStack=undoStack.slice(0,-1);
      redoStack=[...redoStack,before];
    }else{
      undoStack=[...undoStack.slice(-39),before];
      redoStack=action==='redo'?redoStack.slice(0,-1):[];
    }
    // Never rewind publication windows, match references or content edits.
    draft.native_sections={...layout,version:1,placements:after};
  }
  function reorderNativeSection(from:number,to:number){
    if(!canWrite||saving||from<0||to<0||from>=nativeSectionRows.length||to>=nativeSectionRows.length||from===to)return;
    const layout=resolveNativeSectionLayout(slug as NativeEditorialRegion,draft.native_sections);
    if(!layout)return;
    const placements=moveSlots(nativeSectionRows,layout.placements,from,to);
    if(placements)applyPlacements(placements);
  }
  const reusableHero=$derived.by(()=>{
    if(!isHero || !selected || selected.slug!==slug || selected.organization_id!==organization)return null;
    const source=selected.published;
    if(!source?.hero_window || !validHeroImage(source))return null;
    return {image:source.blocks[2],crop:source.hero_window};
  });
  function reuseHeroImage(){
    if(!reusableHero || !canWrite || saving || creating || !draft.hero_window || draft.blocks[2]?.type!=='image')return;
    cancelMediaUpload();
    draft.blocks[2]={...reusableHero.image};
    draft.hero_window={...draft.hero_window,phone_x:reusableHero.crop.phone_x,phone_y:reusableHero.crop.phone_y};
    notice='Η εικόνα της δημοσιευμένης έκδοσης προστέθηκε στο πρόχειρο. Οι ημερομηνίες παρέμειναν ίδιες.';
  }
  function setHeroImage(enabled:boolean){
    if (!isHero || !canWrite || saving || creating) return;
    cancelMediaUpload();
    mediaPickerIndex=null;
    draft.blocks=draft.blocks.slice(0,2);
    if(enabled){
      draft.hero_window={starts_on:'',ends_on:'',phone_x:50,phone_y:42};
      draft.blocks.push({type:'image',text:'',url:null});
    }else delete draft.hero_window;
  }
  function mayEditImage(index:number){
    return !isLockedRegion || (isHero && !!draft.hero_window && index===2);
  }
  function setTrialWindow(enabled:boolean){
    if (!canWrite || saving || slug!=='canonical-academy-sections' || organization!=='lefteria_fc_academy')return;
    const layout=resolveNativeSectionLayout('canonical-academy-sections',draft.native_sections);
    if(layout)draft.native_sections={...layout,trial_window:enabled?{starts_on:'',ends_on:''}:null};
  }
  function setSponsorWindow(enabled:boolean){
    if (!canWrite || saving || !organization || !nativeEditorialOwnerAllowed(slug,organization) ||
      !['canonical-home-sections','canonical-academy-sections'].includes(slug)) return;
    const layout=resolveNativeSectionLayout(slug,draft.native_sections);
    if(layout) draft.native_sections={...layout,sponsor_window:enabled?
      {starts_on:'',ends_on:'',sponsor:{audience:'all_ages',key:''}}:null};
  }
  function setShopWindow(enabled:boolean){
    if (!canWrite || saving || slug!=='canonical-home-sections' || organization!=='lefteria_fc') return;
    const layout=resolveNativeSectionLayout('canonical-home-sections',draft.native_sections);
    if(layout) draft.native_sections={...layout,shop_window:enabled?{starts_on:'',ends_on:'',artwork:'sideline'}:null};
  }
  function toggleNativeSection(id:string,enabled:boolean){
    if(!canWrite||saving||!nativeSectionRows.some(row=>row.id===id&&!row.required))return;
    const layout=resolveNativeSectionLayout(slug as NativeEditorialRegion,draft.native_sections);
    if(!layout)return;
    applyPlacements(layout.placements.map(item=>item.id===id?{...item,enabled}:item));
  }
  function addBlock(type: WebsiteBlock['type']) {
    insertBlock(draft.blocks.length,type);
  }
  let blockList = $state<HTMLDivElement>();
  async function focusSelectedBlock() {
    const list=blockList;
    await tick();
    if(!list?.isConnected||list!==blockList)return;
    const current=list.querySelector<HTMLElement>('.cms-block-selected .cms-block-select');
    (current??list).focus();
  }
  function removeBlock(index:number) {
    const minBlocks=nativeSectionDefinitions.length?0:1;
    if(!canWrite || saving || isLockedRegion || draft.blocks.length<=minBlocks || index<0 || index>=draft.blocks.length)return;
    if(!window.confirm('Να αφαιρεθεί η ενότητα '+(index+1)+' από το πρόχειρο;'))return;
    if(nativeSectionDefinitions.length&&!draft.native_sections)
      draft.native_sections=defaultNativeSectionLayout(slug as NativeEditorialRegion);
    draft.blocks=draft.blocks.filter((_,i)=>i!==index);
    selectedCanvasBlock=Math.min(index,draft.blocks.length-1);
    mediaPickerIndex=null;
    blockMessage='Αφαιρέθηκε το block '+(index+1)+'.';
    void focusSelectedBlock();
  }
  function moveBlock(index:number,direction:-1|1) {
    if(!canWrite || saving || isLockedRegion || index+direction<0 || index+direction>=draft.blocks.length)return;
    draft.blocks=moveWebsiteBlock(draft.blocks,index,index+direction);
    selectedCanvasBlock=index+direction;
    mediaPickerIndex=null;
    blockMessage='Το block '+(index+1)+' μετακινήθηκε στη θέση '+(index+direction+1)+'.';
    void focusSelectedBlock();
  }
  function duplicateBlock(index:number) {
    if(!canWrite || saving || isLockedRegion || draft.blocks.length>=maxBlocks || index<0 || index>=draft.blocks.length)return;
    draft.blocks=duplicateWebsiteBlock(draft.blocks,index);
    selectedCanvasBlock=index+1;
    mediaPickerIndex=null;
    blockMessage='Αντιγράφηκε το block '+(index+1)+' στη θέση '+(index+2)+'.';
    void focusSelectedBlock();
  }
  function selectCanvasBlock(index:number){
    selectedCanvasBlock=index;
    if(mediaPickerIndex!==index)mediaPickerIndex=null;
    if(index>=0&&index<draft.blocks.length){
      blockMessage='Επιλέχθηκε η ενότητα '+(index+1)+'.';
    }
  }
  function editCanvasText(index:number,text:string){
    if(!canWrite||saving||index<0||index>=draft.blocks.length)return;
    if(draft.blocks[index].type!=='heading'&&draft.blocks[index].type!=='paragraph')return;
    draft.blocks[index].text=text;
  }
  function moveCanvasBlock(from:number,to:number){
    if(!canWrite||saving||isLockedRegion||from<0||to<0||
       from>=draft.blocks.length||to>=draft.blocks.length)return;
    draft.blocks=moveWebsiteBlock(draft.blocks,from,to);
    selectedCanvasBlock=to;
    mediaPickerIndex=null;
    blockMessage='Η ενότητα '+(from+1)+' μετακινήθηκε στη θέση '+(to+1)+'.';
  }
  function clearBlockDrag() {
    draggingBlock=null;dropTarget=null;
  }
  function blockDragStart(event:DragEvent,index:number) {
    if(!canWrite || saving || isLockedRegion || index<0 || index>=draft.blocks.length){
      event.preventDefault();return;
    }
    draggingBlock=index;dropTarget=null;
    if(event.dataTransfer){
      event.dataTransfer.effectAllowed='move';
      event.dataTransfer.setData('text/plain','lefteria-website-block');
    }
  }
  function blockDragOver(event:DragEvent,index:number) {
    if(draggingBlock===null || !canWrite || saving || isLockedRegion)return;
    event.preventDefault();
    if(event.dataTransfer)event.dataTransfer.dropEffect='move';
    dropTarget=index;
  }
  function blockDrop(event:DragEvent,index:number) {
    if(draggingBlock===null || !canWrite || saving || isLockedRegion)return;
    event.preventDefault();
    const from=draggingBlock;
    draft.blocks=moveWebsiteBlock(draft.blocks,from,index);
    selectedCanvasBlock=index;
    mediaPickerIndex=null;
    blockMessage=from===index?'Η θέση δεν άλλαξε.':'Το block '+(from+1)+' μετακινήθηκε στη θέση '+(index+1)+'.';
    clearBlockDrag();
  }
  function mediaScope(){
    return JSON.stringify([$auth.status,$auth.session?.user.id,$auth.session?.user.role,
      $auth.session?.user.permissions,$auth.session?.user.organizations.map(o=>o.id),
      organization,slug,selected?.version,retry]);
  }
  function sameMediaAttempt(attempt:MediaAttempt){
    return canWrite&&!creating&&mayEditImage(attempt.index)&&!!selected&&selected.slug===slug&&
      mediaScope()===attempt.scope&&draft.blocks[attempt.index]===attempt.block&&
      attempt.block.type==='image'&&attempt.block.text===attempt.alt&&attempt.block.url===attempt.url;
  }
  function cancelMediaUpload(){
    mediaController?.abort();
    mediaAttempt=null;mediaProblem='';
  }
  onDestroy(()=>mediaController?.abort());
  $effect(()=>{
    const attempt=mediaAttempt;
    if(attempt&&!sameMediaAttempt(attempt))cancelMediaUpload();
  });
  function beginMediaUpload(index:number,file:File){
    const block=draft.blocks[index];
    if(saving||!canWrite||creating||!mayEditImage(index)||!selected||!organization||
       block?.type!=='image'||!validWebsiteMediaAlt(block.text))return;
    const attempt:MediaAttempt={file,key:crypto.randomUUID(),index,scope:mediaScope(),
      block,alt:block.text,url:block.url};
    mediaAttempt=attempt;
    void uploadMedia(attempt);
  }
  async function uploadMedia(attempt:MediaAttempt){
    if(saving||!organization||!sameMediaAttempt(attempt))return;
    const controller=new AbortController();
    mediaController=controller;uploadingMedia=true;saving=true;mediaProblem='';notice='';
    const owner=organization, target=slug;
    const form=new FormData();
    form.append('alt',attempt.alt);
    form.append('file',attempt.file);
    try {
      const response=await fetch('/api/admin/website/pages/'+encodeURIComponent(target)+'/media?organization_id='+encodeURIComponent(owner),{
        method:'POST',credentials:'same-origin',cache:'no-store',signal:controller.signal,
        headers:{'X-Lefteria-Admin':'1','Idempotency-Key':attempt.key,Accept:'application/json'},body:form
      });
      if(controller.signal.aborted||!sameMediaAttempt(attempt))return;
      if(response.status===401){auth.invalidateSession();cancelMediaUpload();return;}
      if(response.status===403){void auth.bootstrap();cancelMediaUpload();problem='Η πρόσβαση άλλαξε.';return;}
      if(!response.ok)throw Error(websiteMediaUploadError(response.status));
      const uploaded=parseWebsiteMediaUpload(await response.json());
      if(controller.signal.aborted||!sameMediaAttempt(attempt))return;
      if(!uploaded)throw Error('Η απόκριση μεταφόρτωσης δεν επαληθεύτηκε.');
      attempt.block.url=uploaded.url;
      mediaAttempt=null;
      mediaPickerIndex=null;
      notice='Η εικόνα μεταφορτώθηκε ιδιωτικά. Αποθηκεύστε το πρόχειρο και δημοσιεύστε χωριστά.';
    }catch(error){
      if(!controller.signal.aborted&&sameMediaAttempt(attempt))
        mediaProblem=error instanceof Error?error.message:'Η μεταφόρτωση απέτυχε. Δοκιμάστε ξανά.';
    }finally{
      if(mediaController===controller){
        mediaController=null;uploadingMedia=false;saving=false;
      }
    }
  }
  function usePublishedImage(asset:PublishedMediaAsset) {
    const index=mediaPickerIndex;
    if(!canWrite || saving || isHero || index===null || !mayEditImage(index) || !organization || asset.organization_id!==organization ||
       draft.blocks[index]?.type!=='image')return;
    const url=publishedMediaUrl(asset.url);
    if(!url)return;
    draft.blocks[index].url=url;
    if(!draft.blocks[index].text.trim())draft.blocks[index].text=asset.alt.slice(0,180);
    mediaPickerIndex=null;
    notice='Η εικόνα προστέθηκε στο πρόχειρο. Αποθηκεύστε και δημοσιεύστε χωριστά.';
  }
  function setPageLayout(key:keyof WebsitePageLayout,value:number|null) {
    if(!canWrite || saving || isLockedRegion)return;
    const next:WebsitePageLayout={...draft.layout};
    if(value===null)delete next[key];
    else (next as unknown as Record<string,number|null|undefined>)[key]=value;
    if(validPageLayout(next))draft.layout=Object.keys(next).length?next:null;
  }
  function setBlockLayout(index:number,next:WebsiteBlockLayout) {
    if(!canWrite || saving || isLockedRegion || !validBlockLayout(next) || !draft.blocks[index])return;
    draft.blocks[index]={...draft.blocks[index],layout:next};
  }
  function setHeadingLevel(index:number,level:2|3|4|5|6){
    if(!canWrite || saving || isLockedRegion || ![2,3,4,5,6].includes(level) ||
       draft.blocks[index]?.type!=='heading')return;
    draft.blocks[index]={...draft.blocks[index],level};
  }
  function valid():boolean {
    if(isStadium && (organization!==BOARD_OWNER||draft.menu_parent!=='hidden'||draft.menu_order!==0||
      draft.blocks.length!==1||draft.blocks[0].type!=='paragraph'||draft.blocks[0].url!==null||
      !boardSettings(draft.blocks[0].text)))return false;
    if(isNavigationDesign && (!organization || draft.menu_parent!=='hidden' ||
      draft.menu_order!==0 || draft.blocks.length!==1 ||
      draft.blocks[0].type!=='paragraph' || draft.blocks[0].url!==null ||
      !parseNavigationDesign(draft.blocks[0].text,organization)))return false;
    if(isGlobalDesign && (draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
      draft.blocks.length!==1 || draft.blocks[0].type!=='paragraph' ||
      draft.blocks[0].url!==null || !parseGlobalDesign(draft.blocks[0].text)))return false;
    if(!validPageLayout(draft.layout)||draft.blocks.some(block=>!validBlockLayout(block.layout)||!validHeadingLevel(block)))return false;
    if(nativeSectionDefinitions.length&&(!organization||!nativeEditorialOwnerAllowed(slug,organization)||!validNativeSectionLayout(slug as NativeEditorialRegion,draft.native_sections)))return false;
    if(!nativeSectionDefinitions.length&&draft.native_sections!=null)return false;
    if(isNativeRegion && (!organization || !nativeEditorialOwnerAllowed(slug,organization) ||
      draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
      draft.blocks.length<(nativeSectionDefinitions.length&&draft.native_sections?0:1) || draft.blocks.length>12))return false;
    if(isShopLead && (organization!=='lefteria_fc' ||
       draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
       draft.blocks.length!==1 || draft.blocks[0].type!=='paragraph' ||
       draft.blocks[0].url!==null || !draft.blocks[0].text.trim() ||
       draft.blocks[0].text.length>500))return false;
    if(isAcademyLead && (organization!=='lefteria_fc_academy' ||
       draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
       draft.blocks.length!==1 || draft.blocks[0].type!=='paragraph' ||
       draft.blocks[0].url!==null || !draft.blocks[0].text.trim() ||
       draft.blocks[0].text.length>500))return false;
    if(isAboutHistory && (draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
      draft.blocks.length!==4 || draft.blocks[0].type!=='heading' ||
      draft.blocks[0].url!==null || !draft.blocks[0].text.trim() ||
      draft.blocks[0].text.length>180 || /[\r\n]/.test(draft.blocks[0].text) ||
      draft.blocks.slice(1).some(b=>b.type!=='paragraph' || b.url!==null ||
        !b.text.trim() || b.text.length>800)))return false;
    if(isContactLead && (draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
      draft.blocks.length!==1 || draft.blocks[0].type!=='paragraph' ||
      draft.blocks[0].url!==null || draft.blocks[0].text.length>500))return false;
    if(isAboutIntro && (draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
      draft.blocks.length!==2 || draft.blocks[0].type!=='heading' ||
      draft.blocks[1].type!=='paragraph' ||
      draft.blocks[0].url!==null || draft.blocks[1].url!==null ||
      draft.blocks[0].text.length>180 || draft.blocks[1].text.length>500 ||
      /[\r\n]/.test(draft.blocks[0].text)))return false;
    if(isSpotlight && (draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
      draft.blocks.length!==2 || draft.blocks[0].type!=='heading' ||
      draft.blocks[1].type!=='paragraph' || draft.blocks[0].text.length>180 ||
      draft.blocks[1].text.length>500 || /[\r\n]/.test(draft.blocks[0].text) ||
      draft.blocks[0].text.split('·').length!==3 ||
      draft.blocks[0].text.split('·').some(word=>!word.trim()||word.length>60)))return false;
    if(isHero && (draft.menu_parent!=='hidden' || draft.menu_order!==0 ||
       !validHeroImage(draft) || draft.blocks[0].type!=='heading' ||
       draft.blocks[1].type!=='paragraph' || draft.blocks[0].text.length>180 ||
       draft.blocks[1].text.length>500 || draft.blocks[0].text.split('\n').length>3))return false;
    if(!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slug) || slug.length<2 || slug.length>80 ||
       !draft.title.trim() || draft.title.length>180 || draft.summary.length>500 ||
       draft.seo_title.length>180 || draft.seo_description.length>300 ||
       !visibleParents.some(p=>p.value===draft.menu_parent) ||
       !Number.isSafeInteger(draft.menu_order) || draft.menu_order<0 || draft.menu_order>1000 ||
       draft.blocks.length<(nativeSectionDefinitions.length&&draft.native_sections?0:1) || draft.blocks.length>maxBlocks ||
       draft.blocks.some(b=>!b.text.trim() || b.text.length>5000 ||
         ((b.type==='image'||b.type==='button') && (!b.url ||
           !(/^(\/(?!\/)|https:\/\/)/i.test(b.url)) || b.url.includes('\\')))))
       return false;
    return true;
  }
  async function mutate(url:string,body:unknown,method:'POST'|'PUT'):Promise<WebsitePageRecord> {
    const response=await fetch(url,{method,credentials:'same-origin',cache:'no-store',
      headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1',Accept:'application/json'},
      body:JSON.stringify(body)});
    if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
    if(response.status===403){void auth.bootstrap();throw Error('Δεν έχετε άδεια για αυτή την ενέργεια.');}
    if(response.status===409)throw Error('Αλλαγή από άλλον διαχειριστή ή ήδη υπάρχον URL. Ανανεώστε τη λίστα και ανοίξτε ξανά τη σελίδα.');
    if(!response.ok)throw Error('Η ενέργεια απορρίφθηκε. Ελέγξτε τα πεδία και τα δικαιώματα.');
    const value:unknown=await response.json();
    const p=value as WebsitePageRecord;
    if(!value || typeof value!=='object' || p.organization_id!==organization ||
      p.slug!==slug || !Number.isSafeInteger(p.version) || !p.draft || !Array.isArray(p.draft.blocks))
      throw Error('Η απάντηση αποθήκευσης δεν επαληθεύτηκε. Ανανέωση απαιτείται.');
    return p;
  }
  function accept(page: WebsitePageRecord) {
    records=[page,...records.filter(p=>p.slug!==page.slug)];
    selected=$state.snapshot(page);slug=page.slug;creating=false;
    draft=$state.snapshot(page.draft);
  }
  async function save() {
    if(!organization || !canWrite || saving || !editing)return;
    if(!valid()){problem='Ελέγξτε τίτλο, URL (πεζά λατινικά), θέση μενού, κείμενο και εικόνες.';return;}
    saving=true;problem='';notice='';
    try {
      const url='/api/admin/website/pages'+(creating?'':'/'+encodeURIComponent(slug))+
        '?organization_id='+organization;
      const page=await mutate(url,creating?{slug,page:draft}:{expected_version:selected?.version,page:draft},
        creating?'POST':'PUT');
      accept(page);notice='Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Η δημοσιευμένη σελίδα δεν άλλαξε.';
    } catch(e){problem=e instanceof Error?e.message:'Αποτυχία αποθήκευσης.';}
    finally{saving=false;}
  }
  async function publication(publish:boolean) {
    if(!organization || !selected || !canPublish || dirty || saving)return;
    if(!window.confirm(isStadium?(publish?'Δημοσίευση των πινακίδων στο PlayerX;':'Απόσυρση των πινακίδων από το PlayerX;'):publish?'Δημοσίευση του ελεγμένου πρόχειρου στη δημόσια ιστοσελίδα;':
      'Απόσυρση της σελίδας από τη δημόσια ιστοσελίδα;'))return;
    saving=true;problem='';notice='';
    try {
      const page=await mutate('/api/admin/website/pages/'+encodeURIComponent(slug)+
        '/publication?organization_id='+organization,
        {expected_version:selected.version,publish},'POST');
      accept(page);publicationChanged();notice=publish?'Η σελίδα δημοσιεύτηκε.':'Η δημόσια σελίδα αποσύρθηκε.';
    } catch(e){problem=e instanceof Error?e.message:'Η δημοσίευση απέτυχε.';}
    finally{saving=false;}
  }
</script>

<svelte:head><title>Σελίδες · Visual Builder | Λευτεριά FC</title></svelte:head>

{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="pages" busy={$auth.busy || saving} onLogout={logout}>
    <div class="cms" data-testid="website-page-builder">
      <header class="admin-page-heading cms-header">
        <h1>Σχεδιαστής ιστοσελίδας</h1>
        {#if permitted.length}<div class="cms-scope"><label>Οργανισμός
            <select value={organization ?? ''} disabled={saving} onchange={event=>{
              setOrganization(event.currentTarget.value as PublicOrganization);
              event.currentTarget.value=organization??'';
            }}
              aria-label="Οργανισμός διαχείρισης σελίδων">
              {#each permitted as owner (owner.id)}
                <option value={owner.id}>{owner.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>
              {/each}
            </select>
          </label></div>{/if}
      </header>
      {#if permitted.length}
        {#if organization && permitted.some(owner=>owner.id===organization) && !loading && !listProblem}
          {#key JSON.stringify([$auth.session.user.id,organization])}
            <WebsiteHealth {organization} {records} user={$auth.session.user}
              onOpen={canWrite && !saving ? openPage : undefined} />
          {/key}
        {/if}
        <button type="button" class="cms-library-toggle admin-secondary" aria-controls="cms-page-library"
          aria-expanded={libraryOpen} onclick={()=>libraryOpen=!libraryOpen}>Σελίδες &amp; εργαλεία <span aria-hidden="true">{libraryOpen?'−':'+'}</span></button>
        <div class="cms-grid">
          <aside class="cms-library" id="cms-page-library" data-open={libraryOpen} aria-label="Σελίδες οργανισμού">
            <div class="cms-library-heading"><h2>Σελίδες</h2>
              {#if canWrite}<button type="button" class="admin-secondary" disabled={saving} onclick={newPage}>+ Νέα</button>{/if}
            </div>
            <details class="cms-library-group" open>
              <summary>Αποθηκευμένες σελίδες</summary>
              <label class="cms-page-search">Αναζήτηση σελίδας
                <input type="search" bind:value={pageQuery} bind:this={pageSearch} placeholder="Τίτλος ή διαδρομή" maxlength="100"/>
              </label>
              <label class="cms-page-search">Κατάσταση δημοσίευσης
                <select bind:value={publicationFilter} data-testid="cms-page-status">
                  <option value="all">Όλες οι σελίδες</option>
                  <option value="draft">Μόνο πρόχειρα</option>
                  <option value="published">Δημοσιευμένες</option>
                </select>
              </label>
              {#if pageQuery||publicationFilter!=='all'}
                <button type="button" class="admin-secondary cms-reload" onclick={()=>{resetPageFilters();pageSearch?.focus();}}>Καθαρισμός φίλτρων</button>
              {/if}
              {#if loading}
                <p role="status">Φόρτωση…</p>
              {:else if listProblem}
                <p class="cms-error" role="alert">{listProblem}</p>
              {:else if !records.length}
                <p class="admin-muted">Δεν έχουν δημιουργηθεί σελίδες.</p>
              {:else}
                <p class="cms-page-count" role="status">{filteredPages.length} από {records.length} στη λίστα</p>
                <nav aria-label="Επεξεργασία σελίδας" class="cms-page-list">
                  {#each filteredPages as page (page.slug)}
                    <button type="button" class:cms-selected={picked===page.slug} disabled={saving}
                      onclick={()=>openPage(page)} aria-current={picked===page.slug?'page':undefined}>
                      <strong>{page.draft.title || page.slug}</strong>
                      <small>/{page.slug} · {page.published ? 'Δημοσιευμένη' : 'Πρόχειρο'}</small>
                    </button>
                  {/each}
                </nav>
                {#if !filteredPages.length}<p class="admin-muted">Δεν βρέθηκε σελίδα.</p>{/if}
              {/if}
              <button type="button" class="admin-secondary cms-reload" onclick={()=>retry++} disabled={loading || saving}>Ανανέωση λίστας</button>
            </details>
            {#if canWrite}
              <details class="cms-library-group" open>
                <summary>Σχεδιασμός ιστοσελίδας</summary>
                <div class="cms-library-actions">
              {#if organization===BOARD_OWNER}
                <button type="button" class="admin-secondary" disabled={loading||saving}
                  onclick={openStadium} data-testid="edit-playerx-boards">Πινακίδες γηπέδου PlayerX</button>
              {/if}
              <button type="button" class="admin-secondary" onclick={openNavigationDesign}
                disabled={loading||saving} data-testid="edit-navigation-design">
                Διαχείριση μενού / υπομενού
              </button>
              <button type="button" class="admin-secondary" onclick={openGlobalDesign}
                disabled={loading||saving} data-testid="edit-global-design">
                Τυπογραφία & χρώματα
              </button>
                </div>
              </details>
            {/if}
            {#if canWrite && nativeRegionOptions.length}
              <details class="cms-library-group" data-testid="cms-native-regions">
                <summary>Δυναμικές σελίδες</summary>
                <div class="cms-library-actions">
                  <p class="admin-muted">Επεξεργαστείτε τις ενότητες γύρω από τα ζωντανά δεδομένα.</p>
                {#each nativeRegionOptions as region (region)}
                  <button type="button" class="admin-secondary"
                    onclick={()=>openNativeRegion(region)} disabled={loading||saving}
                    data-testid={'edit-native-'+region}>{nativeRegionLabels[region]}</button>
                {/each}
                </div>
              </details>
            {/if}
            {#if canWrite}<details class="cms-library-group">
              <summary>Εισαγωγικά κείμενα</summary>
              <div class="cms-library-actions">
            {#if canWrite && organization==='lefteria_fc'}
              <button type="button" class="admin-secondary" onclick={openShopEditorialLead}
                disabled={loading || saving} data-testid="edit-canonical-shop-lead">
                Επεξεργασία εισαγωγής · Κατάστημα
              </button>
            {/if}
            {#if canWrite && organization==='lefteria_fc_academy'}
              <button type="button" class="admin-secondary" onclick={()=>openAcademyEditorialLead(CANONICAL_ACADEMY_INTRO_SLUG)}
                disabled={loading || saving} data-testid="edit-canonical-academy-intro">
                Επεξεργασία εισαγωγής · Ακαδημία
              </button>
              <button type="button" class="admin-secondary" onclick={()=>openAcademyEditorialLead(CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG)}
                disabled={loading || saving} data-testid="edit-canonical-academy-registration">
                Επεξεργασία εισαγωγής · Εγγραφές Ακαδημίας
              </button>
              <button type="button" class="admin-secondary" onclick={()=>openAcademyEditorialLead(CANONICAL_ACADEMY_GROUPS_LEAD_SLUG)}
                disabled={loading || saving} data-testid="edit-canonical-academy-groups">
                Επεξεργασία εισαγωγής · Τμήματα Ακαδημίας
              </button>
              <button type="button" class="admin-secondary" onclick={()=>openAcademyEditorialLead(CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG)}
                disabled={loading || saving} data-testid="edit-canonical-academy-philosophy">
                Επεξεργασία εισαγωγής · Φιλοσοφία Ακαδημίας
              </button>
            {/if}
            {#if canWrite}<button type="button" class="admin-secondary" onclick={openCanonicalAboutHistory}
              disabled={loading || saving} data-testid="edit-canonical-about-history">
              Επεξεργασία ιστορίας · Σχετικά με τον σύλλογο
            </button>{/if}
            {#if canWrite}<button type="button" class="admin-secondary" onclick={openCanonicalContactLead}
              disabled={loading || saving} data-testid="edit-canonical-contact-lead">
              Επεξεργασία εισαγωγής · Επικοινωνία
            </button>{/if}
            {#if canWrite}<button type="button" class="admin-secondary" onclick={openCanonicalAboutIntro}
              disabled={loading || saving} data-testid="edit-canonical-about-intro">
              Επεξεργασία εισαγωγής · Σχετικά με τον σύλλογο
            </button>{/if}
            {#if canWrite}<button type="button" class="admin-secondary" onclick={openHomepageHero} disabled={loading || saving}>Επεξεργασία Hero αρχικής · {organization==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</button>{/if}
            {#if canWrite && organization==='lefteria_fc_academy'}
              <button type="button" class="admin-secondary" onclick={openAcademySpotlight} disabled={loading || saving}>
                Επεξεργασία Spotlight Ακαδημίας · αρχική σελίδα
              </button>
            {/if}
              </div>
            </details>{/if}
            <details class="cms-library-group" data-testid="cms-canonical-pages">
              <summary>Πηγές δεδομένων</summary>
              <p>Η διάταξη ορίζεται εδώ. Οι αλλαγές στα στοιχεία γίνονται στην αντίστοιχη ενότητα και εμφανίζονται στο κοινό που έχει πρόσβαση.</p>
              <div class="cms-canonical-routes">
              {#each visibleCanonicalPages as destination (destination.href)}
                <a href={destination.href} class="cms-canonical-link">
                  <strong>{destination.name}</strong><small>{destination.editor} ↗</small>
                </a>
              {/each}
              </div>
            </details>
          </aside>
          <div class="cms-workspace">
            {#if editing}
              <header class="cms-publication-bar" data-testid="cms-publication-bar">
                <div class="cms-draft-meta">
                  <span>{dirty ? 'Μη αποθηκευμένες αλλαγές' : selected?.published ? 'Δημοσιευμένη σελίδα' : 'Ιδιωτικό πρόχειρο'}{#if selected} · v{selected.version}{/if}</span>
                  <strong>{draft.title || 'Χωρίς τίτλο'}</strong>
                </div>
                  <div class="cms-action-row">
                    {#if canWrite}<button type="submit" form="cms-editor-form" class="admin-primary" disabled={saving || !dirty}>{uploadingMedia?'Μεταφόρτωση…':saving?'Αποθήκευση…':'Αποθήκευση πρόχειρου'}</button>{/if}
                    {#if selected?.published && canPublish}
                      {#if !dirty}<button type="button" class="admin-secondary" disabled={saving}
                        onclick={()=>void publication(true)}>Επαναδημοσίευση πρόχειρου</button>{/if}
                      <RecordActions label={'Ενέργειες σελίδας: '+draft.title} disabled={saving}
                        context={JSON.stringify([$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions,organization,selected.slug,selected.version,dirty,canPublish,publicPreviewHref])}>
                        {#snippet more()}
                          {#if publicPreviewHref}<a href={publicPreviewHref} target="_blank" rel="noopener noreferrer">Δημόσια προβολή ↗</a>{/if}
                          <button type="button" data-danger disabled={dirty || saving} onclick={()=>void publication(false)}>Απόσυρση</button>
                        {/snippet}
                      </RecordActions>
                    {:else}
                      {#if selected && canPublish}
                        <button type="button" class="admin-secondary" disabled={dirty || saving}
                          onclick={()=>void publication(true)}>Έγκριση & δημοσίευση</button>
                      {/if}
                      {#if publicPreviewHref}<a class="admin-secondary" href={publicPreviewHref} target="_blank" rel="noopener noreferrer">Δημόσια προβολή ↗</a>{/if}
                    {/if}
                  </div>
                {#if selected?.published && dirty}<p class="admin-muted cms-action-hint">Αποθηκεύστε και εγκρίνετε τις νέες αλλαγές χωριστά.</p>{/if}
                {#if notice}<p role="status" class="cms-success">{notice}</p>{/if}
                {#if problem}<p role="alert" class="cms-error">{problem}</p>{/if}
              </header>
              <div class="cms-editing-layout" class:cms-design-layout={isStadium || isGlobalDesign || isNavigationDesign}>

              {#if !isStadium && !isNavigationDesign && !isGlobalDesign}
                <section class="cms-stage" aria-label="Καμβάς σελίδας" data-testid="cms-page-stage">
                  <div class="cms-stage-toolbar">
                    <div class="cms-view-switch" role="group" aria-label="Προβολή καμβά">
                      <button type="button" aria-pressed={canvasMode==='edit'} onclick={()=>canvasMode='edit'}>Επεξεργασία</button>
                      {#if nativeSectionDefinitions.length && canWrite}
                        <button type="button" aria-pressed={canvasMode==='design'} onclick={()=>canvasMode='design'}>Σχεδίαση</button>
                      {/if}
                      <button type="button" aria-pressed={canvasMode==='preview'} onclick={()=>canvasMode='preview'}>Προεπισκόπηση</button>
                    </div>
                    {#if nativeSectionDefinitions.length && canWrite}
                      <div class="cms-view-switch" role="group" aria-label="Ιστορικό διάταξης">
                        <button type="button" disabled={saving||!undoStack.length} onclick={()=>applyPlacements(undoStack[undoStack.length-1],'undo')}>↶ Αναίρεση</button>
                        <button type="button" disabled={saving||!redoStack.length} onclick={()=>applyPlacements(redoStack[redoStack.length-1],'redo')}>↷ Επανάληψη</button>
                      </div>
                    {/if}
                    <div class="cms-view-switch" role="group" aria-label="Πλάτος καμβά">
                      <button type="button" aria-pressed={viewportMode==='desktop'} onclick={()=>viewportMode='desktop'}>Υπολογιστής</button>
                      <button type="button" aria-pressed={viewportMode==='tablet'} onclick={()=>viewportMode='tablet'}>Τάμπλετ</button>
                      <button type="button" aria-pressed={viewportMode==='mobile'} onclick={()=>viewportMode='mobile'}>Κινητό</button>
                    </div>
                    <a class="cms-inspector-link" href="#cms-editor-form">Ιδιότητες</a>
                  </div>
                  <div class="cms-stage-scroll" class:cms-stage-preview={canvasMode!=='edit'}>
                    <div class="cms-artboard" data-viewport={viewportMode} class:cms-phone={viewportMode==='mobile'} style={globalDesignCssVars(publishedDesign)}>
                      <header class="cms-preview-heading">
                        <span class="cms-preview-status">{canvasMode==='preview'?'Ιδιωτική προεπισκόπηση':!canWrite?'Μόνο ανάγνωση':isLockedRegion?'Επεξεργασία κειμένου':'Σύρετε ή επιλέξτε ενότητες στον καμβά'}</span>
                        <h2>{draft.title || 'Τίτλος σελίδας'}</h2>
                        {#if draft.summary}<p>{draft.summary}</p>{/if}
                      </header>
                      {#if canvasMode!=='edit'}
                        {#if organization && nativeSectionDefinitions.length && nativeEditorialOwnerAllowed(slug, organization)}
                          <NativeRoutePreview region={slug} owner={organization} {draft} design={canvasMode==='design'}
                            writable={canWrite&&!saving} onMove={reorderNativeSection}/>
                        {:else}
                          <div class="cms-rendered-page" inert>
                            <WebsitePageBlocks blocks={draft.blocks} pageLayout={draft.layout}/>
                          </div>
                        {/if}
                      {:else}
                        <WebsiteVisualCanvas blocks={draft.blocks} maxBlocks={maxBlocks} selected={selectedCanvasBlock}
                          pageLayout={resolveWebsitePageLayout(draft.layout,publishedPageDefaults)} onLayout={setBlockLayout} onLevel={setHeadingLevel}
                          editable={canWrite} locked={isLockedRegion} busy={saving}
                          onEdit={editCanvasText} onMove={moveCanvasBlock}
                          onInsert={insertBlock} onSelect={selectCanvasBlock}/>
                      {/if}
                    </div>
                  </div>
                </section>
              {/if}
              <section class="cms-editor" aria-label="Ιδιότητες σελίδας και ενοτήτων">
                <header class="cms-editor-heading"><h2>Ιδιότητες</h2></header>
                <form id="cms-editor-form" tabindex="-1" novalidate aria-busy={saving} onsubmit={e=>{e.preventDefault();void save();}}>
                  <details class="cms-page-settings" open={isGlobalDesign || isNavigationDesign || (creating && !isLockedRegion && !isNativeRegion)}>
                    <summary>Ιδιότητες σελίδας</summary>
                    <div class="cms-page-settings-fields">
                  <div class="cms-field-grid">
                    <label>Τίτλος σελίδας <input required maxlength="180" bind:value={draft.title} disabled={!canWrite || saving}/></label>
                    <label>URL (slug, μοναδικό στον οργανισμό) <input required minlength="2" maxlength="80"
                      pattern="[a-z0-9]+(-[a-z0-9]+)*" placeholder="our-values" bind:value={slug}
                      disabled={!creating || !canWrite || saving || isNativeRegion || isLockedRegion}/></label>
                  </div>
                  {#if !isLockedRegion}
                    <fieldset class="cms-layout-fieldset" data-testid="cms-global-layout">
                      <legend>
                        <span class="admin-hint-row">Διάταξη σελίδας
                          <ContextHint label="Εξαιρέσεις από τις γενικές ρυθμίσεις" context={[$auth.session?.user.id,organization,slug].join(':')}
                            text="Κάθε πεδίο ακολουθεί τη δημοσιευμένη γενική ρύθμιση του οργανισμού. Αν επιλέξετε δική σας τιμή, ισχύει μόνο σε αυτή τη σελίδα."/>
                        </span>
                      </legend>
                      <div class="cms-field-grid" data-testid="cms-page-layout-overrides">
                        {#each Object.keys(PAGE_LAYOUT_CHOICES) as key (key)}
                          <label>{key==='max_width'?'Μέγιστο πλάτος περιεχομένου':key==='gap'?'Κενό μεταξύ blocks':key==='side_padding'?'Πλευρικό περιθώριο':key==='margin_top'?'Άνω περιθώριο σελίδας':'Κάτω περιθώριο σελίδας'}
                            <select value={draft.layout?.[key as keyof WebsitePageLayout] ?? ''}
                              data-testid={'cms-page-override-'+key}
                              onchange={e=>setPageLayout(key as keyof WebsitePageLayout,e.currentTarget.value===''?null:Number(e.currentTarget.value))}
                              disabled={!canWrite||saving}>
                              <option value="">Γενική ρύθμιση ({key==='max_width'&&publishedPageDefaults.max_width===95?'95%':publishedPageDefaults[key as keyof WebsitePageLayout]+' px'})</option>
                              {#each PAGE_LAYOUT_CHOICES[key as keyof typeof PAGE_LAYOUT_CHOICES] as option (option)}
                                <option value={option}>{key==='max_width'&&option===95?'Ευέλικτο · 95%':option+' px'}</option>
                              {/each}
                            </select>
                          </label>
                        {/each}
                      </div>
                      <button type="button" class="admin-secondary" data-testid="cms-page-reset-inheritance"
                        disabled={!canWrite||saving||!draft.layout}
                        onclick={()=>{if(canWrite&&!saving&&!isLockedRegion)draft.layout=null;}}>
                        Επαναφορά όλων στις γενικές ρυθμίσεις
                      </button>
                      <p class="admin-muted">Αποθηκεύστε το ιδιωτικό πρόχειρο και δημοσιεύστε για να εφαρμοστεί η αλλαγή. Τα δεδομένα και οι προστατευμένες φόρμες δεν επηρεάζονται.</p>
                    </fieldset>
                  {/if}
                  {#if isHero && organization}
                    <fieldset disabled={!canWrite||saving||creating} data-testid="hero-image-window">
                      <legend>Κεντρική εικόνα αρχικής</legend>
                      <label><input type="checkbox" checked={!!draft.hero_window}
                        onchange={event=>setHeroImage(event.currentTarget.checked)}/> Προγραμματισμένη εικόνα</label>
                      {#if creating}<p>Αποθηκεύστε πρώτα το κείμενο για να ανεβάσετε εικόνα.</p>{/if}
                      {#if draft.hero_window}
                        <p>Ανεβάστε την εικόνα παρακάτω. Μετά τη δημοσίευση, η εικόνα και ο σύνδεσμός της θα είναι διαθέσιμα στο κοινό μόνο τις επιλεγμένες ημέρες, με ώρα Κύπρου.</p>
                        <p class="admin-muted">Η προεπισκόπηση παραμένει διαθέσιμη στους εξουσιοδοτημένους συντάκτες. Αντίγραφα που έχουν ήδη αποθηκευτεί δεν μπορούν να ανακληθούν.</p>
                        {#if reusableHero && draft.blocks[2]?.url!==reusableHero.image.url}
                          <button type="button" class="admin-secondary" onclick={reuseHeroImage}>Χρήση της εικόνας της δημοσιευμένης έκδοσης</button>
                        {/if}
                        <label>Από<input required type="date" bind:value={draft.hero_window.starts_on}/></label>
                        <label>Έως και<input required min={draft.hero_window.starts_on} type="date" bind:value={draft.hero_window.ends_on}/></label>
                        <label>Εστίαση στο κινητό · οριζόντια {draft.hero_window.phone_x}%
                          <input type="range" min="0" max="100" step="1" bind:value={draft.hero_window.phone_x}/></label>
                        <label>Κατακόρυφα {draft.hero_window.phone_y}%
                          <input type="range" min="0" max="100" step="1" bind:value={draft.hero_window.phone_y}/></label>
                      {/if}
                    </fieldset>
                    {#if draft.hero_window}
                      <HeroImagePreview owner={organization} settings={draft.hero_window} image={draft.blocks[2]?.url??null}/>
                    {/if}
                  {/if}
                  {#if isSpotlight}<p class="admin-muted">Η αλλαγή αφορά μόνο τον τρίπτυχο τίτλο (τρεις λέξεις ή φράσεις χωρισμένες με ·) και την περιγραφή της προβολής Ακαδημίας στην αρχική σελίδα. Εικόνα, κουμπί και πραγματικός αριθμός τμημάτων διατηρούνται. Δημοσίευση μόνο μετά την έγκριση.</p>{/if}
                  <label>Σύντομη περιγραφή <textarea rows="2" maxlength="500" bind:value={draft.summary} disabled={!canWrite || saving}></textarea></label>
                  <div class="cms-field-grid">
                    <label>Θέση στο μενού <select bind:value={draft.menu_parent} disabled={!canWrite || saving || isLockedRegion || isNativeRegion}>
                      {#each visibleParents as parent (parent.value)}<option value={parent.value} disabled={parent.value==='matches'}>{parent.label}</option>{/each}
                    </select></label>
                    <label>Σειρά στο μενού (0 = πρώτη) <input type="number" min="0" max="1000" step="1" bind:value={draft.menu_order} disabled={!canWrite || saving || isLockedRegion || isNativeRegion}/></label>
                  </div>
                  {#if !isLockedRegion}<details class="cms-seo"><summary>SEO · τίτλος και περιγραφή αναζήτησης</summary>
                    <label>SEO τίτλος <input maxlength="180" bind:value={draft.seo_title} disabled={!canWrite || saving}/></label>
                    <label>Meta description <textarea rows="2" maxlength="300" bind:value={draft.seo_description} disabled={!canWrite || saving}></textarea></label>
                  </details>{/if}
                    </div>
                  </details>
                  {#if isStadium && organization===BOARD_OWNER}
                    {#key selected?.version}
                      <StadiumBoards value={draft.blocks[0]?.text??''} disabled={!canWrite||saving}
                        change={value=>{if(draft.blocks[0])draft.blocks[0].text=value;}}/>
                    {/key}
                  {:else if isNavigationDesign && organization}
                    <WebsiteNavigationEditor value={draft.blocks[0]?.text ?? ''}
                      {organization} onChange={value=>{if(draft.blocks[0])draft.blocks[0].text=value}}
                      disabled={!canWrite||saving}/>
                  {:else if isGlobalDesign}
                    <WebsiteGlobalDesignEditor value={draft.blocks[0]?.text ?? ''}
                      onChange={value=>{if(draft.blocks[0])draft.blocks[0].text=value}}
                      disabled={!canWrite||saving}/>
                  {:else}
                  {#if nativeSectionDefinitions.length}
                    <NativeSectionCanvas sections={nativeSectionRows} {sourceLinks} writable={canWrite&&!saving}
                      onReorder={reorderNativeSection} onToggle={toggleNativeSection}/>
                    {#if slug==='canonical-academy-sections' && organization==='lefteria_fc_academy'}
                      <fieldset disabled={!canWrite||saving} data-testid="academy-trial-window">
                        <legend>Αιτήματα για δοκιμαστικά</legend>
                        <label><input type="checkbox" checked={!!draft.native_sections?.trial_window}
                          onchange={event=>setTrialWindow(event.currentTarget.checked)}/> Ορισμός περιόδου για τα δημοσιευμένα τμήματα</label>
                        {#if draft.native_sections?.trial_window}
                          <div class="cms-field-grid">
                            <label>Από<input required type="date" bind:value={draft.native_sections.trial_window.starts_on}/></label>
                            <label>Έως και<input required type="date" min={draft.native_sections.trial_window.starts_on}
                              bind:value={draft.native_sections.trial_window.ends_on}/></label>
                          </div>
                          <p>Ισχύει μετά τη δημοσίευση, με ώρα Κύπρου, στην ιστοσελίδα και την εφαρμογή. Το αίτημα δεν δεσμεύει θέση.</p>
                        {:else}
                          <p>Χωρίς δημοσιευμένη περίοδο οι οικογένειες μπορούν να ζητήσουν πληροφορίες για το τμήμα.</p>
                        {/if}
                      </fieldset>
                    {/if}
                    {#if (slug==='canonical-home-sections' && organization==='lefteria_fc') || (slug==='canonical-academy-sections' && organization==='lefteria_fc_academy')}
                      <fieldset disabled={!canWrite||saving} data-testid="sponsor-window">
                        <legend>Χορηγός στην αρχική · {organization==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</legend>
                        <label><input type="checkbox" checked={!!draft.native_sections?.sponsor_window}
                          onchange={event=>setSponsorWindow(event.currentTarget.checked)}/> Προβολή ενός χορηγού για συγκεκριμένη περίοδο</label>
                        {#if draft.native_sections?.sponsor_window}
                          <div class="cms-field-grid">
                            <label>Από<input required type="date" bind:value={draft.native_sections.sponsor_window.starts_on}/></label>
                            <label>Έως και<input required type="date" min={draft.native_sections.sponsor_window.starts_on} bind:value={draft.native_sections.sponsor_window.ends_on}/></label>
                          </div>
                          <PublicCreativePicker owner={organization} kind="sponsor" approved={draft.native_sections.sponsor_window.sponsor.key}
                            change={key=>{if(canWrite && !saving && draft.native_sections?.sponsor_window)draft.native_sections.sponsor_window.sponsor.key=key;}}/>
                          <p>Εκτός περιόδου η συγκεκριμένη ζώνη κρύβεται. Για επαναφορά όλων των χορηγών απενεργοποιήστε την επιλογή.</p>
                        {/if}
                      </fieldset>
                    {/if}
                    {#if slug==='canonical-home-sections' && organization==='lefteria_fc'}
                      {#key JSON.stringify([organization,slug,selected?.version,$auth.session?.user.id])}
                      <MatchReportPicker current={draft.native_sections?.match_report} disabled={!canWrite||saving}
                        change={value=>{
                          const layout=resolveNativeSectionLayout('canonical-home-sections',draft.native_sections);
                          if(layout&&canWrite&&!saving)draft.native_sections={...layout,match_report:value};
                        }}/>
                      {/key}
                      <fieldset disabled={!canWrite||saving} data-testid="shop-window">
                        <legend>Προβολή καταστήματος στην αρχική</legend>
                        <label><input type="checkbox" checked={!!draft.native_sections?.shop_window}
                          onchange={event => setShopWindow(event.currentTarget.checked)} /> Προγραμματισμένη προβολή</label>
                        {#if draft.native_sections?.shop_window}
                          <div class="cms-field-grid">
                            <label>Από<input required type="date" bind:value={draft.native_sections.shop_window.starts_on}/></label>
                            <label>Έως και<input required type="date" min={draft.native_sections.shop_window.starts_on} bind:value={draft.native_sections.shop_window.ends_on}/></label>
                            <label>Εικόνα<select value={draft.native_sections.shop_window.artwork}
                              onchange={event=>{
                                const shop=draft.native_sections?.shop_window;
                                if(!shop||saving||!canWrite)return;
                                shop.artwork=event.currentTarget.value as typeof shop.artwork;
                                shop.product=shop.artwork==='product'?{audience:'all_ages',key:''}:null;
                              }}>
                              <option value="sideline">Sideline Society</option>
                              <option value="catalog">Δημοσιευμένη εικόνα καταστήματος</option>
                              <option value="product">Συγκεκριμένο προϊόν</option>
                            </select></label>
                          </div>
                          {#if draft.native_sections.shop_window.artwork==='product'}
                            <PublicCreativePicker owner={organization} kind="product" approved={draft.native_sections.shop_window.product?.key??''}
                              change={key=>{if(canWrite && !saving && draft.native_sections?.shop_window?.product)draft.native_sections.shop_window.product.key=key;}}/>
                          {/if}
                          <p>Ισχύουν οι ημερομηνίες Κύπρου. Εκτός περιόδου η ενότητα κρύβεται. Η προεπισκόπηση δείχνει την τρέχουσα δημοσιευμένη εικόνα.</p>
                        {/if}
                      </fieldset>
                    {/if}
                    {#if canWrite && selected?.published}
                      <button type="button" disabled={saving} onclick={() => {
                        const layout=resolveNativeSectionLayout(slug as NativeEditorialRegion,selected?.published?.native_sections);
                        if(layout) applyPlacements(layout.placements);
                      }}>Επαναφορά δημοσιευμένης διάταξης στο πρόχειρο</button>
                    {/if}
                    {#if canWrite && previousLayout && selected?.previous_layout_at}
                      <button type="button" data-testid="restore-previous-layout" disabled={saving} onclick={() => {
                        if(canWrite && !saving && previousLayout) applyPlacements(previousLayout.placements);
                      }}>Επαναφορά προηγούμενης διάταξης ({new Date(selected.previous_layout_at).toLocaleString('el-GR',{timeZone:'Asia/Nicosia'})}) στο πρόχειρο</button>
                      <p>Αλλάζουν μόνο η σειρά και η ορατότητα των ενοτήτων. Ελέγξτε την προεπισκόπηση και αποθηκεύστε το πρόχειρο. Η δημοσίευση γίνεται ξεχωριστά.</p>
                    {/if}
                  {/if}
                  <div class="cms-block-heading">
                    <h3>Ενότητες</h3>
                    {#if !isLockedRegion&&canWrite}
                      <ContextHint label="Οργάνωση ενοτήτων" context={[$auth.session?.user.id,organization,slug].join(':')}
                        text="Σύρετε τη λαβή ⠿ για να αλλάξετε τη σειρά. Από το μενού κάθε ενότητας μπορείτε να τη μετακινήσετε, να την αντιγράψετε ή να την αφαιρέσετε."/>
                    {/if}
                    <span>{draft.blocks.length} / {maxBlocks}</span>
                  </div>
                  <p class="cms-block-status" role="status" aria-live="polite" aria-atomic="true">{blockMessage}</p>
                  <div class="cms-block-list" bind:this={blockList} tabindex="-1">
                    {#each draft.blocks as block, index (block)}
                      <div class="cms-block" data-testid="website-page-block"
                        role="group" aria-label={'Ιδιότητες ενότητας '+(index+1)}
                        class:cms-block-selected={selectedCanvasBlock===index}
                        class:cms-dragging={draggingBlock===index}
                        class:cms-drop-target={dropTarget===index && draggingBlock!==index}
                        ondragover={e=>blockDragOver(e,index)}
                        ondrop={e=>blockDrop(e,index)}>
                        <div class="cms-block-tools">
                          <button type="button" class="cms-block-select" aria-pressed={selectedCanvasBlock===index} onclick={()=>selectCanvasBlock(index)}>
                            {index+1} · {block.type==='heading'?'Τίτλος':block.type==='paragraph'?'Κείμενο':block.type==='image'?'Εικόνα':'Κουμπί'}
                          </button>
                          {#if !isLockedRegion&&canWrite}
                            <RecordActions label={'Ενέργειες ενότητας '+(index+1)} disabled={saving}
                              context={JSON.stringify([$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions,organization,slug,selected?.version,index,block.type,draft.blocks.length,canWrite])}>
                              {#snippet primary()}
                                <button type="button" class="cms-drag-handle" draggable={canWrite && !saving}
                                  aria-label="Σύρετε το block για αναδιάταξη" disabled={!canWrite || saving}
                                  ondragstart={e=>blockDragStart(e,index)} ondragend={clearBlockDrag}>⠿</button>
                              {/snippet}
                              {#snippet more()}
                                <button type="button" disabled={index===0 || !canWrite || saving} onclick={()=>moveBlock(index,-1)}>Μετακίνηση πάνω</button>
                                <button type="button" disabled={index===draft.blocks.length-1 || !canWrite || saving} onclick={()=>moveBlock(index,1)}>Μετακίνηση κάτω</button>
                                <button type="button" disabled={draft.blocks.length>=maxBlocks || !canWrite || saving} onclick={()=>duplicateBlock(index)}>Αντιγραφή block</button>
                                <button type="button" data-danger disabled={draft.blocks.length<=(nativeSectionDefinitions.length?0:1) || !canWrite || saving} onclick={()=>removeBlock(index)}>Αφαίρεση block</button>
                              {/snippet}
                            </RecordActions>
                          {/if}
                        </div>
                        {#if isLockedRegion || selectedCanvasBlock===index}
                        <label>{block.type==='image'?'Εναλλακτικό κείμενο εικόνας':block.type==='button'?'Ετικέτα κουμπιού':'Κείμενο'}
                          {#if block.type==='paragraph'}
                            <textarea rows="4" maxlength={isLockedRegion?500:5000} value={block.text} oninput={e=>draft.blocks[index].text=e.currentTarget.value} disabled={!canWrite || saving}></textarea>
                          {:else if isHero && block.type==='heading'}
                            <textarea rows="3" maxlength="180" value={block.text} oninput={e=>draft.blocks[index].text=e.currentTarget.value} disabled={!canWrite || saving}></textarea>
                          {:else if isSpotlight && block.type==='heading'}
                            <input maxlength="180" value={block.text} oninput={e=>draft.blocks[index].text=e.currentTarget.value} disabled={!canWrite || saving}/>
                          {:else}
                            <input maxlength={isHero && block.type==='image'?500:5000} placeholder={block.type==='heading'?'Τίτλος ενότητας':undefined} value={block.text} oninput={e=>draft.blocks[index].text=e.currentTarget.value} disabled={!canWrite || saving}/>
                          {/if}
                        </label>
                        {#if block.type==='heading' && !isLockedRegion}
                          <label>Σημασιολογικό επίπεδο τίτλου
                            <select data-testid="cms-heading-level" value={block.level??2}
                              disabled={!canWrite||saving}
                              onchange={e=>draft.blocks[index].level=Number(e.currentTarget.value) as 2|3|4|5|6}>
                              {#each [2,3,4,5,6] as level}<option value={level}>H{level}</option>{/each}
                            </select>
                          </label>
                        {/if}
                        {#if block.type==='image' && canWrite && mayEditImage(index)}
                          {#if creating || !selected}
                            <ImageResolutionHint kind={websiteImageRecommendation(block.layout?.width)}/>
                            <p class="admin-muted">Αποθηκεύστε πρώτα τη νέα σελίδα με έγκυρο περιεχόμενο. Στη συνέχεια μπορείτε να ανεβάσετε εικόνες στο ιδιωτικό πρόχειρο.</p>
                          {:else}
                            {#key JSON.stringify([mediaScope(),index,block.text,block.url])}
                              <ImageFilePicker kind={websiteImageRecommendation(block.layout?.width)}
                                label={block.url?'Αντικατάσταση εικόνας από συσκευή':'Επιλογή εικόνας από συσκευή'}
                                acceptedTypes={['image/jpeg','image/png','image/webp']} maxBytes={10*1024*1024}
                                uploadDetails="JPEG, PNG ή WebP · έως 10 MiB. Προσθέστε πρώτα περιγραφή εικόνας."
                                disabled={saving||!validWebsiteMediaAlt(block.text)}
                                onConfirm={file=>beginMediaUpload(index,file)}/>
                            {/key}
                            {#if mediaAttempt?.index===index}
                              {#if uploadingMedia}
                                <p role="status">Μεταφόρτωση και βελτιστοποίηση…</p>
                                <button type="button" class="admin-secondary" onclick={cancelMediaUpload}>Ακύρωση μεταφόρτωσης</button>
                              {:else if mediaProblem}
                                <p role="alert">{mediaProblem}</p>
                                <button type="button" class="admin-primary" disabled={saving} onclick={()=>mediaAttempt&&void uploadMedia(mediaAttempt)}>Δοκιμή ξανά</button>
                                <button type="button" class="admin-secondary" onclick={cancelMediaUpload}>Ακύρωση</button>
                              {/if}
                            {/if}
                          {/if}
                        {/if}
                        {#if (block.type==='image' && !isHero) || block.type==='button'}
                          <label>{block.type==='image'?'Σύνδεσμος εικόνας (προαιρετική εναλλακτική)':'Προορισμός κουμπιού'}
                            <input type="text" maxlength="2048" placeholder="https://… ή /…" value={block.url ?? ''}
                              oninput={e=>draft.blocks[index].url=e.currentTarget.value} disabled={!canWrite || saving}/>
                          </label>
                        {/if}
                        {#if block.type==='image' && canWrite && !isHero && mayEditImage(index)}
                          <button type="button" class="cms-media-open" disabled={saving}
                            aria-expanded={mediaPickerIndex===index} aria-controls="cms-published-media"
                            onclick={()=>mediaPickerIndex=mediaPickerIndex===index?null:index}>
                            {mediaPickerIndex===index?'Κλείσιμο βιβλιοθήκης':'Επιλογή από δημοσιευμένες εικόνες'}
                          </button>
                        {/if}
                        {/if}
                      </div>
                    {/each}
                  </div>
                  {/if}
                  {#if mediaPickerIndex!==null && organization && canWrite && !isHero && mayEditImage(mediaPickerIndex) &&
                    draft.blocks[mediaPickerIndex]?.type==='image'}
                    <section class="cms-media-chooser" id="cms-published-media" aria-label="Επιλογή δημοσιευμένης εικόνας">
                      <h3>Επιλογή δημόσιας εικόνας · {organization==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</h3>
                      <p class="admin-muted">Χρησιμοποιούνται μόνο εικόνες που ήδη εμφανίζονται δημόσια στον ίδιο οργανισμό. Τοποθετούνται στο ιδιωτικό πρόχειρο.</p>
                      <PublishedMediaBrowser {organization} onPick={usePublishedImage} embedded />
                    </section>
                  {/if}
                  {#if canWrite && !isLockedRegion}<div class="cms-add-block" aria-label="Προσθήκη block">
                    <button type="button" onclick={()=>addBlock('heading')} disabled={saving || draft.blocks.length>=maxBlocks}>+ Τίτλος</button>
                    <button type="button" onclick={()=>addBlock('paragraph')} disabled={saving || draft.blocks.length>=maxBlocks}>+ Κείμενο</button>
                    <button type="button" onclick={()=>addBlock('image')} disabled={saving || draft.blocks.length>=maxBlocks}>+ Εικόνα</button>
                    <button type="button" onclick={()=>addBlock('button')} disabled={saving || draft.blocks.length>=maxBlocks}>+ Κουμπί</button>
                  </div>{/if}
                </form>
              </section>
              </div>
            {:else}
              <section class="admin-panel cms-start">
                <h2>Επιλέξτε σελίδα</h2>
                <p>Ανοίξτε μια αποθηκευμένη σελίδα ή μια δυναμική ενότητα από τη βιβλιοθήκη.</p>
                {#if canWrite}<button type="button" class="admin-primary" onclick={newPage}>Δημιουργία σελίδας</button>{/if}
              </section>
            {/if}
            {#if problem && !editing}<p class="cms-error" role="alert">{problem}</p>{/if}
          </div>
        </div>
      {:else}
        <section class="admin-panel"><p>Δεν έχετε οργανισμό ή δικαίωμα πρόσβασης στις σελίδες.</p></section>
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
.cms { min-width:0;color:var(--admin-text);container:cms-workspace / inline-size; }
.cms-scope label { display:grid;gap:4px;min-width:min(100%,13rem);font-size:.77rem; }
.cms-scope select { min-width:12rem; }
.cms-library-toggle { display:none; }
.cms-grid { display:grid;grid-template-columns:minmax(0,195px) minmax(0,1fr);align-items:start;gap:10px; }
.cms-library,.cms-stage,.cms-editor,.cms-publication-bar {
  min-width:0;border:1px solid var(--admin-line);border-radius:var(--admin-radius);background:var(--admin-surface);
}
.cms-library { position:sticky;inset-block-start:calc(var(--admin-header-height) + 9px);max-height:calc(100dvh - var(--admin-header-height) - 18px);overflow:auto;scrollbar-width:thin;padding:0 8px 9px; }
.cms-library-heading,.cms-block-heading {
  display:flex;justify-content:space-between;align-items:center;gap:8px;
}
.cms-library-heading h2,.cms-block-heading h3 { margin:0; }
.cms-library-heading { margin-inline:-8px;padding:7px 9px;background:var(--admin-soft); }
.cms-library-heading button { padding:5px 8px;font-size:.81rem; }
.cms-library-group { margin-block-start:3px;border-block-start:1px solid var(--admin-line); }
.cms-library-group summary,.cms-page-settings summary,.cms-seo summary { min-height:44px;padding:10px 0;cursor:pointer;font-weight:700; }
.cms-library-group summary::marker,.cms-page-settings summary::marker,.cms-seo summary::marker { color:var(--admin-accent); }
.cms-library-actions,.cms-canonical-routes,.cms-page-list { display:grid;gap:1px;margin-block-end:6px; }
.cms-library-actions p,.cms-library-group p { font-size:.78rem;margin:5px 0; }
.cms-library-actions button,.cms-page-list button,.cms-canonical-link {
  min-height:44px;min-width:0;width:100%;padding:8px;
  border:1px solid transparent;border-radius:var(--admin-radius);background:var(--admin-rail);
  color:var(--admin-text);text-align:start;font-size:.81rem;overflow-wrap:anywhere;
}
.cms-canonical-link,.cms-page-list button { display:grid;gap:2px;text-decoration:none; }
.cms-canonical-link small,.cms-page-list small { color:var(--admin-muted); }
.cms-page-list button.cms-selected { box-shadow:inset 3px 0 var(--admin-gold);background:var(--admin-tint); }
.cms-page-search { display:grid;margin-block:0 9px;gap:5px;font-size:.875rem; }
.cms-page-search :is(input,select) { min-height:44px;font-weight:400; }
.cms-library-group .cms-page-count { color:var(--admin-accent);margin:10px 0;font-size:.875rem; }
.cms-library .cms-page-list { gap:5px; }
.cms-page-list button:hover { border-color:var(--admin-accent-border); }
.cms-page-list button strong { font-size:.95rem; }
.cms-page-list button small { font-size:.8rem; }
.cms-reload { width:100%;font-size:.8rem; }
.cms-workspace { min-width:0; }
.cms-publication-bar {
  position:sticky;inset-block-start:calc(var(--admin-header-height) + 6px);z-index:20;
  display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:8px 14px;
  margin-block-end:10px;padding:9px 11px;border-block-start:2px solid var(--admin-gold);
  background:var(--admin-soft);box-shadow:0 4px 12px #0006;
}
.cms-draft-meta { display:grid;gap:3px;min-width:0;overflow-wrap:anywhere; }
.cms-draft-meta span { color:var(--admin-gold);font-size:.76rem; }
.cms-draft-meta strong { font-size:1rem; }
.cms-action-row,.cms-add-block { display:flex;align-items:center;flex-wrap:wrap;gap:6px; }
.cms-action-row > :is(a,button) { font-size:.82rem; }
.cms-action-hint { flex-basis:100%;margin:0;font-size:.78rem; }
.cms-success,.cms-error { flex-basis:100%;margin:0;padding:7px 10px;border-radius:5px;font-size:.88rem; }
.cms-success { background:var(--admin-success-fill);color:var(--admin-success-ink); }
.cms-error { background:var(--admin-error-fill);color:var(--admin-error-ink); }
.cms-editing-layout { display:grid;grid-template-columns:minmax(0,1fr) minmax(0,285px);align-items:start;gap:10px; }
.cms-editing-layout.cms-design-layout { grid-template-columns:minmax(0,1fr); }
.cms-stage-toolbar {
  display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;
  padding:8px;border-block-end:1px solid var(--admin-line);background:var(--admin-soft);
}
.cms-view-switch { display:flex;flex-wrap:wrap;border:1px solid var(--admin-line);border-radius:var(--admin-radius);background:var(--admin-canvas); }
.cms-view-switch button {
  min-height:44px;padding:5px 9px;border:1px solid transparent;border-radius:var(--admin-radius);
  background:transparent;color:var(--admin-muted);font-size:.79rem;
}
.cms-view-switch button:disabled { opacity:.5; cursor:default; }
.cms-view-switch button[aria-pressed='true'] { background:var(--admin-tint);color:var(--admin-gold);box-shadow:inset 0 -2px var(--admin-gold); }
.cms-inspector-link { display:none; }
.cms-stage-scroll {
  min-height:435px;padding:clamp(10px,1.3vw,18px);
  overflow:auto;
  background:radial-gradient(circle,#414141 1px,transparent 1px) var(--admin-rail) 0 0 / 11px 11px;
}
.cms-stage-preview { background:var(--admin-rail); }
.cms-artboard {
  container: cms-preview / inline-size;
  min-width:768px;width:768px;max-width:none;margin-inline:auto;padding-block:15px;
  border:1px solid var(--lf-color-border,var(--admin-line));border-radius:var(--admin-radius);
  background:var(--lf-color-bg,var(--admin-ink));color:var(--lf-color-text,var(--admin-text));
  box-shadow:0 8px 22px #0006;overflow-wrap:anywhere;
}
.cms-artboard.cms-phone { min-width:0;width:min(390px,100%);max-width:100%; }
/* Let the iframe evaluate real viewport breakpoints even inside a narrow
   editor pane. The existing stage handles horizontal scrolling. */
.cms-stage-preview .cms-artboard {
  box-sizing:content-box;min-width:0;max-width:none;width:1280px;
}
.cms-stage-preview .cms-artboard[data-viewport='tablet'] { width:768px; }
.cms-stage-preview .cms-artboard[data-viewport='mobile'] { width:390px; }
.cms-preview-heading { padding:8px clamp(12px,2.5vw,25px) 14px;margin:0; }
.cms-preview-heading h2 {
  margin:7px 0;font:var(--lf-h1-weight,850) var(--lf-h1-desktop,clamp(1.7rem,3.3vw,2.8rem))/var(--lf-h1-line,1.08) var(--lf-h1-family,'Fira Sans',sans-serif);
}
.cms-preview-heading p { margin:0; }
.cms-preview-status {
  display:inline-flex;padding:4px 7px;border-radius:4px;font-size:.73rem;font-weight:750;
  background:var(--admin-tint);color:var(--admin-gold);
}
.cms-rendered-page { padding-block:4px; }
.cms-rendered-page :global(.website-cta) {
  padding:8px 15px;border-radius:var(--lf-layout-button-radius,6px);font-weight:750;text-decoration:none;
  background:var(--lf-color-accent,var(--admin-gold));color:var(--lf-color-on-accent,var(--admin-ink));
}
@container cms-preview (width < 560px) {
  .cms-preview-heading h2 { font-size:var(--lf-h1-mobile,1.85rem); }
  .cms-rendered-page :global(.website-blocks) { grid-template-columns:minmax(0,1fr); }
  .cms-rendered-page :global(.website-block-wrap) { grid-column:span 1; }
  .cms-rendered-page :global(.website-blocks h2) { font-size:var(--lf-h2-mobile,1.65rem); }
  .cms-rendered-page :global(.website-blocks h3) { font-size:var(--lf-h3-mobile,1.4rem); }
  .cms-rendered-page :global(.website-blocks h4) { font-size:var(--lf-h4-mobile,1.25rem); }
  .cms-rendered-page :global(.website-blocks h5) { font-size:var(--lf-h5-mobile,1.12rem); }
  .cms-rendered-page :global(.website-blocks h6) { font-size:var(--lf-h6-mobile,1rem); }
}
.cms-editor,.cms-start { padding:13px; }
.cms-editor-heading { margin:-13px -13px 10px;padding:11px 12px;border-block-end:1px solid var(--admin-line);background:var(--admin-soft); }
.cms-editor-heading h2 { margin:0; }
.cms-editor form { display:grid;gap:12px;margin:0; }
.cms-page-settings { border-block-end:1px solid var(--admin-line); }
.cms-page-settings-fields,.cms-field-grid { display:grid;gap:10px;min-width:0; }
.cms-page-settings-fields { padding-block-end:11px; }
.cms-design-layout .cms-field-grid { grid-template-columns:repeat(auto-fit,minmax(min(100%,15rem),1fr)); }
.cms-editor :is(label,.cms-layout-fieldset) { display:grid;gap:5px;font-size:.81rem;margin:0;min-width:0; }
.cms-editor fieldset,.cms-seo { border:1px solid var(--admin-line);border-radius:5px;padding:8px;min-width:0; }
.cms-editor legend { color:var(--admin-muted);padding-inline:3px; }
.cms-editor :is(textarea,input:not([type=checkbox]),select) { background:var(--admin-rail); }
.cms-editor :is(fieldset,details) p { font-size:.81rem;margin:0; }
.cms-seo label { margin-block-end:6px; }
.cms-block-heading > span,.cms-block-status { font-size:.79rem; }
.cms-block-heading > span { margin-inline-start:auto; }
.cms-block-status { margin:0; }
.cms-block-status { color:var(--admin-accent); }
.cms-block-status:empty { display:none; }
.cms-block-list { display:grid;gap:7px; }
.cms-block { min-width:0;display:grid;gap:8px;padding:7px;border:1px solid var(--admin-line);border-radius:6px;background:var(--admin-soft); }
.cms-block-selected { border-color:var(--admin-accent-border); }
.cms-block.cms-dragging { opacity:.58; }
.cms-block.cms-drop-target { border-style:dashed;border-color:var(--admin-gold);background:var(--admin-tint); }
.cms-block-tools { display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:4px; }
.cms-block-tools :global([data-record-actions]) { margin-inline-start:auto; }
.cms-block-tools .cms-block-select,.cms-drag-handle,.cms-add-block button {
  min-height:44px;min-width:30px;padding:5px 8px;font-size:.79rem;
  background:var(--admin-rail);border-color:var(--admin-line);color:var(--admin-text);
}
.cms-block-tools .cms-block-select[aria-pressed='true'] { background:var(--admin-tint);color:var(--admin-gold);border-color:var(--admin-accent-border); }
.cms-drag-handle { cursor:grab;min-width:44px; }
.cms-drag-handle:active { cursor:grabbing; }
.cms-media-chooser { display:grid;gap:8px;padding:8px;border:1px solid var(--admin-line);border-radius:6px; }
.cms-media-chooser h3,.cms-media-chooser p { margin:0; }
.cms-media-open { justify-self:start;font-size:.8rem; }
.cms-start { min-height:260px;display:grid;align-content:center;justify-items:center;gap:10px;text-align:center;border-style:dashed; }
.cms-start :is(h2,p) { margin:0; }
.cms :is(button,a,input,textarea,select,summary):focus-visible { outline:2px solid var(--admin-gold);outline-offset:2px; }
@container cms-workspace (width < 1050px) {
  .cms-editing-layout { grid-template-columns:minmax(0,1fr) minmax(0,270px); }
  .cms-grid { grid-template-columns:minmax(0,182px) minmax(0,1fr); }
}
@container cms-workspace (width < 855px) {
  .cms-editing-layout { grid-template-columns:minmax(0,1fr); }
  .cms-inspector-link { display:inline-flex;align-items:center;min-height:44px;font-size:.8rem; }
  .cms-editor form { scroll-margin-block-start:calc(var(--admin-header-height) + 130px) !important; }
}
@container cms-workspace (width < 625px) {
  .cms-grid { grid-template-columns:minmax(0,1fr); }
  .cms-library-toggle { display:flex;align-items:center;justify-content:space-between;margin-block-end:10px;width:100%; }
  .cms-library-toggle span { color:var(--admin-gold);font-size:1.2rem; }
  .cms-library { position:static;max-height:min(65dvh,520px); }
  .cms-library[data-open='false'] { display:none; }
  .cms-publication-bar { position:static; }
  .cms-editor form { scroll-margin-block-start:calc(var(--admin-header-height) + 15px) !important; }
  .cms-stage-scroll { min-height:260px; }
  .cms-header h1 { width:100%; }
}
</style>
