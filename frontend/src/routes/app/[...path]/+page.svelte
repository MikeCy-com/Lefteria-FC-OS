<script lang="ts">
  import { getContext, tick } from 'svelte';
  import { MediaQuery } from 'svelte/reactivity';
  import { afterNavigate, beforeNavigate, goto } from '$app/navigation';
  import { page } from '$app/state';
  import { browser } from '$app/env';
  import { mobileTabIcon } from '../../../lib/mobile/components/mobile-tab-icon.ts';
  import MobileShell from '../../../lib/mobile/components/MobileShell.svelte';
  import MobileIcon from '../../../lib/mobile/components/MobileIcon.svelte';
  import MobileGuestHome from '../../../lib/mobile/components/MobileGuestHome.svelte';
  import MobilePublicContent from '../../../lib/mobile/components/MobilePublicContent.svelte';
  import { fixtureSegment, validRosterSlug } from '../../../lib/public/public-urls.ts';
  import type {MobilePublicView} from '../../../lib/server/mobile-public-content';
  import { guestRequestedTab, isGuestPublicTab, guestLoginHref, readFanMemberChannel } from '../../../lib/mobile/guest-navigation.ts';
  import {brandOwnerForRole,readPublicBrand,type ClubBrand} from '../../../lib/mobile/club-branding.ts';
  import {readingInterrupted,watchActiveView} from '../../../lib/active-view';
  import {readClubHome,type ClubHomePreview} from '../../../lib/mobile/club-home.ts';
  import AppInstallButton from '../../../lib/public/AppInstallButton.svelte';
  import MobileProfile from '../../../lib/mobile/components/MobileProfile.svelte';
  import MobileMatchdayAwards from '../../../lib/mobile/components/MobileMatchdayAwards.svelte';
  import MobileAchievementCelebration from '../../../lib/mobile/components/MobileAchievementCelebration.svelte';
  import type {AchievementCode,PlayerVerifiedMatchStatistics} from '../../../lib/mobile/matchday.ts';
  import MobileRecipientInvitations from '../../../lib/mobile/components/MobileRecipientInvitations.svelte';
  import MobileCalendar from '../../../lib/mobile/components/MobileCalendar.svelte';
  import { clubToday, isCalendarDate, isCalendarMonth } from '../../../lib/mobile/calendar.ts';
  import MobileGroupChat from '../../../lib/mobile/components/MobileGroupChat.svelte';
  import MobilePrivateChat from '../../../lib/mobile/components/MobilePrivateChat.svelte';
  import MobileAppAnnouncements from '../../../lib/mobile/components/MobileAppAnnouncements.svelte';
  import MobileAnnouncementArchive from '../../../lib/mobile/components/MobileAnnouncementArchive.svelte';
  import { announcementArchiveHref, announcementOffset } from '../../../lib/mobile/app-announcements.ts';
  import MobileAppNotificationInbox from '../../../lib/mobile/components/MobileAppNotificationInbox.svelte';
  import MobileMemberActions from '../../../lib/mobile/components/MobileMemberActions.svelte';
  import MobileInvitationActions from '../../../lib/mobile/components/MobileInvitationActions.svelte';
  import MobileNotificationActivity from '../../../lib/mobile/components/MobileNotificationActivity.svelte';
  import {activityDestination,validActivityFilter,validActivityPage,type ActivityFilter,type NotificationActivity} from '../../../lib/mobile/notification-activity.ts';
  import MobileGroupUnreadActions from '../../../lib/mobile/components/MobileGroupUnreadActions.svelte';
  import {canOpenPrivateChat,privateChatMode} from '../../../lib/mobile/invitation-actions.ts';
  import { matchArchiveReturn, publicCardReturn } from '../../../lib/mobile/public-card-return.ts';
  import {validAppNotification,type AppNotification} from '../../../lib/mobile/notification-inbox.ts';
  import {createNotificationBadgeRefresher} from '../../../lib/mobile/notification-badge.ts';
  import MobileFamily from '../../../lib/mobile/components/MobileFamily.svelte';
  import MobileGuardianEducationalSharing from '../../../lib/mobile/components/MobileGuardianEducationalSharing.svelte';
  import MobileAthleticGoals from '../../../lib/mobile/components/MobileAthleticGoals.svelte';
  import MobileParentChildProfile from '../../../lib/mobile/components/MobileParentChildProfile.svelte';
  import { childProfileHref } from '../../../lib/mobile/parent-child-progress.ts';
  import MobilePlayerTeam from '../../../lib/mobile/components/MobilePlayerTeam.svelte';
  import {playerActivityReturnHref} from '../../../lib/mobile/player-team.ts';
  import type {GroupChatChannel} from '../../../lib/mobile/group-chat.ts';
  import { parentActivityReturnHref,parentTeamHref,teamKind } from '../../../lib/mobile/parent-team.ts';
  import MobileParentHome from '../../../lib/mobile/components/MobileParentHome.svelte';
  import MobileCoachReports from '../../../lib/mobile/components/MobileCoachReports.svelte';
  import MobileManagementTeams from '../../../lib/mobile/components/MobileManagementTeams.svelte';
  import MobileRoleHome from '../../../lib/mobile/components/MobileRoleHome.svelte';
  import MobileTrainingFees from '../../../lib/mobile/components/MobileTrainingFees.svelte';
  import MobileFanPayablHub from '../../../lib/mobile/components/MobileFanPayablHub.svelte';
  import MobilePotmBallot from '../../../lib/mobile/components/MobilePotmBallot.svelte';
  import MobilePolls from '../../../lib/mobile/components/MobilePolls.svelte';
  import MobilePersonalLearningJourney from '../../../lib/mobile/components/MobilePersonalLearningJourney.svelte';
  import MobilePlayerWeeklyQuiz from '../../../lib/mobile/components/MobilePlayerWeeklyQuiz.svelte';
  import MobileTrainingHub from '../../../lib/mobile/components/MobileTrainingHub.svelte';
  import MobileAcademyAgePathwayGate from '../../../lib/mobile/components/MobileAcademyAgePathwayGate.svelte';
  import MobilePlayerClassrooms from '../../../lib/mobile/components/MobilePlayerClassrooms.svelte';
  import MobilePlayerCoachFeedback from '../../../lib/mobile/components/MobilePlayerCoachFeedback.svelte';
  import MobileCoachFeedbackComposer from '../../../lib/mobile/components/MobileCoachFeedbackComposer.svelte';
  import { fanPublicationBackHref } from '../../../lib/mobile/fan-club-publications.ts';
  import MobileMatchSavedPrediction from '../../../lib/mobile/components/MobileMatchSavedPrediction.svelte';
  import MobileFanMatchBallot from '../../../lib/mobile/components/MobileFanMatchBallot.svelte';
  import MobileFanReels from '../../../lib/mobile/components/MobileFanReels.svelte';
  import MobileFanPredictions from '../../../lib/mobile/components/MobileFanPredictions.svelte';
  import MobileFanNetwork from '../../../lib/mobile/components/MobileFanNetwork.svelte';
  import MobileFanPostTimeline from '../../../lib/mobile/components/MobileFanPostTimeline.svelte';
  import MobileFanCommunityProfile from '../../../lib/mobile/components/MobileFanCommunityProfile.svelte';
  import {threadHref} from '../../../lib/mobile/fan-stories.ts';
  import {sharedPostHref} from '../../../lib/mobile/fan-social-text.ts';
  import {fanSocialId} from '../../../lib/mobile/fan-social.ts';
  import FootVersWorld from '../../../lib/mobile/footvers/FootVersWorld.svelte';
  import MobileFanSocial from '../../../lib/mobile/components/MobileFanSocial.svelte';
  import MobileCoachFeedbackTargets from '../../../lib/mobile/components/MobileCoachFeedbackTargets.svelte';
  import {rosterFeedbackHref} from '../../../lib/mobile/coach-feedback-composer.ts';
  import {BOTH_ORGANIZATIONS,combinedManagement,managementReady,managementPollOwners} from '../../../lib/mobile/management-scope.ts';
  import GuidedSetup from '../../../lib/onboarding/GuidedSetup.svelte';
  import {mobileGuide} from '../../../lib/onboarding/guides.ts';
  import { MOBILE_AUTH_CONTEXT, type MobileAuthController } from '../../../lib/mobile/controller.ts';
  import { ROLE_NAMES, TAB_NAMES, tabNameFor, allowedTabs, primaryTabs, isMobileRole, tabFromLocation, calendarDeepLinkFromLocation, fanPublicDestination, rosterReturnHref, publicAppHref, isPublicAppTab, type MobileRole, type MobileTab } from '../../../lib/mobile/navigation.ts';
  import { mobileSectionGroups, filterSectionGroups, sectionLabelFor, sectionDescriptionFor, sectionDestinationCount } from '../../../lib/mobile/section-directory.ts';

  import { footVersTab, playerEntry, socialHref, type FootVersClient } from '../../../lib/mobile/footvers/client';
  let {data}: {data:{publicView:MobilePublicView;academyAgePathwayEnabled?:boolean;isFootVers:boolean;
    footVersClient:FootVersClient|null}}=$props();
  const footVers = $derived(data.isFootVers);
  const playerFootVers = $derived(!footVers && data.footVersClient ? playerEntry(data.footVersClient) : undefined);
  // Keep old OS content links working during cutover. A registered app receives
  // only a fixed navigation target or a validated public share reference.
  const fanApp = $derived(!footVers && data.footVersClient ? new URL('/app',data.footVersClient.redirect_uri).href : null);
  const launch = $derived.by(()=>{
    if (!fanApp) return null;
    const params=page.url.searchParams, channel=params.get('channel'), view=params.get('view');
    if (params.has('publication')) return null;
    const shared=params.get('shared');
    if (channel==='community' && fanSocialId(shared)) return new URL(sharedPostHref(shared),fanApp).href;
    if ([...params.keys()].some(key=>!['tab','channel','view'].includes(key))) return null;
    if (channel==='members') return new URL(socialHref('friends'),fanApp).href;
    if (channel && channel!=='community') return null;
    if (view==='friends' || view==='activity' || view==='discover') return new URL(socialHref(view),fanApp).href;
    return view ? null : fanApp;
  });
  const controller = getContext<MobileAuthController>(MOBILE_AUTH_CONTEXT);
  const desktopNavigation = new MediaQuery('(min-width: 1024px)');
  let composing = $state(false);
  let homeStatistics = $state<{identityId:string;rows:PlayerVerifiedMatchStatistics[]}|null>(null);
  let accountProfile=$state<{openAvatar:()=>void}>();
  const user = $derived($controller.user);
  const role = $derived(user && isMobileRole(user.role) ? user.role : null);
  const guestTab = $derived(guestRequestedTab(page.url));
  const requestedTab = $derived(role ? tabFromLocation(page.url, role) : guestTab);
  $effect(()=>{
    if (footVers && !footVersTab(requestedTab))
      void goto(requestedTab==='notifications' ? (role ? socialHref('activity') : '/app/login?fv_view=activity') : '/app',{replace:true});
  });
  const guestMemberChannel = $derived(guestTab === 'home' ? readFanMemberChannel(page.url.searchParams.get('channel')) : null);
  const activeTab = $derived(footVers && !footVersTab(requestedTab) ? 'home' : requestedTab);
  const academyAgePathway=$derived(data.academyAgePathwayEnabled===true);
  const hubOwners=$derived(page.url.searchParams.getAll('organization_id'));
  const clubLegacyPathway=$derived(hubOwners.length===1&&hubOwners[0]==='lefteria_fc');
  const academyLegacyPathway=$derived(hubOwners.length===0||(hubOwners.length===1&&hubOwners[0]==='lefteria_fc_academy'));
  function academyPathwayScope(surface:'home'|'traininghub'|'hub'){
    return academyAgePathway&&role==='player'&&user?.current_role_available===true&&!composing&&activeTab===surface&&
      (surface!=='hub'||academyLegacyPathway);
  }
  const calendarDetail = $derived(calendarDeepLinkFromLocation(page.url));
  const memberCalendarDetail = $derived(!!role && role!=='fan' && !!calendarDetail && (activeTab==='calendar' || activeTab==='matches'));
  const trainingCalendar = $derived(activeTab === 'calendar' && page.url.searchParams.get('kind') === 'training');
  const calendarDate = $derived.by(() => {
    const date = page.url.searchParams.get('date');
    return isCalendarDate(date) && isCalendarMonth(date.slice(0,7)) ? date : null;
  });
  const calendarTeamReturn = $derived(role==='parent' && calendarDetail && calendarDetail.kind!=='event'
    ? parentActivityReturnHref(page.url.searchParams) : role==='player'&&calendarDetail&&calendarDetail.kind!=='event'
      ? playerActivityReturnHref(page.url.searchParams) : null);
  const calendarReturnHref = $derived.by(() => {
    if (calendarTeamReturn) return calendarTeamReturn;
    const query = new URLSearchParams({tab:calendarDetail?.kind === 'match' && !calendarDate ? 'matches' : 'calendar'});
    const playerId = role === 'parent' ? page.url.searchParams.get('player_id') : null;
    if (playerId && /^[A-Za-z0-9_-]{1,128}$/.test(playerId)) query.set('player_id',playerId);
    if (calendarDetail?.kind === 'training' && trainingCalendar) query.set('kind', 'training');
    if (calendarDate) query.set('date', calendarDate);
    return '/app?'+query.toString();
  });
  function replaceCalendarParameter(key: 'date'|'player_id', value: string) {
    const url = new URL(page.url.href);
    url.searchParams.set(key,value);
    const scope=(page.state as MobileHistoryState).mobileBackScope;
    const hasOrigin=!!scope && scope===backScope;
    return goto(url,{replace:true,reset:false,state:hasOrigin ? {mobileBackScope:scope,fromNotifications:(page.state as MobileHistoryState).fromNotifications} : {},persistState:hasOrigin});
  }
  async function selectCalendarChild(playerId: string) {
    if(role!=='parent' || !$controller.calendar?.players.some(player=>player.id===playerId)) return;
    await replaceCalendarParameter('player_id',playerId);
  }
  let directoryQuery = $state('');
  let directorySearch = $state<HTMLInputElement>();
  const directory = $derived.by(()=>{
    const groups = role ? mobileSectionGroups(role) : [];
    return footVers ? groups.map(group=>({...group,tabs:group.tabs.filter(footVersTab)}))
      .filter(group=>group.tabs.length || group.communityMessages) : groups;
  });
  const filteredDirectory = $derived(filterSectionGroups(directory, directoryQuery, role ?? undefined));
  const directoryCount = $derived(sectionDestinationCount(filteredDirectory));
  const directoryScope = $derived(JSON.stringify([user?.id, role, $controller.organization?.organization_id]));
  $effect(() => { void directoryScope; directoryQuery = ''; });
  $effect(() => { if (activeTab !== 'more') directoryQuery = ''; });
  async function clearDirectorySearch() {
    directoryQuery = '';
    await tick();
    directorySearch?.focus();
  }
  type ChatMode = 'groups' | 'private';
  type MobileHistoryState = { mobileBackScope?: string; chatDirectory?: ChatMode; fromNotifications?: boolean };
  const backScope = $derived(user?.current_role_available && role
    ? JSON.stringify([user.id, role, role === 'management' ? $controller.organization?.organization_id : null])
    : undefined);
  const familySettings = $derived(role==='parent' && activeTab==='children' && page.url.searchParams.get('tab')==='family');
  const parentChildId = $derived(role === 'parent' && activeTab === 'children' && !familySettings ? page.url.searchParams.get('player_id') : null);
  const childProgress = $derived(!!parentChildId && page.url.searchParams.get('view') === 'progress');
  const parentTeamView=$derived(!!parentChildId && page.url.searchParams.get('view')==='team' ? {
    kind:page.url.searchParams.get('kind'),teamId:page.url.searchParams.get('team_id'),memberId:page.url.searchParams.get('member_id')
  } : null);
  const parentTeamBack=$derived(parentTeamView && parentChildId && parentTeamView.memberId!==null &&
    teamKind(parentTeamView.kind) && parentTeamView.teamId ? parentTeamHref(parentChildId,parentTeamView.kind,parentTeamView.teamId) : '/app');
  const coachSquad = $derived(role==='coach' && activeTab==='squad');
  const coachRoster = $derived(coachSquad && page.url.searchParams.get('view')==='roster');
  const coachFeedback = $derived(coachSquad && !coachRoster);
  const feedbackFromRoster = $derived(coachFeedback && page.url.searchParams.get('from')==='roster');
  const rosterRecipient = $derived(feedbackFromRoster ? page.url.searchParams.get('recipient') : null);
  const rosterBack=$derived(role==='fan'&&activeTab==='team'?rosterReturnHref(page.url.searchParams):null);
  const communityBack=$derived(role==='fan'&&activeTab==='home'&&page.url.searchParams.get('channel')==='community'&&
    (page.url.searchParams.has('author')||page.url.searchParams.has('official')||page.url.searchParams.has('post')||
    page.url.searchParams.has('shared')||['mine','friends','discover','connections','tag','saved','reposts','mentions','activity','topics','day','mail'].includes(page.url.searchParams.get('view')??''))?
    (page.url.searchParams.get('view')==='mail'&&fanSocialId(page.url.searchParams.get('member'))?
      threadHref(page.url.searchParams.get('member')!):
      page.url.searchParams.get('view')==='activity'&&page.url.searchParams.has('post')?'/app?tab=home&channel=community&view=activity':
      page.url.searchParams.get('view')==='mine'&&!page.url.searchParams.has('write')?'/app?tab=profile':'/app'):null);
  const locationTitle = $derived(rosterBack ? 'Προφίλ παίκτη' : familySettings ? 'Οικογένεια' : parentTeamView ? (parentTeamView.memberId!==null?'Προφίλ παίκτη':'Ομάδα') : parentChildId ? (childProgress ? 'Προπονητική πρόοδος' : 'Προφίλ παίκτη') : coachRoster ? 'Ρόστερ' : coachFeedback ? 'Ιδιωτική ανατροφοδότηση' : undefined);
  const scopedChildCalendar = $derived(role==='parent' && activeTab==='calendar' && !calendarDetail &&
    $controller.calendar?.identity_id===user?.id && $controller.calendar?.role==='parent' &&
    !!$controller.calendar.selected_player_id && $controller.calendar.selected_player_id===page.url.searchParams.get('player_id'));
  const inChatRecord=$derived(activeTab === 'chat' && hasChatRecord(page.url.searchParams));
  const announcementSection=$derived(activeTab==='announcements' && !!role && role!=='fan' &&
    (page.url.searchParams.has('group')||page.url.searchParams.has('notice')||page.url.searchParams.get('view')==='groups'));
  const announcementBack=$derived(announcementSection?announcementArchiveHref(announcementOffset(page.url.searchParams.get('archive_offset'),20)):null);
  const academyBack=$derived(role==='fan' && activeTab==='contact' && (data.publicView.kind==='contact'
    ? !!data.publicView.group : data.publicView.kind==='unavailable' && data.publicView.academyReturn)
    ? publicAppHref('academy') : null);
  const shopBack=$derived(role==='fan' && activeTab==='contact'
    ? data.publicView.kind==='contact' ? data.publicView.enquiry?.backHref
      : data.publicView.kind==='unavailable' ? data.publicView.shopReturn : undefined
    : undefined);
  const fanPublicationBack = $derived(role==='fan' && activeTab==='home' ? fanPublicationBackHref(page.url.searchParams) : null);
  const fromNotifications=$derived(!!backScope && (page.state as MobileHistoryState).mobileBackScope===backScope &&
    (page.state as MobileHistoryState).fromNotifications===true);
  const hasBack = $derived(!!backScope && !!role && (fromNotifications || announcementSection || memberCalendarDetail || scopedChildCalendar || familySettings || coachSquad || inChatRecord || !!fanPublicationBack || !!communityBack || !primaryTabs(role).includes(activeTab)));
  const chatMode=$derived(privateChatMode(role,page.url.searchParams.get('chat_mode')));
  const groupChannel=$derived((page.url.searchParams.get('channel')??(role==='player'&&!page.url.searchParams.has('group')&&!page.url.searchParams.has('organization_id')?'players':'shared')) as GroupChatChannel);
  function hasChatRecord(params: Pick<URLSearchParams,'get'|'has'>) {
    return params.has('group') || params.has('organization_id') || params.has('conversation') || params.get('compose') === 'invite';
  }
  const cardReturn=publicCardReturn();
  const readingScope=$derived(backScope??($controller.status==='anonymous'?'guest':''));
  const matchReturn=$derived(role==='fan' || $controller.status==='anonymous'
    ? cardReturn.matchList(new URL(page.url.href),readingScope) ?? matchArchiveReturn(new URL(page.url.href)) : null);
  $effect(()=>{
    void readingScope;
    return ()=>cardReturn.clear();
  });
  beforeNavigate(({from,to})=>{
    if(from && to && readingScope)cardReturn.leave(from.url,to.url,readingScope);
    else cardReturn.clear();
  });
  afterNavigate(({from,to})=>{
    if(from && to && readingScope)cardReturn.arrive(from.url,to.url,readingScope);
    if(from && to && activeTab==='notifications' && role && tabFromLocation(from.url,role)!=='notifications'){
      const announcementList=notificationReturn.resume?.position.list==='inbox';
      const target=document.getElementById(announcementList?'app-notifications-title':'activity-title');
      target?.focus({preventScroll:true});
      if(announcementList)target?.scrollIntoView({block:'nearest',behavior:'instant'});
    }
    if(!from || !to || !role || activeTab !== 'chat' || inChatRecord) return;
    if(tabFromLocation(from.url,role) === 'chat' && hasChatRecord(from.url.searchParams)) {
      document.querySelector<HTMLElement>('[data-chat-list-heading]')?.focus({preventScroll:true});
    }
  });
  const publicDestination = $derived(fanPublicDestination(activeTab, role));
  const memberPublicMatch = $derived.by(() => {
    const { pathname, searchParams } = page.url;
    const view = data.publicView;
    const slug = searchParams.get('match');
    if (!role || role === 'fan' || pathname !== '/app' || searchParams.size !== 2 ||
        searchParams.get('tab') !== 'matches' || !validRosterSlug(slug) ||
        view.kind !== 'football' || view.matchSelector !== slug) return null;
    return !view.selectedMatch || fixtureSegment(view.selectedMatch) === slug ? slug : null;
  });
  const brandOwner=$derived($controller.status==='anonymous' ? 'lefteria_fc' : brandOwnerForRole(role,
    $controller.organization?.organization_id??null));
  const brandActor=$derived($controller.status==='anonymous' ? 'guest' : user?.id);
  const canShowClubHome=$derived($controller.status==='anonymous'||role==='fan');
  let publicClubBrand=$state<ClubBrand|null>(null);
  let clubHome=$state<ClubHomePreview|null>(null);
  let clubHomeLoading=$state(false);
  $effect(()=>{
    const owner=brandOwner,actor=brandActor,includeClubHome=canShowClubHome;
    publicClubBrand=null;
    clubHome=null;
    clubHomeLoading=false;
    if(!browser||!owner||!actor)return;
    const session=new AbortController();
    const current=()=>!session.signal.aborted&&brandOwner===owner&&brandActor===actor&&canShowClubHome===includeClubHome;
    let loading=false;
    async function read(signal:AbortSignal){
      if(loading||!owner||!current())return;
      loading=true;
      try{
        // Public profile and released club cards only, with no account data.
        const response=await fetch('/api/public/site?organization_id='+encodeURIComponent(owner),{
          credentials:'omit',cache:'no-store',signal,headers:{Accept:'application/json'}
        });
        if(!response.ok)throw new Error('Public profile unavailable');
        const raw:unknown=await response.json();
        if(!signal.aborted&&current()){
          publicClubBrand=readPublicBrand(raw,owner);
          if(includeClubHome)clubHome=readClubHome(raw);
        }
      }catch{
        if(current()&&!signal.aborted){publicClubBrand=null;clubHome=null;}
      }finally{
        loading=false;
        if(current())clubHomeLoading=false;
      }
    }
    clubHomeLoading=includeClubHome;
    void read(session.signal);
    const stop=watchActiveView(async signal=>{
      if(activeTab==='home'&&!composing&&!readingInterrupted())await read(signal);
    },true);
    return()=>{session.abort();stop();};
  });
  const mobileClubName=$derived(publicClubBrand?.name ??
    (brandOwner==='lefteria_fc_academy'?'ΛΕΥΤΕΡΙΑ FC ACADEMY':'ΛΕΥΤΕΡΙΑ FC'));

  let notificationSnapshot=$state<{scope:string;count:number}|null>(null);
  const notificationScope=$derived(
    $controller.status==='authenticated'&&user?.current_role_available&&role&&role!=='fan'&&
    (role!=='management'||managementReady($controller.organization))
      ?JSON.stringify([user.id,role,role==='management'?$controller.organization?.organization_id:null])
      :null);
  const notificationCount=$derived(notificationSnapshot?.scope===notificationScope?notificationSnapshot?.count??0:0);
  type ListPosition = {list:'activity'; filter:ActivityFilter; offset:number} |
    {list:'inbox'; unreadOnly:boolean; offset:number};
  type NotificationReturn = {
    scope:string; privateAllowed:boolean; destination:'chat'|'announcements'; position:ListPosition; opened:boolean;
  };
  // One trip, scoped to this mounted session. Never copy a notification, group,
  // conversation ID or list position to the URL, history state or storage.
  const notificationReturn:{pending?:NotificationReturn;resume?:NotificationReturn}={};
  function validListOffset(offset:number){
    return Number.isSafeInteger(offset)&&offset>=0&&offset<=100000&&offset%30===0;
  }
  function sameReader(marker:NotificationReturn){
    return !!notificationScope && marker.scope===notificationScope && marker.privateAllowed===canOpenPrivateChat(role);
  }
  $effect(()=>{
    void notificationScope;
    void role;
    return ()=>{delete notificationReturn.pending;delete notificationReturn.resume;};
  });
  beforeNavigate(navigation=>{
    const marker=notificationReturn.pending;
    delete notificationReturn.resume;
    delete notificationReturn.pending;
    if(!marker||!sameReader(marker)||!role||!navigation.from||!navigation.to||navigation.willUnload)return;
    const source=tabFromLocation(navigation.from.url,role);
    const destination=tabFromLocation(navigation.to.url,role);
    if(!marker.opened && navigation.type==='goto' && source==='notifications' && destination===marker.destination){
      notificationReturn.pending={...marker,opened:true};
    }else if(marker.opened && fromNotifications && navigation.type==='popstate' && navigation.delta===-1 &&
      source===marker.destination && destination==='notifications'){
      notificationReturn.resume=marker;
    }
  });
  function previousActivity(){
    const marker=notificationReturn.resume;
    return marker && sameReader(marker) && marker.position.list==='activity'?marker.position:null;
  }
  function previousInbox(){
    const marker=notificationReturn.resume;
    return marker && sameReader(marker) && marker.position.list==='inbox'?marker.position:null;
  }

  let refreshNotificationBadge:()=>void=()=>{};
  $effect(()=>{
    const scope=notificationScope,tab=activeTab;
    void tab;
    notificationSnapshot=null;
    refreshNotificationBadge=()=>{};
    if(!browser||!scope)return;
    const badge=createNotificationBadgeRefresher(
      async()=>(await controller.getNotificationUnreadSummary()).unread_count,
      count=>{if(notificationScope===scope&&document.visibilityState==='visible')
        notificationSnapshot={scope,count};});
    const refresh=()=>{
      if(notificationScope===scope&&document.visibilityState==='visible')void badge.refresh();
    };
    function visibility(){
      if(document.visibilityState==='hidden')notificationSnapshot=null;
      else refresh();
    }
    refreshNotificationBadge=refresh;
    refresh();
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('focus',refresh);
    const timer=window.setInterval(refresh,60000);
    return()=>{
      badge.dispose();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('focus',refresh);
      window.clearInterval(timer);
    };
  });
  function acceptInboxCount(scope:string|null,_count:number){
    // An announcement-page response is only an invalidation, never the total.
    if(scope&&scope===notificationScope)refreshNotificationBadge();
  }
  async function navigateFromApp(href: string, chatDirectory?: ChatMode) {
    if (href === page.url.pathname + page.url.search) return;
    const state: MobileHistoryState = { mobileBackScope: backScope, chatDirectory,
      fromNotifications: activeTab==='notifications' && !!notificationScope && notificationScope===backScope };
    await goto(href, { reset: true, state, persistState: !!backScope });
  }
  async function goBack(fallback = '/app') {
    const state = page.state as MobileHistoryState;
    if (backScope && state.mobileBackScope === backScope) {
      window.history.back();
      return;
    }
    await goto(fallback, { replace: true });
  }
  function closeFanComposer() {
    const origin = page.url.searchParams.get('from');
    const tab = allowedTabs('fan').find(option => option === origin);
    return goBack(tab ? '/app?tab=' + tab : '/app?tab=home&channel=mine');
  }
  async function openActivity(item:NotificationActivity,filter:ActivityFilter,offset:number){
    if(!notificationScope || activeTab!=='notifications' || !role ||
      !validActivityFilter(filter) || !validListOffset(offset) ||
      !validActivityPage({items:[item],next_offset:null},filter,offset,canOpenPrivateChat(role),
        role==='management'?$controller.organization?.organization_id:null))return;
    notificationReturn.pending={scope:notificationScope,privateAllowed:canOpenPrivateChat(role),opened:false,
      destination:item.kind==='announcement'?'announcements':'chat',position:{list:'activity',filter,offset}};
    await navigateFromApp(activityDestination(item));
  }
  async function openNotification(notice:AppNotification,unreadOnly:boolean,offset:number){
    if(!notificationScope || activeTab!=='notifications' || !validAppNotification(notice) ||
       (role==='management' && notice.organization_id!==$controller.organization?.organization_id))return;
    notificationReturn.pending={scope:notificationScope,privateAllowed:canOpenPrivateChat(role),opened:false,
      destination:'announcements',position:{list:'inbox',unreadOnly,offset:validListOffset(offset)?offset:0}};
    const query=new URLSearchParams({tab:'announcements',
      organization_id:notice.organization_id,
      group:notice.group_id,notice:notice.announcement_id});
    await navigateFromApp('/app?'+query.toString());
  }
  let signingOut = $state(false);
  $effect(() => {
    if (browser && !signingOut && $controller.status === 'anonymous') {
      if (footVers && !footVersTab(guestTab)) return;
      const params=page.url.searchParams,shared=params.get('shared');
      const view=params.get('view');
      if(footVers && guestTab==='home' && params.get('channel')==='community' &&
         (view==='world'||view==='friends'||view==='discover'||view==='activity')){
        void goto('/app/login?fv_view='+view,{replace:true});
        return;
      }
      if(guestTab==='home'&&params.get('channel')==='community'&&params.getAll('shared').length===1&&fanSocialId(shared)){
        void goto('/app/login?'+new URLSearchParams({return_tab:'home',return_share:shared}),{replace:true});
      }else if(!isGuestPublicTab(guestTab)||guestMemberChannel)void goto(guestLoginHref(guestTab, guestMemberChannel), { replace: true });
    }
  });
  $effect(() => { void role; composing = false; });
  async function showPlayerPostInfo(open: boolean) {
    if (role !== 'player' || !user?.current_role_available) return;
    const actor = user.id, tab = activeTab;
    composing = open;
    await tick();
    if (user?.id !== actor || !user.current_role_available || role !== 'player' || activeTab !== tab || composing !== open) return;
    document.getElementById(open ? 'development-title' : 'player-post-info')?.focus();
  }
  async function openChatDestination(mode:ChatMode, record?:Record<string,string>){
    if(!role||role==='fan'||(mode==='private'&&!canOpenPrivateChat(role)))return;
    composing=false;
    const query = new URLSearchParams({tab:'chat',chat_mode:mode,...(mode==='groups'?{channel:groupChannel}:{}),...record});
    const fromDirectory=record && activeTab==='chat' && !inChatRecord ? chatMode : undefined;
    await navigateFromApp('/app?'+query.toString(),fromDirectory);
  }
  function openChatMode(mode:ChatMode, newInvitation = false){
    return openChatDestination(mode,newInvitation ? {compose:'invite'} : undefined);
  }
  async function closeChatRecord(outcome?:'invite-sent'){
    const state=page.state as MobileHistoryState;
    if(fromNotifications)return goBack('/app?tab=notifications');
    const cancelledGroupInvite=outcome!=='invite-sent' && state.chatDirectory==='groups'
      && chatMode==='private' && page.url.searchParams.get('compose')==='invite';
    if(backScope && state.mobileBackScope===backScope && (state.chatDirectory===chatMode || cancelledGroupInvite)){
      window.history.back();
      return;
    }
    const href=chatMode==='private' ? '/app?tab=chat&chat_mode=private' : '/app?tab=chat&chat_mode=groups&channel='+encodeURIComponent(groupChannel);
    const hasOrigin=!!backScope && state.mobileBackScope===backScope;
    await goto(href,{replace:true,state:hasOrigin ? {mobileBackScope:backScope} : {},persistState:hasOrigin});
  }

  async function openTab(tab: MobileTab, childId?: string) {
    composing = false;
    if(role&&!allowedTabs(role).includes(tab))return;
    // Caller-supplied child selection never replaces the server's current
    // guardian authorization check.
    const query = new URLSearchParams({ tab });
    if (role === 'parent' && tab === 'calendar' && childId) query.set('player_id', childId);
    await navigateFromApp('/app?' + query.toString());
  }
  async function openCoachRoster() {
    if (role !== 'coach') return;
    composing = false;
    await navigateFromApp('/app?tab=squad&view=roster');
  }
  async function openAchievements(code?:AchievementCode){
    composing=false;
    await navigateFromApp('/app?'+new URLSearchParams({tab:'profile',achievement:code??'all'}).toString());
  }
  async function changeRole(nextRole: MobileRole, destination: 'home' | 'profile' = 'home') {
    const match = nextRole === 'fan' && destination === 'home' && data.publicView.kind === 'football' &&
      data.publicView.selectedMatch ? memberPublicMatch : null;
    if (await controller.switchRole(nextRole)) {
      const verifiedFan = $controller.user?.current_role_available && $controller.user.role === 'fan';
      const target = match && verifiedFan ? publicAppHref('matches', { match }) : '/app?tab=' + destination;
      await goto(target, { reset: true, replace: true, refreshAll: !!match && !!verifiedFan });
    }
  }
  async function openProfile() {
    // Own-profile updates are supported for the current mobile identity.
    // Never switch a parent, player or coach into the fan identity to edit it.
    await openTab('profile');
  }
  async function logout() {
    signingOut = true;
    try {
      if (await controller.logout()) await goto('/app', { replace: true });
    } finally { signingOut = false; }
  }
</script>

<svelte:head><title>{locationTitle ?? tabNameFor(activeTab, role??($controller.status==='anonymous'?'fan':undefined))} | {footVers?'FootVers':'ΛΕΥΤΕΡΙΑ FC'}</title><meta name="robots" content="noindex" /></svelte:head>

{#if $controller.status === 'authenticated' && user && role}
  <MobileShell {role} {activeTab} {playerFootVers} primaryDetail={announcementSection || memberCalendarDetail || inChatRecord || scopedChildCalendar || coachFeedback || !!fanPublicationBack || !!shopBack || !!rosterBack || !!communityBack} availableRoles={user.current_role_available ? $controller.availableRoles : $controller.availableRoles.filter((option) => option === 'fan')} userName={user.name}
    avatarUrl={user.avatar_url} clubName={mobileClubName} {locationTitle}
    clubLogoUrl={publicClubBrand?.logoUrl??null} hasClubContact={!!publicClubBrand}
    notificationCount={notificationCount} busy={$controller.busy}
    onTabChange={(tab) => tab==='shop' && shopBack ? goto(shopBack,{replace:true}) :
      role === 'coach' && tab === 'squad' ? openCoachRoster() : openTab(tab)} onRoleChange={changeRole}
    onBack={hasBack && !composing ? () => inChatRecord ? closeChatRecord() : goBack(rosterBack ?? communityBack ?? announcementBack ?? fanPublicationBack ?? academyBack ?? shopBack ?? (memberCalendarDetail ? calendarReturnHref : null) ?? (parentTeamView ? parentTeamBack : childProgress && parentChildId ? childProfileHref(parentChildId) : scopedChildCalendar ? '/app?tab=children' : familySettings ? '/app?tab=profile' : coachFeedback ? '/app?tab=squad&view=roster' : '/app')) : undefined}
    onNotifications={async () => { await openTab('notifications'); }} onProfile={openProfile}
    onCreatePost={user.current_role_available ? () => {
      if (role==='player' && playerFootVers) return location.assign(playerFootVers);
      if (role==='fan' && fanApp) return location.assign(new URL('/app?tab=home&channel=community&view=mine&write=1',fanApp).href);
      if (role === 'fan') return navigateFromApp('/app?tab=home&channel=community&view=mine&write=1&from=' + activeTab);
      return showPlayerPostInfo(true);
    } : undefined}
    >
    {#snippet workspace(playerPost)}
    {#if $controller.error && $controller.error !== $controller.organizationError && !(activeTab === 'profile' && role === 'fan' && user.current_role_available && !composing)}<p class="error" role="alert">{$controller.error}</p>{/if}
    {#if !user.current_role_available}
      <section class="app-surface content-card" aria-labelledby="revoked-title" data-testid="revoked-role">
        <h1 id="revoked-title">Ο ρόλος δεν είναι πλέον διαθέσιμος</h1>
        <p>Η πρόσβαση με αυτόν τον ρόλο έχει αφαιρεθεί.</p>
        {#if $controller.availableRoles.includes('fan')}
          <button class="primary" type="button" disabled={$controller.busy} onclick={() => void changeRole('fan')} data-testid="recover-fan">Συνέχεια ως φίλαθλος</button>
        {/if}
        <button class="secondary" type="button" disabled={$controller.busy} onclick={logout}>Αποσύνδεση</button>
      </section>
    {:else}
      {#if role==='player'}
        {#key user.id}
          {@const identityId=user.id}
          <MobileAchievementCelebration {controller} onOpen={openAchievements}
            onStatistics={rows=>{homeStatistics=rows?{identityId,rows}:null;}}/>
        {/key}
      {/if}
      {#if role === 'management'}
        {#if $controller.organization}
          {#if managementReady($controller.organization)}
            <aside class="management-territory" data-testid="management-territory" aria-label="Πεδίο διαχείρισης">
              <MobileIcon name="crest" size={18}/>
              <span><strong>{$controller.organization.scope_mode==='location_manager' ? 'Ακαδημία' :
                combinedManagement($controller.organization) ? 'Σύλλογος & Ακαδημία' : $controller.organization.organization_name}</strong>
                {#if $controller.organization.scope_mode==='location_manager'}
                  <small>{$controller.organization.locations?.map(site=>site.name).join(' · ')}</small>
                {/if}
              </span>
            </aside>
          {/if}
        {:else if $controller.organizationError}
          <section class="app-surface content-card"><p class="error" role="alert">{$controller.organizationError}</p>
            <button class="secondary" type="button" disabled={$controller.busy} onclick={() => void controller.refreshOrganization()}>Δοκιμή ξανά</button>
          </section>
        {/if}
      {/if}
      {#if activeTab === 'home' && role === 'parent' && !composing}
        {#key `${user.id}:${role}`}
          <MobileParentHome identityId={user.id} parentName={user.name} {controller} onNavigate={navigateFromApp} hasBottomNavigation={!desktopNavigation.current}
            family={$controller.family} familyStatus={$controller.familyStatus} familyError={$controller.familyError}
            calendar={$controller.calendar} calendarStatus={$controller.calendarStatus}
            calendarError={$controller.calendarError} busy={$controller.busy}
            onLoadFamily={() => controller.loadFamily()}
            onLoadCalendar={(month, childId) => controller.loadCalendar(month, childId)}
            onChildren={() => openTab('children')}
            onFamilySettings={() => navigateFromApp('/app?tab=family')}
            onRespond={(item,status)=>controller.submitAvailability(item,status)}
            onCalendar={(childId) => openTab('calendar', childId)} />
        {/key}
      {:else if footVers && activeTab==='home' && role==='fan' && user.current_role_available && !composing && page.url.searchParams.get('view')==='world'}
        {#key user.id}<FootVersWorld {controller}/>{/key}
      {:else if activeTab==='home' && role==='fan' && user.current_role_available && launch && !composing}
        <section class="app-surface content-card footvers-launch">
          <img width="84" height="84" src="/footvers/icon-192.png" alt=""/>
          <h1>FootVers</h1>
          <small>powered by ΛΕΥΤΕΡΙΑ FC</small>
          <p>Δες τι ανεβάζουν οι φίλοι σου, μοιράσου τις δικές σου στιγμές και στείλε μηνύματα στο FootVers.</p>
          <a class="primary" data-sveltekit-reload rel="noreferrer" href={launch}>Άνοιγμα FootVers</a>
          <button type="button" onclick={()=>void openTab('more')}>Ενότητες συλλόγου</button>
        </section>
      {:else if activeTab==='home' && role==='fan' && user.current_role_available && page.url.searchParams.get('channel')==='reels' && !composing}
        {#key user.id+':'+page.url.search}
          <MobileFanReels {controller} selectedId={page.url.searchParams.get('reel')}/>
        {/key}
      {:else if activeTab==='home' && role==='fan' && user.current_role_available && page.url.searchParams.get('channel')==='members' && !composing}
        {#key user.id+':'+role+':'+page.url.search}
          <MobileFanNetwork {controller} params={page.url.searchParams}/>
        {/key}
      {:else if activeTab==='home' && role==='fan' && user.current_role_available && page.url.searchParams.get('channel')==='mine' && !composing}
        {#key user.id+':'+role+':'+page.url.search}
          <MobileFanPostTimeline {controller} onCloseComposer={closeFanComposer} tag={page.url.searchParams.get('tag')} postId={page.url.searchParams.get('post')} composing={page.url.searchParams.get('write')==='1'}/>
        {/key}
      {:else if activeTab==='home' && role==='fan' && user.current_role_available && !composing && !page.url.searchParams.get('publication') && (!page.url.searchParams.get('channel')||page.url.searchParams.get('channel')==='community')}
        {#key user.id+':'+role+':'+page.url.search}
          <MobileFanSocial {controller} params={page.url.searchParams} preview={clubHome} onNavigate={navigateFromApp}/>
        {/key}
      {:else if activeTab==='team' && role==='player' && !composing}
        {#key user.id+':'+role+':'+page.url.search+':'+clubToday()}
          <MobilePlayerTeam {controller} identityId={user.id} initialKind={page.url.searchParams.get('kind')}
            initialTeam={page.url.searchParams.get('team_id')} day={clubToday()} onNavigate={navigateFromApp}/>
        {/key}
      {:else if activeTab==='teams' && role==='management' && !composing}
        {#key user.id}<MobileManagementTeams context={$controller.organization} read={controller.getChatRooms}/>{/key}
      {:else if activeTab === 'reports' && role === 'coach'}
        {#key user.id}<MobileCoachReports {controller} identityId={user.id}/>{/key}
      {:else if activeTab === 'home' && role !== 'parent' && !composing}
        {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id??'unselected':'')}
          <MobileRoleHome {role} {playerPost} identityId={user.id} userName={user.name} avatarUrl={user.avatar_url} hasBottomNavigation={!desktopNavigation.current}
            playerStatistics={role==='player'&&homeStatistics?.identityId===user.id?homeStatistics.rows:null}
            {clubHome} {clubHomeLoading} fanController={role==='fan'&&user.current_role_available?controller:undefined}
            onLoadCoachRoster={user.current_role_available && role==='coach' ? controller.getCoachFeedbackTargets : undefined}
            onOpenRoster={openCoachRoster}
            onLoadGroupRooms={user.current_role_available && (role==='coach' || role==='management' &&
              managementReady($controller.organization))
              ? controller.getChatRooms : undefined}
            organizationId={role==='management' && !$controller.organization?.requires_organization_selection
              ? combinedManagement($controller.organization) ? BOTH_ORGANIZATIONS : $controller.organization?.organization_id : null}
            calendar={$controller.calendar} calendarStatus={$controller.calendarStatus}
            calendarError={$controller.calendarError} busy={$controller.busy}
            onLoadCalendar={month=>controller.loadCalendar(month)} onRefreshCalendar={controller.refreshCalendar}
            onNavigate={openTab}
            onRespond={role==='player'?(item,status)=>controller.submitAvailability(item,status):undefined}/>
          {#if role==='player'&&academyAgePathway}
            <MobileAcademyAgePathwayGate {controller} compact={true} scopeCurrent={()=>academyPathwayScope('home')} onOpen={()=>openTab('traininghub')}>
              {#snippet youth()}<MobileTrainingHub {controller} role="player" compact={true} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>{/snippet}
            </MobileAcademyAgePathwayGate>
          {:else if role==='player'||(!footVers&&role==='fan'&&desktopNavigation.current)}
            <MobileTrainingHub {controller} {role} compact={true} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>
          {/if}
          {#if role==='player'}
            <MobilePlayerCoachFeedback {controller}/>
          {/if}
        {/key}
      {:else if activeTab === 'profile' && !composing}
        {#key user.id+':'+role}
        {#if role==='fan' && user.current_role_available && fanApp}
          <a class="primary footvers-profile" href={new URL('/app?tab=profile',fanApp).href} rel="noreferrer" data-sveltekit-reload>Το προφίλ μου στο FootVers</a>
        {:else if role==='fan'&&user.current_role_available}
          <MobileFanCommunityProfile {controller} onPhoto={()=>accountProfile?.openAvatar()} avatarUrl={user.avatar_url} onOpenMore={()=>openTab('more')}/>
        {/if}
        {#snippet profileAwards()}<MobileMatchdayAwards {controller} focusCode={page.url.searchParams.get('achievement')}/>{/snippet}
        <MobileProfile bind:this={accountProfile} {user} clubName={mobileClubName} showNotificationPreferences={page.url.searchParams.get('settings')==='notifications'}
          awards={role==='player'||role==='parent' ? profileAwards : undefined} focusAward={page.url.searchParams.get('achievement')} clubLogoUrl={publicClubBrand?.logoUrl}
          busy={$controller.busy} error={$controller.error}
          playerOptions={$controller.playerOptions} playerOptionsStatus={$controller.playerOptionsStatus} playerOptionsError={$controller.playerOptionsError}
          onLoadPlayerOptions={() => controller.loadPlayerOptions()}
          onSaveFavoriteTeam={(value) => controller.updateFavoriteTeam(value)}
          onSaveProfile={(changes) => controller.updateProfile(changes)}
          onUploadAvatar={(file) => controller.uploadAvatar(file)} onLogout={logout}
          onOpenMore={role === 'fan' && user.current_role_available ? undefined : ()=>openTab('more')}
          onOpenFamily={role === 'parent' ? ()=>navigateFromApp('/app?tab=family') : undefined}
          onSwitchRole={footVers ? undefined : (nextRole) => changeRole(nextRole, 'profile')} />
        {#if role === 'player' && user.current_role_available}
          <MobileAthleticGoals {controller} identityId={user.id}/>
        {/if}
        {/key}
        {#if role === 'fan' && !footVers}
        {#key `${user.id}:${user.phone}`}
          <MobileRecipientInvitations
            inbox={$controller.recipientInvitations}
            status={$controller.recipientStatus}
            error={$controller.recipientError} busy={$controller.busy}
            decliningId={$controller.recipientDecliningId}
            declineError={$controller.recipientDeclineError}
            acceptingId={$controller.recipientAcceptingId}
            acceptError={$controller.recipientAcceptError}
            acceptSuccess={$controller.recipientAcceptSuccess}
            onAccept={(id) => controller.acceptRecipientInvitation(id)}
            onDecline={(id) => controller.declineRecipientInvitation(id)}
            delegationAvailability={$controller.delegationAvailability}
            delegationStatus={$controller.delegationStatus}
            delegationError={$controller.delegationError}
            delegatedCalendar={$controller.delegatedCalendar}
            delegatedCalendarStatus={$controller.delegatedCalendarStatus}
            delegatedCalendarError={$controller.delegatedCalendarError}
            delegatedCalendarLoadingMore={$controller.delegatedCalendarLoadingMore}
            onLoadCalendar={(month, append) => controller.loadDelegatedCalendar(month, append)}
            onRespondCalendar={(item, status) => controller.submitDelegatedAvailability(item, status)}
            calendarRespondingKey={$controller.delegatedRespondingKey}
            calendarRespondError={$controller.delegatedRespondError}
            calendarRespondSuccess={$controller.delegatedRespondSuccess}
            onLoadDelegation={() => controller.loadDelegationAvailability()}
            onLoad={() => controller.loadRecipientInvitations()} />
        {/key}
        {/if}
      {:else if activeTab === 'squad' && role === 'coach' && !composing}
        {#key JSON.stringify([user.id,role,rosterRecipient])}
          {#if coachRoster}
            <MobileCoachFeedbackTargets {controller} onOpenFeedback={target=>navigateFromApp(rosterFeedbackHref(target))}/>
          {:else}
            <MobileCoachFeedbackComposer {controller} {rosterRecipient}/>
          {/if}
        {/key}
      {:else if activeTab === 'financials' && role === 'parent' && !composing}
        {#key user.id+':'+role}
          <MobileTrainingFees {controller}/>
        {/key}
      {:else if activeTab==='traininghub'&&(role==='player'||role==='fan')&&!composing}
        {#key user.id+':'+role}
          {#if role==='player'&&academyAgePathway}
            <MobileAcademyAgePathwayGate {controller} scopeCurrent={()=>academyPathwayScope('traininghub')} onOpen={()=>openTab('traininghub')}>
              {#snippet youth(youthLesson)}<MobileTrainingHub {controller} {youthLesson} role="player" learnerName={user.name} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>{/snippet}
            </MobileAcademyAgePathwayGate>
          {:else}
            <MobileTrainingHub {controller} {role} learnerName={user.name} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>
          {/if}
        {/key}
      {:else if (activeTab === 'hub' || (activeTab === 'education' && role === 'parent')) && (role === 'parent' || role === 'player' || role === 'fan') && !composing}
        {#key user.id+':'+role}
          {#if role === 'fan'}
            <MobileFanPayablHub {controller} onOpenTraining={()=>openTab('traininghub')}/>
          {:else}
            {#snippet legacy(legacyRole:'parent'|'player', fixedOrganization?:'lefteria_fc_academy'|'lefteria_fc')}
              <section class="app-destination" aria-labelledby="member-hub-title">
          <header class="app-workspace-heading" class:shell-title={legacyRole==='parent'||fixedOrganization!=='lefteria_fc'}>
                  <h1 id="member-hub-title">{legacyRole === 'parent' ? 'Εκπαίδευση γονέων' :
                    fixedOrganization==='lefteria_fc' ? 'Εκπαίδευση Πρώτης Ομάδας' : 'Εκπαίδευση παίκτη'}</h1>
                </header>
                {#if legacyRole === 'player' && fixedOrganization!=='lefteria_fc'}
                  <MobileTrainingHub {controller} role={legacyRole} compact={true} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>
                {/if}
                <div class="member-hub-columns" class:player-hub={legacyRole === 'player'}>
                  <div>
                    {#if legacyRole === 'player'}<div id="hub-player-lesson" aria-hidden="true"></div>{/if}
                    <MobilePersonalLearningJourney {controller} viewerRole={legacyRole} {fixedOrganization}/>
                    {#if legacyRole === 'player'}
                      <div id="hub-player-quiz" aria-hidden="true"></div>
                      <MobilePlayerWeeklyQuiz {controller} {fixedOrganization}/>
                    {/if}
                  </div>
                  {#if legacyRole === 'player'}
                    <div>
                      <MobilePlayerClassrooms {controller} {fixedOrganization}/>
                      {#if fixedOrganization===undefined}<MobilePlayerCoachFeedback {controller} />{/if}
                    </div>
                  {/if}
                </div>
              </section>
            {/snippet}
            {#if role==='player'&&academyAgePathway}
              {#if clubLegacyPathway}
                <a class="workspace-link" href="/app?tab=hub">‹ Εκπαίδευση Ακαδημίας</a>
                {#if user.current_role_available}{@render legacy('player','lefteria_fc')}{/if}
              {:else if academyLegacyPathway}
                <a class="workspace-link" href="/app?tab=hub&amp;organization_id=lefteria_fc">Εκπαίδευση Πρώτης Ομάδας</a>
                <MobileAcademyAgePathwayGate {controller} scopeCurrent={()=>academyPathwayScope('hub')} onOpen={()=>openTab('traininghub')}>
                  {#snippet youth()}{@render legacy('player','lefteria_fc_academy')}{/snippet}
                </MobileAcademyAgePathwayGate>
              {:else}
                <p role="status">Δεν επιβεβαιώθηκε ο επιλογέας εκπαιδευτικής ενότητας.</p>
                <a class="workspace-link" href="/app?tab=hub">‹ Εκπαίδευση Ακαδημίας</a>
              {/if}
              {#if user.current_role_available}
                <MobilePlayerCoachFeedback {controller}/>
              {/if}
            {:else}
              {@render legacy(role)}
            {/if}
          {/if}
        {/key}
      {:else if parentChildId !== null && role === 'parent' && !composing}
        {#key user.id+':'+parentChildId}
          <MobileParentChildProfile {controller} identityId={user.id} playerId={parentChildId} showProgress={childProgress} teamView={parentTeamView} onNavigate={navigateFromApp}/>
        {/key}
      {:else if activeTab === 'children' && role === 'parent' && !composing}
        {#key `${user.id}:${role}:${familySettings}`}
          <MobileFamily family={$controller.family} settingsPage={familySettings} parentName={user.current_role_available ? user.name : undefined}
            parentPhone={user.current_role_available ? user.phone : undefined} status={$controller.familyStatus}
            error={$controller.familyError} busy={$controller.busy}
            outgoingInvitations={$controller.outgoingInvitations}
            outgoingStatus={$controller.outgoingStatus}
            outgoingError={$controller.outgoingError}
            outgoingCancellingId={$controller.outgoingCancellingId}
            outgoingCancelError={$controller.outgoingCancelError}
            activeDelegations={$controller.activeFamilyDelegations}
            activeStatus={$controller.activeFamilyStatus}
            activeError={$controller.activeFamilyError}
            guardianPermissions={$controller.guardianPermissions}
            guardianStatus={$controller.guardianStatus}
            guardianError={$controller.guardianError}
            guardianPending={$controller.guardianPending}
            guardianRevokingId={$controller.guardianRevokingId}
            onLoadGuardianPermissions={() => controller.loadGuardianPermissions()}
            onCreatePermission={(playerId,kind,phone,requestId) =>
              controller.createFamilyPermission(playerId,kind,phone,requestId)}
            onCreateManyGuardian={(children,phone) =>
              controller.createManyGuardianPermissions(children,phone)}
            onRevokeGuardianPermission={(id) => controller.revokeGuardianPermission(id)}
            onLoadActive={() => controller.loadActiveFamilyDelegations()}
            onRevokeDelegation={(id) => controller.revokeFamilyDelegation(id)}
            revokingPlayerId={$controller.familyRevokingPlayerId}
            revokeError={$controller.familyRevokeError}
            revokeSuccess={$controller.familyRevokeSuccess}
            onCancelOutgoing={(id) => controller.cancelOutgoingInvitation(id)}
            onLoadOutgoing={() => controller.loadOutgoingInvitations()}
            onLoad={() => controller.loadFamily()} onNavigate={navigateFromApp} onCalendar={(childId) => openTab('calendar', childId)} />
          {#if familySettings && $controller.familyStatus==='ready'&&$controller.family}
            {#each $controller.family.children.filter(child=>child.organization_id==='lefteria_fc_academy'&&child.team_type==='Academy') as child (child.id)}
              <section class="app-surface content-card">
                <h2>{child.name}</h2>
                <MobileGuardianEducationalSharing {controller} playerId={child.id}/>
              </section>
            {/each}
          {/if}
        {/key}
      {:else if activeTab === 'announcements' && role !== 'fan' && !composing}
        {#if role==='management' && !managementReady($controller.organization)}
          <section class="app-surface content-card" data-testid="announcements-organization-required">
            <h1>Ανακοινώσεις</h1><p>Η πρόσβαση διαχείρισης δεν έχει επιβεβαιωθεί.</p>
          </section>
        {:else}
          {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id:'')}
            {@const archiveRole=true}
            {@const archiveOffset=announcementOffset(page.url.searchParams.get('archive_offset'),20)}
            {#if archiveRole && !['organization_id','group','notice'].some(key=>page.url.searchParams.has(key)) && page.url.searchParams.get('view')!=='groups'}
              {#key archiveOffset}
                <MobileAnnouncementArchive {controller} offset={archiveOffset} onNavigate={navigateFromApp}/>
              {/key}
            {:else}
              {#if archiveRole}
                <button type="button" class="secondary" onclick={()=>void navigateFromApp(announcementArchiveHref(archiveOffset))}>Όλες οι ανακοινώσεις</button>
              {/if}
              {#key JSON.stringify([page.url.searchParams.get('organization_id'),page.url.searchParams.get('group'),page.url.searchParams.get('notice'),page.url.searchParams.get('view')])}
                <MobileAppAnnouncements {controller} onReadConfirmed={()=>refreshNotificationBadge()}
                  initialOrganization={page.url.searchParams.get('organization_id')}
                  initialGroup={page.url.searchParams.get('group')}
                  singleNotice={archiveRole && (page.url.searchParams.has('notice')||page.url.searchParams.get('view')==='notice')}
                  initialAnnouncementId={page.url.searchParams.get('notice')}/>
              {/key}
            {/if}
          {/key}
        {/if}
      {:else if activeTab === 'notifications' && !composing}
        <section class="app-destination notification-board" aria-labelledby="notification-board-title">
          <h1 id="notification-board-title" class="shell-title">Ειδοποιήσεις</h1>
        {#if role==='fan'}
          <p class="app-surface">Προσκλήσεις οικογενειακής πρόσβασης</p>
          {#key JSON.stringify([user.id,user.phone,role])}
            <MobileInvitationActions {controller} {role} onOpen={()=>openTab('profile')}/>
          {/key}
        {:else if role==='management' &&
            !managementReady($controller.organization)}
          <p class="app-surface">Η πρόσβαση διαχείρισης δεν έχει επιβεβαιωθεί.</p>
        {:else}
          {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id:'')}
            <div class="notification-columns">
              <div>
                {#key notificationScope}
                  <MobileNotificationActivity {controller} privateAllowed={canOpenPrivateChat(role)}
                    scopeKey={notificationScope} onOpen={openActivity} previous={previousActivity} onRefresh={()=>refreshNotificationBadge()}/>
                  <MobileAppNotificationInbox {controller}
                    scopeKey={notificationScope} previous={previousInbox}
                    onUnreadChange={acceptInboxCount}
                    onOpen={openNotification}/>
                {/key}
              </div>
              <div>
                <MobileMemberActions {controller} {role}
                  onCalendar={childId=>openTab('calendar',childId)}
                  onFinancials={()=>openTab('financials')}/>
                <MobileGroupUnreadActions {controller} onOpen={()=>openChatMode('groups')}/>
                {#if canOpenPrivateChat(role)}
                  <MobileGroupUnreadActions {controller} privateMode={true} onOpen={()=>openChatMode('private')}/>
                  <MobileInvitationActions {controller} {role} onOpen={()=>openChatMode('private')}/>
                {/if}
              </div>
            </div>
          {/key}
        {/if}
        </section>
      {:else if activeTab === 'chat' && role !== 'fan' && !composing}
        {#if role === 'management' && !managementReady($controller.organization)}
          <section class="app-surface content-card" data-testid="chat-organization-required"><h1>Μηνύματα</h1><p>Η πρόσβαση στα μηνύματα δεν έχει επιβεβαιωθεί.</p></section>
        {:else}
          {#if canOpenPrivateChat(role)}
            <div class="chat-mode-tabs" role="group" aria-label="Τύπος συνομιλίας">
              <button type="button" class:current={chatMode==='groups'}
                aria-pressed={chatMode==='groups'} onclick={()=>void openChatMode('groups')}>Ομάδες</button>
              <button type="button" class:current={chatMode==='private'}
                aria-pressed={chatMode==='private'} onclick={()=>void openChatMode('private')}>Ιδιωτικά</button>
            </div>
          {/if}
          {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id:'')+':'+chatMode+':'+JSON.stringify([page.url.searchParams.get('organization_id'),page.url.searchParams.get('group'),page.url.searchParams.get('conversation'),page.url.searchParams.get('compose'),groupChannel])}
            {#if chatMode==='private' && canOpenPrivateChat(role)}
              <MobilePrivateChat {controller} actorId={user.id} {role} initialConversation={page.url.searchParams.get('conversation')} initialInvite={page.url.searchParams.get('compose') === 'invite'} onOpenConversation={conversation=>openChatDestination('private',{conversation})}
                onOpenInvite={()=>openChatMode('private',true)} onCloseRecord={closeChatRecord}
                onGroups={()=>openChatMode('groups')} onReadConfirmed={()=>refreshNotificationBadge()}/>
            {:else}
              <MobileGroupChat {controller} actorId={user.id} {role} initialOrganization={page.url.searchParams.get('organization_id')} initialGroup={page.url.searchParams.get('group')} initialChannel={groupChannel}
                onOpenRoom={(room,channel)=>openChatDestination('groups',{organization_id:room.organization_id,group:room.group_id,channel})}
                onChangeChannel={channel=>openChatDestination('groups',{channel,...(page.url.searchParams.get('group')&&page.url.searchParams.get('organization_id')?{organization_id:page.url.searchParams.get('organization_id')!,group:page.url.searchParams.get('group')!}:{})})}
                onCloseRecord={closeChatRecord} onPrivate={canOpenPrivateChat(role) ? (invite)=>openChatMode('private',invite) : undefined} onReadConfirmed={()=>refreshNotificationBadge()}/>
            {/if}
          {/key}
        {/if}
      {:else if memberPublicMatch && !composing}
        <MobilePublicContent tab="matches" view={data.publicView} memberMatch>
          {#snippet matchActions()}
            {#if data.publicView.kind === 'football' && data.publicView.matchEntry && $controller.availableRoles.includes('fan')}
              <p>Για να συμμετάσχεις, επίλεξε «Φίλαθλος» από την Αλλαγή ρόλου.</p>
            {/if}
          {/snippet}
        </MobilePublicContent>
      {:else if (activeTab === 'calendar' || activeTab === 'matches') && role !== 'fan' && !composing}
        {#if role === 'management' && !managementReady($controller.organization)}
          <section class="app-surface content-card" data-testid="calendar-organization-required"><h1>Πρόγραμμα</h1><p>Η πρόσβαση στο πρόγραμμα δεν έχει επιβεβαιωθεί.</p></section>
        {:else}
          {#key `${user.id}:${role}:${activeTab}:${trainingCalendar}:${calendarDetail?.kind ?? ''}:${calendarDetail?.id ?? ''}:${role === 'management' ? $controller.organization?.organization_id : ''}`}
            <MobileCalendar {role} matchController={controller} initialFilter={activeTab === 'matches' ? 'match' : trainingCalendar ? 'training' : 'all'} initialEvent={calendarDetail} detailHref={calendarReturnHref} onBackToTeam={calendarTeamReturn ? goBack : undefined} initialPlayerId={role === 'parent' ? page.url.searchParams.get('player_id') : null}
              initialDate={activeTab === 'calendar' && !calendarDetail ? calendarDate : null} onDateChange={date=>void replaceCalendarParameter('date',date)} onPlayerChange={selectCalendarChild}
              calendar={$controller.calendar} status={$controller.calendarStatus} error={$controller.calendarError}
              loadingMore={$controller.calendarLoadingMore} busy={$controller.busy}
              responses={$controller.calendarResponses} responsesKey={$controller.calendarResponsesKey}
              responsesStatus={$controller.calendarResponsesStatus} responsesError={$controller.calendarResponsesError}
              responsesLoadingMore={$controller.calendarResponsesLoadingMore}
              onLoad={(month, playerId) => controller.loadCalendar(month, playerId)}
              onLoadDetail={(kind, id, playerId) => controller.loadCalendarEvent(kind, id, playerId)}
              onLoadMore={() => controller.loadMoreCalendar()}
              onRespond={(item, status) => controller.submitAvailability(item, status, calendarDetail ? 'event' : 'month')}
              onLoadResponses={(item, append) => controller.loadCalendarResponses(item, append)}
              onCloseResponses={() => controller.clearCalendarResponses()} />
          {/key}
        {/if}
      {:else if activeTab === 'predict' && role === 'fan' && !composing}
        {#key user.id}<MobileFanPredictions {controller}/>{/key}
      {:else if activeTab === 'potm' && role === 'fan' && !composing}
        {#if page.url.searchParams.get('view') === 'results'}
          <a class="workspace-link" href="/app?tab=potm" data-testid="mobile-potm-back">‹ Επιστροφή στην ψηφοφορία</a>
          <MobilePublicContent tab="potm" view={data.publicView}/>
        {:else}
          {#key user.id+':'+role}<MobilePotmBallot {controller}/>{/key}
        {/if}
      {:else if (publicDestination||role==='player'&&activeTab==='shop') && isPublicAppTab(activeTab) && !composing}
        <MobilePublicContent tab={activeTab} view={data.publicView} {matchReturn} fan={role==='fan'} fanController={role==='fan'&&user.current_role_available?controller:undefined}
          matchId={calendarDetail?.kind==='match'?calendarDetail.id:null}>
          {#snippet matchActions(fixture,entry)}
            {#if role==='fan' && user.current_role_available && entry==='prediction'}
              {#key user.id+':'+fixture.id}<MobileFanPredictions {controller} fixtureId={fixture.id}/>{/key}
            {:else if role==='fan' && user.current_role_available && entry==='mvp'}
              {#key user.id+':'+fixture.id}
                <MobileFanMatchBallot {controller} fixtureId={fixture.id}/>
                <MobileMatchSavedPrediction {controller} fixtureId={fixture.id}/>
              {/key}
            {/if}
          {/snippet}
        </MobilePublicContent>
      {:else if activeTab==='gamehub'&&role==='fan'&&!composing}
        <section class="app-destination" data-testid="mobile-gamehub" aria-labelledby="game-hub-title">
          <h1 id="game-hub-title" class="shell-title">Παιχνίδια</h1>
          <div class="game-options">
            <article class="app-surface">
              <MobileIcon name="gamepad" size={27}/>
              <h2>Πρόβλεψε το σκορ</h2>
              <p>Πρόβλεψε το σκορ της πρώτης ομάδας και δες την κατάταξη.</p>
              <button type="button" class="primary" onclick={()=>void openTab('predict')}>Αγώνες και προβλέψεις</button>
            </article>
            <article class="app-surface">
              <MobileIcon name="users" size={27}/>
              <h2>Παίκτης του αγώνα</h2>
              <p>Ψήφισε μετά τον αγώνα της πρώτης ομάδας ή δες το αποτέλεσμα.</p>
              <button type="button" class="secondary" onclick={()=>void openTab('matches')}>Αποτελέσματα αγώνων</button>
              <a class="workspace-link" href="/app?tab=more#fan-club-polls">Δημοσκοπήσεις συλλόγου</a>
            </article>
            <article class="app-surface">
              <MobileIcon name="trophy" size={27}/>
              <h2>Παίκτης του μήνα</h2>
              <p>Ψήφισε ή δες τα δημοσιευμένα αποτελέσματα.</p>
              <button type="button" class="secondary" onclick={()=>void openTab('potm')}>Άνοιγμα ψηφοφορίας</button>
            </article>
          </div>
        </section>
      {:else if activeTab === 'more' && !composing}
        <section class="app-destination more-workspace" aria-labelledby="more-title" data-testid="mobile-more-workspace">
          <h1 id="more-title" class="shell-title">{TAB_NAMES.more}</h1>
          <div class="directory-toolbar">
            <label class="directory-search">
              <span class="directory-search-label">Αναζήτηση ενότητας</span>
              <span class="directory-search-field app-search-frame">
                <MobileIcon name="search" size={21}/>
                <input type="search" bind:this={directorySearch} bind:value={directoryQuery} maxlength="100"
                  placeholder="Αναζήτηση" autocomplete="off" data-testid="mobile-directory-search"
                  onkeydown={event => { if (event.key === 'Escape') { event.preventDefault(); void clearDirectorySearch(); } }}/>
                {#if directoryQuery}
                  <button type="button" class="directory-clear" aria-label="Καθαρισμός αναζήτησης" data-testid="mobile-directory-clear"
                    onclick={() => void clearDirectorySearch()}><MobileIcon name="close" size={18}/></button>
                {/if}
              </span>
            </label>
            <p class="directory-count" role="status" data-testid="mobile-directory-count">{directoryCount === 1 ? '1 ενότητα' : directoryCount + ' ενότητες'}</p>
            {@render playerPost()}
          </div>
          <nav class="more-links" aria-label="Ενότητες εφαρμογής">
            {#each filteredDirectory as group (group.id)}
              <section class="directory-group" aria-labelledby={`more-group-${group.id}`} data-directory-group={group.id}>
                <h2 id={`more-group-${group.id}`}>{group.title}</h2>
                <div>
                  {#each group.tabs as tab (tab)}
                    <button class="secondary directory-entry" type="button" disabled={$controller.busy} onclick={() => void openTab(tab)}
                      aria-label={sectionLabelFor(tab, role)} data-testid={`directory-tab-${tab}`}>
                      <span class="directory-icon"><MobileIcon name={role === 'fan' && tab === 'notifications' ? 'users' : mobileTabIcon(tab)} size={22} /></span>
                      <span class="directory-entry-copy"><strong>{sectionLabelFor(tab, role)}</strong><small>{sectionDescriptionFor(tab, role)}</small></span>
                      <MobileIcon name="arrow" size={17} />
                    </button>
                  {/each}
                  {#if role==='fan' && group.communityMessages}
                    <button class="secondary directory-entry" type="button" aria-label="Μηνύματα · επαφές κοινότητας" disabled={$controller.busy}
                      onclick={()=>void navigateFromApp(footVers?socialHref('friends'):'/app?tab=home&channel=members&view=following')} data-testid="directory-community-messages">
                      <span class="directory-icon"><MobileIcon name="messages" size={22}/></span>
                      <span class="directory-entry-copy"><strong>Μηνύματα</strong><small>Οι επαφές σου στην κοινότητα</small></span><MobileIcon name="arrow" size={17}/>
                    </button>
                  {/if}
                </div>
              </section>
            {:else}
              <div class="directory-empty" data-testid="mobile-directory-empty">
                <MobileIcon name="search" size={28}/>
                <h2>Δεν βρέθηκε ενότητα</h2>
                <p>Δοκίμασε άλλη λέξη.</p>
                <button type="button" onclick={() => void clearDirectorySearch()}>Όλες οι ενότητες</button>
              </div>
            {/each}
          </nav>
          <div class="more-account-actions"><button class="secondary" type="button" disabled={$controller.busy} onclick={()=>void openProfile()}><MobileIcon name="user" size={19}/>Το προφίλ μου</button><button class="secondary" type="button" disabled={$controller.busy} onclick={logout}>Αποσύνδεση</button></div>
        </section>
        {#if publicClubBrand}
          <section class="app-surface content-card club-mobile-contact" aria-labelledby="mobile-club-contact-heading"
            data-testid="mobile-club-contact">
            <h2 id="mobile-club-contact-heading">{publicClubBrand.name} · Επικοινωνία</h2>
            {#if publicClubBrand.address}<p>{publicClubBrand.address}</p>{/if}
            <div class="club-mobile-contact-links">
              {#if publicClubBrand.email}
                <p data-testid="mobile-club-email"><strong>Email:</strong> {publicClubBrand.email}</p>
              {/if}
              {#if publicClubBrand.phone}
                <p data-testid="mobile-club-phone"><strong>Τηλέφωνο:</strong> {publicClubBrand.phone}</p>
              {/if}
              {#each Object.entries(publicClubBrand.socialLinks) as [network,url] (network)}
                {#if url}<span data-testid={'mobile-club-social-'+network}>{network}</span>{/if}
              {/each}
              {#if Object.values(publicClubBrand.socialLinks).some(Boolean)}
                <p role="status" data-testid="mobile-club-social-in-app-unavailable">Οι εξωτερικοί λογαριασμοί δεν ανοίγουν εκτός της εφαρμογής.</p>
              {/if}
            </div>
          </section>
        {/if}
        {#if !footVers}
        {#key user.id+':'+role}
          <div class="app-guide">
            <GuidedSetup
              steps={mobileGuide({...user,role})}
              scope={'mobile:'+user.id+':'+role}
              title="Οδηγός χρήσης εφαρμογής" initiallyOpen={false}
              onNavigate={async href=>{await goto(href);}}/>
          </div>
        {/key}
        {/if}
        <section class="app-surface content-card os-install-card" aria-labelledby="os-install-title"
          data-testid="mobile-more-os-install">
          <h2 id="os-install-title">Πρόσβαση από την αρχική οθόνη</h2>
          <AppInstallButton {footVers} />
        </section>
        {#key user.id+':'+role}
          {#if role==='management'}
            {#each managementPollOwners($controller.organization) as owner (owner)}
              <MobilePolls {controller} organization={owner} title={owner==='lefteria_fc'?'Δημοσκοπήσεις συλλόγου':'Δημοσκοπήσεις Ακαδημίας'}/>
            {/each}
          {:else}
            <div id={role==='fan'?'fan-club-polls':undefined}>
              <MobilePolls {controller} organization={$controller.organization?.organization_id === 'lefteria_fc_academy' ? 'lefteria_fc_academy' : 'lefteria_fc'} />
            </div>
          {/if}
        {/key}

      {:else}
        <section class="app-surface content-card development" aria-labelledby="development-title" data-testid="under-developments">
          <h1 id="development-title" tabindex="-1" class:shell-title={!composing}>{composing ? 'Δημιουργία ανάρτησης' : tabNameFor(activeTab, role)}</h1>
          <p class="development-label">Υπό ανάπτυξη</p>
          {#if composing}
            <p>Οι αναρτήσεις παικτών δεν είναι ακόμη διαθέσιμες.</p>
            <button class="secondary" type="button" onclick={()=>void showPlayerPostInfo(false)}>Πίσω</button>
            {#if role==='player' && allowedTabs(role).includes('chat')}
              <button class="secondary" type="button" onclick={()=>void openTab('chat')}>Μηνύματα ομάδας</button>
            {/if}
          {:else if activeTab==='social'}
            {@render playerPost()}
            <p>Για νέα της ομάδας, άνοιξε τις ανακοινώσεις ή τη συζήτηση.</p>
            <button class="secondary" type="button" onclick={()=>void openTab('announcements')}>Ανακοινώσεις</button>
            <button class="secondary" type="button" onclick={()=>void openTab('chat')}>Μηνύματα ομάδας</button>
          {:else if role==='management' && (activeTab==='teams'||activeTab==='financials')}
            <p>Χρειάζεται ξεχωριστή σύνδεση στη διαχείριση.</p>
            <a class="workspace-link" href={activeTab==='teams' ? '/admin/groups' : '/admin/finance'}>Άνοιγμα διαχείρισης <MobileIcon name="arrow" size={17}/></a>
          {/if}
        </section>
      {/if}
      {#if !footVers && activeTab === 'home' && !composing}
        {#key user.id+':'+role}
          <div class="app-guide">
            <GuidedSetup
              steps={mobileGuide({...user,role})}
              scope={'mobile:'+user.id+':'+role}
              title="Πρώτα βήματα στον ρόλο μου"
              compact initiallyOpen={false}
              onNavigate={async href=>{await goto(href);}}/>
          </div>
        {/key}
      {/if}
    {/if}
    {/snippet}
  </MobileShell>
{:else if $controller.status === 'anonymous' && isGuestPublicTab(guestTab) && !guestMemberChannel}
  <MobileGuestHome {matchReturn} activeTab={guestTab} brand={publicClubBrand} publicView={data.publicView}
    matchId={calendarDetail?.kind==='match'?calendarDetail.id:null} {clubHome}/>
{:else}
  <div class="lf-mobile-theme app-status">
    {#if $controller.status === 'unavailable'}
      <p role="alert">{$controller.error}</p>
      <button class="secondary" type="button" disabled={$controller.busy} onclick={() => void controller.bootstrap()}>Δοκιμή ξανά</button>
      <button class="secondary" type="button" disabled={$controller.busy} onclick={logout}>Συνέχεια ως επισκέπτης</button>
    {:else}<p role="status">Έλεγχος σύνδεσης…</p>{/if}
  </div>
{/if}

<style>
  .management-territory {display:flex;gap:.6rem;align-items:center;padding:.55rem .8rem;margin:0 0 .6rem;border:1px solid var(--lf-line);border-radius:6px;background:var(--lf-surface);color:var(--lf-text);}
  .management-territory span {display:grid;gap:.15rem;font-size:.85rem;}
  .management-territory small {color:var(--lf-muted);}

  .content-card { margin-bottom:16px; }
  .footvers-launch{display:grid;justify-items:center;gap:.625rem;max-width:32rem;margin:clamp(1rem,6vh,5rem) auto;text-align:center;padding:clamp(1rem,4vw,2.5rem)}
  .footvers-launch h1{margin:0;line-height:1}
  .footvers-launch p{margin:.5rem 0;max-width:34ch;line-height:1.55}
  .footvers-launch small{color:var(--lf-muted)}
  .footvers-launch a.primary,a.footvers-profile{display:inline-flex;justify-content:center;align-items:center;padding:.625rem 1rem;min-height:44px;font-weight:700;text-decoration:none;border-radius:var(--lf-radius);margin:0}
  a.footvers-profile{margin-bottom:1rem}
  .footvers-launch a,.footvers-launch button{width:100%;box-sizing:border-box}
  .content-card h1 { font-size:clamp(28px,4vw,40px); }
  .content-card h2 { font-size:clamp(22px,3vw,30px); }
  .development { min-height:170px; }
  .error { margin:0 0 16px; padding:10px 12px; border:1px solid #c26660; border-radius:8px; background:#44252a; color:#ffe4e1; overflow-wrap:anywhere; }
  button { min-height:44px; padding:8px 13px; border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-bg); color:var(--lf-text); font-weight:600; cursor:pointer; }
  button:hover:not(:disabled) { border-color:var(--lf-brand-edge); color:var(--lf-accent-bright); }
  .primary { margin:8px 8px 0 0; border-color:var(--lf-accent); background:var(--lf-accent); color:var(--lf-on-accent); }
  .primary:hover:not(:disabled) { background:var(--lf-accent-bright); color:var(--lf-on-accent); }
  .club-mobile-contact, .os-install-card { display:grid; gap:9px; }
  .club-mobile-contact h2, .club-mobile-contact p, .os-install-card h2 { margin:0; }
  .club-mobile-contact-links { display:flex; flex-wrap:wrap; gap:8px; }
  .club-mobile-contact-links p, .club-mobile-contact-links span { display:inline-flex; align-items:center; min-height:44px; padding:8px 12px; border:1px solid var(--lf-line); border-radius:8px; color:var(--lf-accent-bright); overflow-wrap:anywhere; }
  .more-workspace { margin-bottom:16px; gap:16px; }
  .directory-toolbar { display:flex; align-items:center; gap:10px; }
  .directory-search { display:grid; flex:1; min-width:0; max-width:560px; gap:8px; }
  .directory-search-label { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
  .directory-search-field { padding-inline-end:0; }
  .directory-search-field > :global(svg) { color:var(--lf-accent); }
  .directory-search-field input { border:0; padding:0 6px 0 0; border-radius:0; background:transparent; color:var(--lf-text); font:400 16px/1.4 var(--lf-body); }
  .directory-search-field input::-webkit-search-cancel-button { display:none; }
  .directory-search-field input::placeholder { color:var(--lf-muted); }
  .directory-search-field .directory-clear { display:grid; place-items:center; flex:none; min-width:44px; min-height:44px; margin-right:4px; padding:0; border:0; background:transparent; color:var(--lf-muted); }
  .directory-search-field .directory-clear:hover { color:var(--lf-text); background:var(--lf-elevated); }
  .directory-count { margin:0; flex:none; color:var(--lf-muted); font:600 14px/1.3 var(--lf-heading); }
  .more-links { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,288px),1fr)); align-items:start; gap:16px; }
  .directory-group { display:grid; min-width:0; gap:8px; align-content:start; }
  .directory-group h2 { margin:0; color:var(--lf-muted); font:700 14px/1.3 var(--lf-heading); }
  .directory-group > div { border-top:1px solid var(--lf-line); }
  .directory-group .directory-entry { display:grid; grid-template-columns:40px minmax(0,1fr) 18px; align-items:center; gap:10px; width:100%; min-height:66px; margin:0; padding:8px 4px; border:0; border-bottom:1px solid var(--lf-line); border-radius:0; background:transparent; color:var(--lf-text); text-align:start; }
  .directory-group .directory-entry:hover:not(:disabled) { background:var(--lf-surface); }
  .directory-icon { display:grid; place-items:center; width:40px; height:40px; border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-surface); color:var(--lf-accent); }
  .directory-entry-copy { display:grid; min-width:0; gap:4px; }
  .directory-entry-copy strong { font:700 var(--club-subheading-size, 1rem)/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .directory-entry-copy small { color:var(--lf-muted); font:400 12px/1.45 var(--lf-body); }
  .directory-entry > :global(svg) { color:var(--lf-muted); }
  .directory-entry:hover:not(:disabled) > :global(svg) { color:var(--lf-accent); }
  .directory-empty { grid-column:1/-1; display:grid; justify-items:start; gap:10px; padding:28px; border:1px dashed var(--lf-line); border-radius:8px; background:var(--lf-surface); }
  .directory-empty > :global(svg) { color:var(--lf-accent); }
  .directory-empty h2,.directory-empty p { margin:0; }
  .directory-empty p { color:var(--lf-muted); }
  .directory-empty button { margin-top:4px; }
  .more-account-actions { display:flex; align-items:center; justify-content:space-between; flex-wrap:wrap; gap:12px; padding-top:20px; border-top:1px solid var(--lf-line); }
  .more-account-actions button { display:inline-flex; align-items:center; gap:8px; }
  .more-account-actions button:last-child { color:var(--lf-muted); border-color:transparent; background:transparent; }
  .notification-columns,.notification-columns > div,.member-hub-columns,.member-hub-columns > div,.game-options { display:grid; gap:16px; min-width:0; align-items:start; }
  .notification-board :global(.actions-panel), .notification-board :global(.invitation-actions), .notification-board :global(.unread-actions) { margin:0; }
  .game-options {align-items:stretch}
  .game-options article {
    display:grid;grid-template-columns:auto minmax(0,1fr);grid-template-rows:auto 1fr;
    gap:10px 12px;align-items:center;border-block-start:3px solid var(--lf-brand-edge);
  }
  .game-options article:first-child {border-color:var(--lf-accent)}
  .game-options article :global(svg) {color:var(--lf-accent)}
  .game-options article h2 {margin:0;font:700 var(--lf-workspace-section)/1.2 var(--lf-heading)}
  .game-options article :is(p,button,a){grid-column:1/-1;margin:0}
  .game-options article p {align-self:start;line-height:1.5;font-size:15px;color:var(--lf-muted)}
  .game-options article :is(button,a){justify-content:center;min-height:46px;padding:10px 12px;border-radius:var(--lf-radius);font:600 16px/1.3 var(--lf-heading);text-align:center;white-space:normal}
  .game-options article a {border:1px solid var(--lf-line);text-decoration:none}
  .game-options article:focus-within {border-color:var(--lf-accent)}
  .workspace-link { display:inline-flex; align-items:center; gap:10px; min-height:44px; color:var(--lf-accent-bright); font-weight:700; }
  @media(min-width:730px) and (max-width:1023px), (min-width:1180px) {
    .notification-columns { grid-template-columns:minmax(0,1.3fr) minmax(0,1fr); }
    .member-hub-columns.player-hub { grid-template-columns:minmax(0,1.35fr) minmax(0,1fr); }
    .game-options { grid-template-columns:repeat(2,minmax(0,1fr)); }
  }
  @media(max-width:1023px) {
    .more-workspace { gap:10px; }
    .directory-toolbar { gap:8px; }
    .directory-count { font-size:13px; }
    .directory-search { max-width:none; }
    .more-links { grid-template-columns:minmax(0,1fr); gap:12px; }
    .directory-group > div { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; border:0; }
    .directory-group .directory-entry { display:flex; flex-direction:column; justify-content:center; gap:6px; min-height:82px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); text-align:center; }
    .directory-group .directory-entry:hover:not(:disabled) { background:var(--lf-elevated); border-color:var(--lf-brand-edge); }
    .directory-entry > :global(svg) { display:none; }
    .directory-icon { width:28px; height:28px; border:none; background:var(--lf-accent-wash); }
    .directory-entry-copy strong { font-size:15px; text-wrap:balance; }
    .directory-entry-copy small { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
    .directory-empty { padding:16px; }
    .more-account-actions { padding-top:10px; gap:8px; }
    .notification-columns,.notification-columns > div,.member-hub-columns,.member-hub-columns > div,.game-options { gap:10px; }
    .game-options article { gap:8px; }
    .game-options article p { font-size:14px; line-height:1.4; }
  }
  @media(min-width:380px) and (max-width:1023px) {
    .directory-group > div { grid-template-columns:repeat(3,minmax(0,1fr)); }
    .directory-group .directory-entry:last-child:nth-child(3n+1) { grid-column:1/-1; min-height:54px; flex-direction:row; justify-content:start; text-align:start; gap:10px; padding:8px 10px; }
    .directory-entry:last-child:nth-child(3n+1) .directory-entry-copy small { position:static; width:auto; height:auto; clip-path:none; }
    .directory-entry:last-child:nth-child(3n+1) > :global(svg) { display:block; margin-inline-start:auto; }
  }
  @media(min-width:730px) and (max-width:1023px) {
    .more-links { grid-template-columns:repeat(2,minmax(0,1fr)); }
  }
  .app-guide { margin-top:16px; }
  .app-guide :global(.setup) { border-color:var(--lf-line); background:var(--lf-surface); color:var(--lf-text); }
  .app-guide :global(.setup-eyebrow) { display:none; }
  .app-guide :global(.setup-count), .app-guide :global(.setup-verified) { color:var(--lf-accent-bright); }
  .app-guide :global(.setup-progress), .app-guide :global(.setup-desc) { color:var(--lf-muted); }
  .app-guide :global(.setup-primary), .app-guide :global(.setup-bar span) { border-color:var(--lf-accent); background:var(--lf-accent); color:var(--lf-on-accent); }
  .app-guide :global(.setup-toggle), .app-guide :global(.setup-secondary) { border-color:var(--lf-line); background:var(--lf-bg); color:var(--lf-text); }
  .app-guide :global(.setup-steps button.current) { border-color:var(--lf-brand-edge); background:var(--lf-elevated); }
  .app-guide :global(.number) { border-color:var(--lf-brand-edge); color:var(--lf-accent-bright); }
  .app-status { display:grid; align-content:center; justify-items:center; gap:12px; min-height:100dvh; padding:24px; }
  .app-status p { max-width:32rem; margin:0; text-align:center; }
  .chat-mode-tabs { display:flex; gap:12px; margin-bottom:14px; border-bottom:1px solid var(--lf-line); }
  .chat-mode-tabs button { min-width:min(42%,160px); border:0; border-bottom:3px solid transparent; border-radius:0; background:transparent; }
  @media(max-width:779px) { .chat-mode-tabs { display:none; } }
  .chat-mode-tabs button.current { border-bottom-color:var(--lf-accent); color:var(--lf-accent-bright); }
</style>
