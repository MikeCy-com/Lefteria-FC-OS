import {responseClock} from './footvers/world-clock.ts';
import {memberAthleticGoals} from './athletic-goals.ts';
import {readReel,readComment,readReelPage,readReelLike,reelUuid} from './fan-reels.ts';
import {readMatchBallot} from './fan-match-ballot.ts';
import { readPredictionBoard, readPredictionFixtures, validScore, type ScoreGuess } from './fan-predictions.ts';
import {combinedManagement,managementReady,managementOwner,managementPollOwners} from './management-scope.ts';
import { readGuardianOptions, readParentTeams, readParentTeamDetail, type TeamKind } from './parent-team.ts';
import {readPlayerTeams,readPlayerTeamDetail,type PlayerTeamDirectory,type PlayerTeamDetail,type PlayerTeamKind,type PlayerTeamSession} from './player-team.ts';
import { clubToday } from './calendar.ts';
import { verifiedGuardianChildProgress } from './parent-child-progress.ts';
import {networkId,networkOwner,networkPage,networkMail,type NetworkView,type NetworkAction} from './fan-community-network.ts';
import {fanPostId,readFanPost,readFanPostPage} from './fan-community-post.ts';
import {readFanCommunityProfile,readPrivateFanCover,type FanProfileChanges} from './fan-community-profile.ts';
import {topicKey} from './fan-social-text.ts';
import {readStories,readLiveSource,readShareFriends,readReceipt,type ReferenceKind,type StoryItem} from './fan-stories.ts';
import {activityFilters,readActivity,readActivityThread,readFanDay,readInterests,type ActivityFilter as FanActivityFilter,type TopicAction} from './fan-discovery.ts';
import {readFanSocialPost,readFanSocialPage,readFanTargetPage,readFanSocialComments,readFanSocialComment,readFanSocialMedia,
  readMentions,readFanChoices,socialViews,type FanChoices,fanSocialId,fanSocialFileError,fanAudiences,type FanAudience,type FanSocialView,type FanTargetKind} from './fan-social.ts';
import {readFanAdvertisementPage,fanAdImagePath,fanAdInteger} from './fan-advertisements.ts';
import { parseCoachTrainingAttendance } from './coach-training-attendance.ts';
import {parseGuardianLearningSummary,type GuardianLearningSummary} from './guardian-learning-summary.ts';
import {validTrainingEnrollment,type TrainingAccess} from './training-enrollment.ts';
import {ACADEMY_ADULT_PATHWAY,type AcademyAdultPathwayAccess} from './academy-adult-pathway.ts';
import {
  ACADEMY_REMINDER_PREFERENCE,ACADEMY_REMINDER_DISABLE,readAcademyReminderPreference,type AcademyReminderPreferenceAccess
} from './academy-reminder-preference.ts';
import {ACADEMY_AGE_PATHWAY,readAcademyPathwayStatus,type AcademyAgeSession} from './academy-age-pathway.ts';
import {ACADEMY_YOUTH_CONTINUATION_LOCALE_HEADER,ACADEMY_YOUTH_CONTINUATION_LOCALE_VERSION,ACADEMY_YOUTH_CONTINUATION_ROUTES,parseContinuationState,type AcademyYouthContinuationAccess} from './academy-youth-continuation.ts';
import {ACADEMY_YOUTH_LESSON_STATE,ACADEMY_YOUTH_LESSON_START,ACADEMY_YOUTH_LESSON_READ,
  ACADEMY_YOUTH_EXACT_REMINDERS,
  academyReminderPreference,youthExactReminderUnit,
  boundedYouthJSON,confirmYouthStart,validYouthLessonId,youthLessonState,
  type AcademyYouthLessonAccess} from './academy-youth-lesson.ts';
import {validTrainingPushQuietHours,validTrainingPushQuietHoursRequest,
  type TrainingPushQuietHours,type TrainingPushQuietHoursRequest} from './training-push-quiet-hours.ts';
import {validPassingGame,type PassingGameRequest,type PassingGameResult,type PassingSubmission} from './football-iq.ts';
import {validPassingHistory,type PassingHistory} from './football-iq-history.ts';
import {validPassingRecommendation,type PassingRecommendation} from './football-iq-recommendation.ts';
import {validPassingMaterial,validPassingMaterialAvailability,validMaterialAcknowledgment,acknowledgedFor,type PassingMaterial,type PassingMaterialAvailability,type MaterialAcknowledgment,type MaterialAcknowledgmentTarget} from './football-iq-material.ts';
import {validEducationalAchievements,type EducationalAchievements,type EducationCode} from './training-achievements.ts';
import {validEducationalCelebrations,type EducationalCelebrations} from './training-educational-celebrations.ts';
import {authorizedEducationalShareCard,type ShareCardFormat} from './training-achievement-share-card.ts';
import {validGuardianShareConsent,validGuardianEarnedBadges,type GuardianEarnedBadges,type GuardianShareConsent,type GuardianShareDecision} from './training-guardian-share.ts';
import {validSportingConsent,validSportingDecision,type SportingConsent,type SportingConsentDecision} from './sporting-publication.ts';
import {validTrainingDelivery,validTrainingAutoRelease,type TrainingAutoReleasePreference,type TrainingDeliveryRequest,type TrainingDelivery} from './training-delivery.ts';
import {validPersonalLessonSchedule,validPersonalLessonInbox,
  type PersonalLessonSchedule,type PersonalLessonInbox} from './learning-delivery.ts';
import { writable } from 'svelte/store';
import {validPotmBallot,validPotmMonth,validPotmPlayerId,validPotmMutationResult,potmCandidateOptions,
  type PotmBallot,type PotmBallotCandidate} from './potm-ballot.ts';
import {validReaders} from './chat-actions.ts';
import {validPlayerCoachFeedbackPage,type PlayerCoachFeedbackPage} from './coach-feedback.ts';
import {validPublishedHubPage,validPublishedHubNext,validPublishedHubCompletion,
  type PublishedHubPage,type PublishedHubNextPage,type PublishedHubCompletion} from './published-education.ts';
import {validPlayerClassroomPage,type PlayerClassroomPage} from './player-classrooms.ts';
import {validPlayerQuizPage,validPlayerQuizStart,validPlayerQuizAnswers,validPlayerQuizScore,
 type PlayerQuizPage,type PlayerQuizStart,type PlayerQuiz,type PlayerQuizAnswer,
 type PlayerQuizOrganization,type PlayerQuizScore} from './player-weekly-quiz.ts';
import {validFanHubPlans,validFanHubStatus,validFanHubCheckout,validFanHubLesson,
  validFanHubCompleted,validFanHubDeliverySchedule,validFanHubDeliveryInbox,
  type FanHubPlans,type FanHubDeliverySchedule,type FanHubDeliveryInbox,
  type FanHubOrganization,type FanHubTrack,
  type FanHubAudience,type FanHubStatus,type FanHubCheckout,
  type FanHubLessonPage,type FanHubLessonCompleted} from './fan-payabl.ts';

import {validCoachGoalPage,type CoachPlayerGoalPage,type CoachGoalOwner} from './coach-player-goals.ts';
import {validCoachFeedbackTargets,validCoachDraft,validCoachApproval,validCoachSend,
  validCoachText,type CoachFeedbackTargets,type CoachFeedbackTarget,
  type CoachFeedbackDraft,type CoachFeedbackApproved,type CoachFeedbackSent
} from './coach-feedback-composer.ts';
import {isTrainingClock,type TrainingClock,type TrainingClockCommand} from './coach-training-clock.ts';
import {validRotationClock,type ClockCommand,type RotationClock} from './rotation-clock.ts';
import {validMatchWorkspace,type MatchWorkspace,type MatchCommand} from './match-workspace.ts';
import {validCelebrationKeys,validMatchdayAwards,type MatchdayAwardsPage,validMatchday,validMatchdayWindow,validStaffMatchday,type Matchday,type MatchdayCommand,type MatchdayWindow,type StaffMatchday,type MatchdayReview} from './matchday.ts';
import {validActivityFilter,validActivityPage,type ActivityFilter,type NotificationActivityPage} from './notification-activity.ts';
import {validAppNotificationInbox,validNotificationUnreadSummary,type NotificationUnreadSummary,type AppNotificationInbox} from './notification-inbox.ts';
import {validDevicePushConfig,type DevicePushConfig} from './web-push.ts';
import {announcementAudienceAllows,validAnnouncementArchive,type AnnouncementArchivePage,validAppAnnouncementPage,validAppAnnouncementReactionSnapshot,
  validAppAnnouncementMedia,validAppAnnouncementMediaDownload,
  type AppAnnouncementPage,type AppAnnouncementReactionSnapshot,
  type AppAnnouncementMedia} from './app-announcements.ts';
import {validPrivateContact,validPrivateContacts,validPrivateContactsForRole,validPrivateConversation,validPrivateConversationForRole,validPrivateInboxForRole,
  validPrivateInbox,validPrivateMessage,validPrivatePage,validPrivateText,validUuid,
  type PrivateContact,type PrivateConversation,type PrivateMessage,type PrivatePage
} from './private-chat.ts';
import {validChatDirectory,validMessage,validPage,validRoom,validTextMessage,validReactionSnapshot,validGroupChatUnreadSummary,type GroupChatUnreadSummary,type GroupChatRoom,type GroupChatMessage,type GroupChatPage,type GroupChatReactionSnapshot} from './group-chat.ts';
import { createApiClient } from '../api/client.ts';
import type { components } from '../api/schema';
import { isMobileRole, type MobileRole } from './navigation.ts';
import type { FanRegistrationForm, MobileIdentityOption, MobileLoginStep, RememberDays } from './components/component-types.ts';
import type { MobileSessionStorage } from './session.ts';
import { calendarItemKey, isAvailabilityStatus, isCalendarDate, isCalendarKind, isCalendarMonth } from './calendar.ts';
import {canOpenPrivateChat,canStartPrivateChat,pendingFamilyInvitationCount,pendingPrivateInvitations} from './invitation-actions.ts';
import type { AvailabilityStatus, CalendarLoadStatus, MobileCalendar, MobileCalendarItem, MobileCalendarResponses } from './calendar.ts';

type User = components['schemas']['MobileUserDto'];
type Organization = components['schemas']['MobileOrganizationContextDto'];
type Verification = components['schemas']['MobileVerificationResult'];
type LoginResult = components['schemas']['MobileVerificationResultMobileLoginResult'];
type Family = components['schemas']['ParentFamilyResult'];
type ParentActiveDelegations = components['schemas']['ParentActiveDelegationsResult'];
type OutgoingInvitations = components['schemas']['ParentOutgoingInvitationsResult'];
type GuardianPermission = {
  id:string;player_id:string;organization_id:string;kind:'guardian';
  status:'granted';expires_at:null;recipient_hint:string;
};
type GuardianPermissionPage = {items:GuardianPermission[]};
const uuidPattern=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
function validGuardianPage(raw:unknown,children:Family['children']):raw is GuardianPermissionPage {
  if(!raw||typeof raw!=='object'||Array.isArray(raw)||!('items' in raw)||
    !Array.isArray(raw.items)||raw.items.length>100)return false;
  const ids=new Set<string>();
  return raw.items.every((v:unknown)=>{
    if(!v||typeof v!=='object'||Array.isArray(v))return false;
    const p=v as Record<string,unknown>;
    if(typeof p.id!=='string'||!uuidPattern.test(p.id)||ids.has(p.id))return false;
    ids.add(p.id);
    return p.kind==='guardian'&&
      p.status==='granted'&&
      typeof p.player_id==='string'&&
      typeof p.organization_id==='string'&&
      children.some(ch=>ch.id===p.player_id&&ch.organization_id===p.organization_id)&&
      p.expires_at===null&&
      typeof p.recipient_hint==='string'&&/^••••[0-9]{4}$/.test(p.recipient_hint);
  });
}

type RecipientInvitations = components['schemas']['RecipientPendingInvitationsResult'];
type DelegationAvailability = components['schemas']['FamilyDelegationAvailabilityDto'];
export type FavoriteTeam = Exclude<components['schemas']['MobileProfilePreferenceBody']['favorite_team'], undefined>;
export type MobileProfileUpdate = components['schemas']['MobileProfileUpdateBody'];
export type MobilePlayerOption = components['schemas']['MobilePlayerOptionDto'];
export type MobilePlayerOptionsStatus = 'idle' | 'loading' | 'ready' | 'error';
export const MAX_AVATAR_FILE_BYTES = 5 * 1024 * 1024;
export const AVATAR_FILE_TYPES = ['image/jpeg', 'image/png', 'image/webp', 'image/gif'] as const;

export function avatarFileError(file: File): string | null {
  if (!AVATAR_FILE_TYPES.some((type) => type === file.type)) return 'Επίλεξε φωτογραφία JPEG, PNG, WebP ή GIF.';
  if (file.size === 0) return 'Το αρχείο φωτογραφίας είναι κενό.';
  if (file.size > MAX_AVATAR_FILE_BYTES) return 'Η φωτογραφία πρέπει να είναι έως 5 MB.';
  return null;
}

export interface MobileAuthState {
  status: 'initializing' | 'anonymous' | 'authenticated' | 'unavailable';
  restoreDeferred?: boolean;
  busy: boolean;
  error: string | null;
  step: MobileLoginStep;
  phone: string;
  detectedRole: MobileRole | null;
  identities: readonly MobileIdentityOption[];
  user: User | null;
  availableRoles: readonly MobileRole[];
  organization: Organization | null;
  organizationError: string | null;
  playerOptions: readonly MobilePlayerOption[];
  playerOptionsStatus: MobilePlayerOptionsStatus;
  playerOptionsError: string | null;
  family: Family | null;
  familyStatus: 'idle' | 'loading' | 'ready' | 'error';
  familyError: string | null;
  activeFamilyDelegations: ParentActiveDelegations | null;
  activeFamilyStatus: 'idle' | 'loading' | 'ready' | 'error';
  activeFamilyError: string | null;
  familyRevokingPlayerId: string | null;
  familyRevokeError: string | null;
  familyRevokeSuccess: string | null;
  guardianPermissions: GuardianPermissionPage | null;
  guardianStatus: 'idle'|'loading'|'ready'|'error';
  guardianError: string | null;
  guardianPending: boolean;
  guardianRevokingId: string | null;
  outgoingInvitations: OutgoingInvitations | null;
  outgoingStatus: 'idle' | 'loading' | 'ready' | 'error';
  outgoingError: string | null;
  outgoingCancellingId: string | null;
  outgoingCancelError: string | null;
  recipientInvitations: RecipientInvitations | null;
  delegationAvailability: DelegationAvailability | null;
  delegationStatus: 'idle' | 'loading' | 'ready' | 'error';
  delegationError: string | null;
  delegatedCalendar: MobileCalendar | null;
  delegatedCalendarStatus: CalendarLoadStatus;
  delegatedCalendarError: string | null;
  delegatedCalendarLoadingMore: boolean;
  delegatedRespondingKey: string | null;
  delegatedRespondError: string | null;
  delegatedRespondSuccess: string | null;
  recipientStatus: 'idle' | 'loading' | 'ready' | 'error';
  recipientError: string | null;
  recipientDecliningId: string | null;
  recipientAcceptingId: string | null;
  recipientAcceptError: string | null;
  recipientAcceptSuccess: string | null;
  recipientDeclineError: string | null;
  calendar: MobileCalendar | null;
  calendarStatus: CalendarLoadStatus;
  calendarError: string | null;
  calendarLoadingMore: boolean;
  calendarResponses: MobileCalendarResponses | null;
  calendarResponsesKey: string | null;
  calendarResponsesStatus: CalendarLoadStatus;
  calendarResponsesError: string | null;
  calendarResponsesLoadingMore: boolean;
  resendAvailableAt: number;
}

class ApiFailure extends Error {
  readonly status: number;
  readonly code: string | null;
  constructor(status: number, message: string, code: string | null = null) { super(message); this.status = status; this.code = code; }
}

function responseData<T>(result: { data?: T; error?: unknown; response: Response }): T {
  if (result.data !== undefined && result.response.ok) return result.data;
  const error = result.error;
  const detail = error && typeof error === 'object' && 'detail' in error && typeof error.detail === 'string'
    ? error.detail : 'Η υπηρεσία δεν είναι διαθέσιμη. Δοκιμάστε ξανά.';
  const code = error && typeof error === 'object' && 'code' in error && typeof error.code === 'string' ? error.code : null;
  throw new ApiFailure(result.response.status, detail, code);
}

function validRoles(roles: readonly string[] | null | undefined): MobileRole[] {
  return [...new Set((roles ?? []).filter(isMobileRole))];
}

export const MOBILE_AUTH_CONTEXT = Symbol('mobile-auth-controller');

export function createMobileAuthController(options: {
  baseUrl: string;
  storage: MobileSessionStorage;
  footVers?: boolean;
  fetch?: typeof globalThis.fetch;
  now?: () => number;
}) {
  const api = createApiClient(options);
  const now = options.now ?? Date.now;
  let state: MobileAuthState = {
    status: 'initializing', busy: false, error: null, step: 'phone', phone: '',
    detectedRole: null, identities: [], user: null, availableRoles: [], organization: null,
    organizationError: null, playerOptions: [], playerOptionsStatus: 'idle', playerOptionsError: null,
    family: null, familyStatus: 'idle', familyError: null,
    activeFamilyDelegations: null, activeFamilyStatus: 'idle', activeFamilyError: null,
    familyRevokingPlayerId: null, familyRevokeError: null, familyRevokeSuccess: null,
    guardianPermissions:null,guardianStatus:'idle',guardianError:null,
    guardianPending:false,guardianRevokingId:null,
    outgoingInvitations: null, outgoingStatus: 'idle', outgoingError: null,
    outgoingCancellingId: null, outgoingCancelError: null,
    recipientInvitations: null, recipientStatus: 'idle', recipientError: null,
    delegationAvailability: null, delegationStatus: 'idle', delegationError: null,
    delegatedCalendar: null, delegatedCalendarStatus: 'idle',
    delegatedCalendarError: null, delegatedCalendarLoadingMore: false,
    delegatedRespondingKey: null, delegatedRespondError: null, delegatedRespondSuccess: null,
    recipientDecliningId: null, recipientDeclineError: null,
    recipientAcceptingId: null, recipientAcceptError: null, recipientAcceptSuccess: null,
    calendar: null, calendarStatus: 'idle', calendarError: null, calendarLoadingMore: false,
    calendarResponses: null, calendarResponsesKey: null, calendarResponsesStatus: 'idle',
    calendarResponsesError: null, calendarResponsesLoadingMore: false, resendAvailableAt: 0
  };
  const store = writable(state);
  let token: string | null = null;
  let restoring: AbortController | undefined;
  let pendingCode: string | null = null;
  let revision = 0;
  const verifiedPlayerChannels=new Map<string,{bearer:string|null;revision:number}>();
  // In-memory throttle only, scoped to the current authentication revision.
  // The database independently deduplicates per learner/week.
  let cohortSignalRevision=-1,cohortSignalAfter=0;
  let playerOptionsRevision = 0;
  let familyRevision = 0;
  // Reopening a child profile creates a new family session. Only share the
  // in-flight signal between sessions, never the consent or its receipt.
  const sportingDecisions = new Map<string,Promise<void>>();
  let activeFamilyRevision = 0;
  let outgoingRevision = 0;
  let guardianRevision = 0;
  let recipientRevision = 0;
  let delegationRevision = 0;
  let delegatedCalendarRevision = 0;
  let calendarRevision = 0;
  let calendarResponsesRevision = 0;

  function update(patch: Partial<MobileAuthState>) {
    state = { ...state, ...patch };
    store.set(state);
  }

  function clearPlayerOptions() {
    ++playerOptionsRevision;
    update({ playerOptions: [], playerOptionsStatus: 'idle', playerOptionsError: null });
  }

  function clearOutgoingInvitations() {
    ++outgoingRevision;
    update({ outgoingInvitations: null, outgoingStatus: 'idle', outgoingError: null,
      outgoingCancellingId: null, outgoingCancelError: null });
  }

  function clearDelegatedCalendar() {
    ++delegatedCalendarRevision;
    update({delegatedCalendar:null,delegatedCalendarStatus:'idle',
      delegatedCalendarError:null,delegatedCalendarLoadingMore:false,
      delegatedRespondingKey:null,delegatedRespondError:null,delegatedRespondSuccess:null});
  }

  function invalidateDelegation() {
    clearDelegatedCalendar();
    update({delegationAvailability:null,delegationStatus:'error',
      delegationError:'Η οικογενειακή πρόσβαση άλλαξε. Έλεγξε ξανά τη σύνδεση.'});
  }

  function clearRecipientInvitations() {
    clearDelegatedCalendar();
    ++recipientRevision;
    ++delegationRevision;
    update({ recipientInvitations: null, recipientStatus: 'idle', recipientError: null,
      recipientDecliningId: null, recipientDeclineError: null,
      recipientAcceptingId: null, recipientAcceptError: null, recipientAcceptSuccess: null,
      delegationAvailability: null, delegationStatus: 'idle', delegationError: null });
  }

  function clearFamily() {
    ++familyRevision;
    ++activeFamilyRevision;
    clearOutgoingInvitations();
    ++guardianRevision;
    update({guardianPermissions:null,guardianStatus:'idle',guardianError:null,
      guardianPending:false,guardianRevokingId:null});
    update({ family: null, familyStatus: 'idle', familyError: null,
      familyRevokingPlayerId: null, familyRevokeError: null, familyRevokeSuccess: null,
      activeFamilyDelegations: null, activeFamilyStatus: 'idle', activeFamilyError: null });
  }

  function clearCalendarResponses() {
    ++calendarResponsesRevision;
    update({ calendarResponses: null, calendarResponsesKey: null, calendarResponsesStatus: 'idle',
      calendarResponsesError: null, calendarResponsesLoadingMore: false });
  }

  function clearCalendar() {
    ++calendarRevision;
    clearCalendarResponses();
    update({ calendar: null, calendarStatus: 'idle', calendarError: null, calendarLoadingMore: false });
  }

  function denyCalendarAccess(error: ApiFailure) {
    clearFamily();
    // A current authorization denial invalidates earlier pages too: a child or
    // assignment may have been removed while another role grant remains active.
    clearCalendar();
    update({ calendarStatus: 'error', calendarError: error.message });
  }

  function anonymous(error: string | null = null, deferRestore = false) {
    verifiedPlayerChannels.clear();
    clearPlayerOptions();
    clearCalendar();
    clearFamily();
    clearRecipientInvitations();
    token = null;
    pendingCode = null;
    if (!deferRestore) options.storage.clear();
    update({ status: 'anonymous', restoreDeferred: deferRestore, user: null, availableRoles: [], organization: null,
      organizationError: null, identities: [], detectedRole: null, step: 'phone', error });
  }

  function endSession(error: string | null = null) {
    ++revision;
    anonymous(error);
    update({ busy: false });
  }

  function revokeCurrentRole(error: string) {
    ++revision;
    if (state.user) applyUser({ ...state.user, current_role_available: false });
    update({ busy: false, error });
  }

  function authorization() {
    if (!token) throw new ApiFailure(401, 'Απαιτείται σύνδεση.');
    return { Authorization: `Bearer ${token}` };
  }

  // Only the saved-session probe has a launch deadline. Race the whole
  // response (including its body) even if the transport ignores cancellation.
  async function restoreFootVers(headers: { Authorization: string }, deadline: number) {
    const remaining = deadline - performance.now();
    if (remaining <= 0) throw new Error('FootVers startup elapsed');
    const abort = restoring = new AbortController();
    const timer = setTimeout(() => abort.abort(), remaining);
    try {
      const result = await Promise.race([
        api.GET('/api/mobile/auth/me', { headers, signal: abort.signal, redirect: 'error' }),
        new Promise<never>((_, reject) => abort.signal.addEventListener('abort',
          () => reject(new Error('FootVers restore cancelled')), { once: true }))
      ]);
      // The timer task may be delayed while a tab is suspended. Never apply
      // a stale identity or clear a newer credential from another tab on 401.
      if (performance.now() >= deadline || options.storage.readToken() !== token)
        throw new Error('Stale FootVers restore');
      return result;
    } finally {
      clearTimeout(timer);
      if (restoring === abort) restoring = undefined;
    }
  }

  async function chatRequest(path:string,method:'GET'|'POST'|'PUT'|'DELETE'='GET',content?:unknown,requestHeaders?:Record<string,string>,responseType:'json'|'jpeg'|'empty'|'fan-image'|'fan-video'='json',signal?:AbortSignal):Promise<unknown> {
    const current=state.user;
    if(state.status!=='authenticated' || !current?.current_role_available || !token)
      throw new ApiFailure(401,'Απαιτείται ενεργή σύνδεση.');
    const sessionToken=token, opRevision=revision;
    const multipart=typeof FormData!=='undefined' && content instanceof FormData;
    const binary=typeof Blob!=='undefined' && content instanceof Blob;
    const reply=await (options.fetch??globalThis.fetch)(options.baseUrl+path,{
      method,cache:'no-store',signal,
      headers:{...(content===undefined||multipart?{}:{'Content-Type':binary?content.type.split(';')[0]:'application/json'}),...requestHeaders,...authorization()},
      ...(content===undefined?{}:multipart||binary?{body:content}:{body:JSON.stringify(content)})
    });
    // The network request and JSON stream can each resolve after a role,
    // account or token change. Check again *after* parsing; otherwise a
    // previously authorized payload could enter the new user's UI.
    const verifyActor=()=>{
      if(revision!==opRevision || token!==sessionToken ||
         state.user?.id!==current.id || state.user?.role!==current.role ||
         !state.user?.current_role_available)
        throw new ApiFailure(401,'Η συνεδρία άλλαξε. Ανανέωσε τα μηνύματα.');
    };
    verifyActor();
    if(!reply.ok){
      const payload:unknown=await reply.json().catch(()=>null);
      verifyActor();
      if(reply.status===401)endSession('Η συνεδρία έληξε.');
      const detail=payload&&typeof payload==='object'&&'detail' in payload&&
        typeof payload.detail==='string'?payload.detail:'Η υπηρεσία μηνυμάτων δεν είναι διαθέσιμη.';
      throw new ApiFailure(reply.status,detail);
    }
    if(responseType==='jpeg'){
      const image=await readPrivateFanCover(reply);
      verifyActor();
      return image;
    }
    if(responseType==='fan-image'||responseType==='fan-video'){
      const media=await readFanSocialMedia(reply,responseType==='fan-image'?'image':'video');
      verifyActor();
      return media;
    }
    if(responseType==='empty'){
      if(reply.status!==204)throw Error('Η διαγραφή δεν επιβεβαιώθηκε.');
      return null;
    }
    const payload:unknown=await reply.json();
    verifyActor();
    return payload;
  }
  function requirePollOwner(organization:'lefteria_fc'|'lefteria_fc_academy') {
    if (!state.user?.current_role_available || (state.user.role==='management' &&
        !managementPollOwners(state.organization).includes(organization)))
      throw new ApiFailure(403,'Η δημοσκόπηση δεν είναι διαθέσιμη για αυτόν τον λογαριασμό.');
  }
  type FootVersOptions={headers:{Authorization:string};redirect:'error';signal:AbortSignal;credentials:'omit'};
  // Keep sensitive editors scoped to this login, even across a same-account sign-in.
  function footVersSession(){
    const actor=state.user?.id,credential=token;
    const current=()=>!!options.footVers && !!actor && !!credential && token===credential &&
      state.status==='authenticated' && state.user?.id===actor && state.user.role==='fan' &&
      state.user.current_role_available;
    return current() ? current : null;
  }

  async function footVersRequest<T>(send:(o:FootVersOptions)=>Promise<{response:Response;data?:T;error?:unknown}>,signal?:AbortSignal):Promise<T>{
    requireCommunityFan();
    if(!options.footVers) throw Error('Η ενέργεια είναι διαθέσιμη μόνο στο FootVers.');
    const actor=state.user?.id,credential=token,operation=revision;
    const timeout=AbortSignal.timeout(14000);
    const result=await send({headers:authorization(),redirect:'error',credentials:'omit',
      signal:signal?AbortSignal.any([signal,timeout]):timeout});
    if (operation!==revision || credential!==token || state.user?.id!==actor || !state.user?.current_role_available)
      throw Error('Η σύνδεση άλλαξε.');
    if (result.response.status===401) endSession('Η σύνδεση έληξε.');
    if (result.response.status===403) throw Error('Η λειτουργία δεν είναι ενεργή ή το προφίλ σου δεν έχει δικαίωμα πρόσβασης.');
    if (result.response.status===409) throw Error('Κάτι άλλαξε. Έλεγξε ξανά τη σελίδα, την ώρα και την πρόσκληση.');
    if (result.response.status===429) throw Error('Περίμενε λίγο πριν δοκιμάσεις ξανά.');
    return responseData(result);
  }

  async function timedWorld<T>(send:(o:FootVersOptions & {cache:'no-store'})=>
    Promise<{response:Response;data?:T;error?:unknown}>,signal?:AbortSignal) {
    const sent=performance.now(),wall=Date.now();
    let date:string|null=null;
    const data=await footVersRequest(async options=>{
      const result=await send({...options,cache:'no-store'});
      date=result.response.headers.get('Date');
      return result;
    },signal);
    return {data,clock:responseClock(sent,wall,date)};
  }

  function requireCommunityFan(){
    if(state.user?.role!=='fan'||!state.user.current_role_available)throw new Error('Απαιτείται ενεργός λογαριασμός φιλάθλου.');
  }
  function chatRoomPath(room:GroupChatRoom):string {
    if(!validRoom(room))throw new Error('Invalid chat room.');
    return '/api/mobile/chat/groups/'+encodeURIComponent(room.organization_id)+'/'+encodeURIComponent(room.group_id)+'/messages';
  }

  function chatChannelQuery(room:GroupChatRoom, values:Record<string,string>={}) {
    if(!validRoom(room))throw new Error('Invalid chat room.');
    if(room.channel==='players'&&!['player','coach','management'].includes(state.user?.role??''))
      throw new Error('Player channel scope required.');
    return '?'+new URLSearchParams({...values,channel:room.channel??'shared'}).toString();
  }

  function rememberValid(value: RememberDays) {
    return value === null || value === 30 || value === 60 || value === 90;
  }

  function validateUser(user: User) {
    if (!user || !isMobileRole(user.role) || typeof user.id !== 'string' || !user.id.trim() ||
        typeof user.phone !== 'string' || !user.phone.trim() || typeof user.name !== 'string' || !user.name.trim() ||
        typeof user.current_role_available !== 'boolean') throw new Error('Invalid identity response');
  }

  function applyUser(user: User, behavior: { preserveOrganization?: boolean } = {}) {
    validateUser(user);
    if (options.footVers) {
      if (user.role !== 'fan') throw new Error('Invalid FootVers identity');
      user = { ...user, available_roles:user.current_role_available ? ['fan'] : [] };
    }
    const roles = validRoles(user.available_roles);
    if (!user.current_role_available || state.user?.id !== user.id || state.user?.role !== user.role || state.user?.phone !== user.phone) {
      verifiedPlayerChannels.clear();
      clearPlayerOptions();
      clearCalendar();
    }
    clearFamily();
    clearRecipientInvitations();
    update({ status: 'authenticated', restoreDeferred: false, user, availableRoles: roles, error: null,
      ...(behavior.preserveOrganization && user.current_role_available ? {} : { organization: null, organizationError: null }),
      identities: [], detectedRole: null, phone: user.phone });
    if (token) options.storage.write(token, roles);
  }

  function applyOwnProfile(user: User, original: User) {
    if (user.id !== original.id || user.role !== original.role || user.phone !== original.phone) {
      throw new Error('Invalid profile response identity');
    }
    applyUser(user, { preserveOrganization: true });
  }

  async function organizationContext(headers: { Authorization: string }, operationRevision: number) {
    try {
      const data = responseData(await api.GET('/api/mobile/management/workspace', { headers }));
      if (revision === operationRevision) update({ organization: data, organizationError: null });
    } catch (error) {
      if (revision !== operationRevision) return;
      if (error instanceof ApiFailure && error.status === 401) { anonymous(error.message); return; }
      update({ organization: null, organizationError: message(error) });
    }
  }

  function message(error: unknown) {
    return error instanceof ApiFailure ? error.message : 'Δεν ήταν δυνατή η επικοινωνία με την υπηρεσία. Δοκιμάστε ξανά.';
  }

  async function action(work: (operationRevision: number) => Promise<void>, authenticated = false,
    failureScope: 'general' | 'organization' = 'general'): Promise<boolean> {
    if (state.busy) return false;
    const operationRevision = ++revision;
    update({ busy: true, error: null });
    try {
      await work(operationRevision);
      return revision === operationRevision;
    } catch (error) {
      if (revision !== operationRevision) return false;
      if (authenticated && error instanceof ApiFailure && error.status === 401) anonymous(error.message);
      else if (authenticated && error instanceof ApiFailure && error.status === 403 && error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else {
        const detail = message(error);
        update({ error: detail, ...(failureScope === 'organization' ? { organizationError: detail } : {}) });
      }
      return false;
    } finally {
      if (revision === operationRevision) update({ busy: false });
    }
  }

  async function finishLogin(data: LoginResult, operationRevision: number) {
    if (revision !== operationRevision) return;
    if (!data || typeof data.token !== 'string' || !data.token.trim() || !isMobileRole(data.role) || !data.user ||
        data.user.role !== data.role || !Array.isArray(data.available_roles) || !data.available_roles.every(isMobileRole)) throw new Error('Invalid login response');
    validateUser(data.user);
    const roles = validRoles(data.available_roles);
    const userRoles = data.user.available_roles;
    if ((data.user.current_role_available && !roles.includes(data.role)) ||
        (userRoles !== undefined && (!Array.isArray(userRoles) || !userRoles.every(isMobileRole) ||
          validRoles(userRoles).length !== roles.length || roles.some((role) => !userRoles.includes(role))))) throw new Error('Invalid login roles');
    token = data.token;
    pendingCode = null;
    applyUser({ ...data.user, available_roles: roles });
    if (data.role === 'management' && data.user.current_role_available) await organizationContext(authorization(), operationRevision);
  }

  async function finishFootVersLogin(nextToken: string, operation: number) {
    if (!options.footVers || operation !== revision || !nextToken?.trim()) throw new Error('Invalid FootVers login');
    const headers = {Authorization:'Bearer ' + nextToken};
    const user = responseData(await api.GET('/api/mobile/auth/me',{headers,redirect:'error'}));
    if (operation !== revision) return;
    validateUser(user);
    if (user.role !== 'fan' || !user.current_role_available) throw new Error('Invalid FootVers identity');
    token = nextToken;
    pendingCode = null;
    applyUser(user);
  }

  async function verify(code: string, rememberDays: RememberDays, role?: MobileRole) {
    return action(async (operationRevision) => {
      if (!/^[0-9]{6}$/.test(code) || !rememberValid(rememberDays)) throw new Error('Invalid verification input');
      const body = { phone: state.phone, code, remember_days: rememberDays, ...(role ? { role } : {}) };
      if (options.footVers) {
        const grant = responseData(await api.POST('/api/mobile/footvers/verify-otp',
          {body:{...body, role:'fan'},redirect:'error'}));
        await finishFootVersLogin(grant.token,operationRevision);
        return;
      }
      const data: Verification = responseData(await api.POST('/api/mobile/auth/verify-otp', { body }));
      if (revision !== operationRevision) return;
      if ('multi_role' in data && data.multi_role === true && 'identities' in data) {
        const identities = data.identities.filter((identity): identity is MobileIdentityOption => isMobileRole(identity.role));
        if (!identities.length) throw new Error('Invalid identity response');
        pendingCode = code;
        update({ step: 'choose_role', identities, phone: data.phone, detectedRole: null });
      } else if ('token' in data && 'user' in data) {
        await finishLogin(data, operationRevision);
      } else throw new Error('Invalid verification response');
    });
  }

  function calendarIdentity() {
    const identity = state.user;
    if (state.status !== 'authenticated' || !identity?.current_role_available || identity.role === 'fan' ||
        (identity.role === 'management' && !managementReady(state.organization))) return null;
    return identity;
  }

  function calendarScopeCurrent(identity: User, sessionToken: string | null, organizationId: string | null | undefined) {
    return token === sessionToken && state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user.role === identity.role && state.user.phone === identity.phone && state.user.current_role_available &&
      (identity.role !== 'management' || state.organization?.organization_id === organizationId);
  }

  function validOffset(value: unknown, offset: number) {
    return value === null || (typeof value === 'number' && Number.isInteger(value) && value > offset);
  }

  function validCalendar(data: MobileCalendar, identity: User, month: string, playerId: string | undefined, offset: number) {
    if (!data || data.identity_id !== identity.id || data.role !== identity.role || data.month !== month ||
        typeof data.time_zone !== 'string' || !Array.isArray(data.players) || !Array.isArray(data.items) ||
        !validOffset(data.next_offset, offset)) return false;
    try { new Intl.DateTimeFormat('el-GR', { timeZone: data.time_zone }); } catch { return false; }
    const playerIds = new Set<string>();
    if (!data.players.every((player) => player && typeof player.id === 'string' && !!player.id.trim() &&
      typeof player.name === 'string' && typeof player.organization_id === 'string' && !!player.organization_id.trim() &&
      !playerIds.has(player.id) && !!playerIds.add(player.id))) return false;
    if (identity.role === 'parent' || identity.role === 'player') {
      if (playerId && data.selected_player_id !== playerId) return false;
      const selected = data.players.find((player) => player.id === data.selected_player_id);
      // An identity without any current player links may receive a verified empty calendar.
      if (!selected && (data.players.length > 0 || data.selected_player_id !== null || data.items.length > 0)) return false;
      if (selected && (selected.organization_id !== data.organization_id || (playerId && selected.id !== playerId))) return false;
      if (identity.role === 'player' && data.players.length > 1) return false;
    } else if (data.selected_player_id !== null || data.players.length !== 0) return false;
    if (identity.role === 'coach' && data.organization_id !== null) return false;
    if (identity.role === 'management' && data.organization_id !== state.organization?.organization_id) return false;
    if (data.organization_id !== null && (typeof data.organization_id !== 'string' || !data.organization_id.trim())) return false;
    const optionalText = ['start_time', 'starts_at', 'ends_at', 'arrival_time', 'location', 'location_url', 'description',
      'member_summary', 'session_journey', 'preparation', 'status', 'cancel_reason', 'content_status'] as const;
    return data.items.every((item) => item && typeof item.id === 'string' && !!item.id.trim() && isCalendarKind(item.kind) &&
      typeof item.event_type === 'string' && typeof item.organization_id === 'string' && !!item.organization_id.trim() &&
      (identity.role !== 'management' || managementOwner(state.organization,item.organization_id)) && (data.organization_id === null || item.organization_id === data.organization_id) && typeof item.title === 'string' &&
      isCalendarDate(item.date) && isCalendarDate(item.end_date) && item.end_date >= item.date &&
      item.date <= `${month}-31` && item.end_date >= `${month}-01` && typeof item.is_cancelled === 'boolean' &&
      optionalText.every((field) => item[field] == null || typeof item[field] === 'string') &&
      (item.duration_minutes == null || (typeof item.duration_minutes === 'number' && Number.isInteger(item.duration_minutes) && item.duration_minutes >= 0)) &&
      Array.isArray(item.responses) && item.responses.length <= 1 && item.responses.every((response) =>
        response && response.player_id === data.selected_player_id && isAvailabilityStatus(response.status) &&
        (response.updated_at == null || typeof response.updated_at === 'string')));
  }

  // The current query belongs to the confirmed response. A detail is not
  // a one-item month, and a first page must never replace expanded results.
  type CalendarRead = {kind:'month'} | {kind:'match'|'training'|'event'; id:string};
  type PassiveRead = { signal: AbortSignal; current: () => boolean };
  let calendarRead: CalendarRead | null = null;

  async function refreshCalendar(expected: MobileCalendar, signal: AbortSignal, idle: () => boolean) {
    const target = calendarRead;
    const previous = state.calendar;
    const responseRevision = calendarResponsesRevision;
    const current = () => !signal.aborted && !state.busy && !state.calendarLoadingMore &&
      state.calendar === previous && state.calendarStatus === 'ready' &&
      state.calendarResponsesStatus === 'idle' && responseRevision === calendarResponsesRevision && idle();
    if (!target || !previous || !current() || previous.identity_id !== expected.identity_id ||
        previous.role !== expected.role || previous.month !== expected.month ||
        previous.selected_player_id !== expected.selected_player_id ||
        previous.organization_id !== expected.organization_id) return false;
    const passive = {signal, current};
    const playerId = previous.selected_player_id ?? undefined;
    return target.kind === 'month'
      ? loadCalendar(previous.month, playerId, false, passive)
      : loadCalendarEvent(target.kind, target.id, previous.role === 'parent' ? playerId : undefined, passive);
  }

  function sameSelection(before: MobileCalendar | null, after: MobileCalendar) {
    return before && before.organization_id === after.organization_id &&
      before.selected_player_id === after.selected_player_id && before.time_zone === after.time_zone;
  }

  async function loadCalendar(month: string, playerId?: string, append = false, passive?: PassiveRead) {
    const identity = calendarIdentity();
    if (state.busy || !identity || !isCalendarMonth(month) || (playerId !== undefined && !playerId.trim())) return false;
    const previous = state.calendar;
    const offset = append ? previous?.next_offset : 0;
    if (append && (state.calendarLoadingMore || state.calendarStatus !== 'ready' || previous?.month !== month ||
        previous.selected_player_id !== (playerId ?? null) || offset == null)) return false;
    if (typeof offset !== 'number' || !Number.isInteger(offset) || offset < 0) return false;
    const operationRevision = passive ? calendarRevision : ++calendarRevision;
    const sessionToken = token;
    const organizationId = state.organization?.organization_id;
    const isCurrent = () => calendarRevision === operationRevision && calendarScopeCurrent(identity, sessionToken, organizationId) && (!passive || passive.current());
    if (!passive) clearCalendarResponses();
    if (!passive) update(append ? { calendarLoadingMore: true, calendarError: null }
      : { calendar: null, calendarStatus: 'loading', calendarError: null, calendarLoadingMore: false });
    try {
      const data = responseData(await api.GET('/api/mobile/calendar', { headers: authorization(), cache:'no-store', signal:passive?.signal,
        params: { query: { month, offset: String(offset), ...(playerId ? { player_id: playerId } : {}) } } }));
      if (!isCurrent()) return false;
      if (!validCalendar(data, identity, month, playerId, offset) || ((append || passive) && !sameSelection(previous, data))) {
        throw new Error('Invalid calendar response');
      }
      const items = new Map<string, MobileCalendarItem>();
      for (const item of [...(append ? previous?.items ?? [] : []), ...data.items]) items.set(calendarItemKey(item), item);
      calendarRead = append ? null : {kind:'month'};
      update({ calendar: { ...data, items: [...items.values()] }, calendarStatus: 'ready', calendarError: null, calendarLoadingMore: false });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 && error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else if (error instanceof ApiFailure && error.status === 403) denyCalendarAccess(error);
      else update({ calendar: append ? previous : null, calendarStatus: append ? 'ready' : 'error', calendarError: message(error), calendarLoadingMore: false });
      return false;
    }
  }

  async function loadCalendarEvent(kind: 'match' | 'training' | 'event', eventId: string, playerId?: string, passive?: PassiveRead) {
    const identity = calendarIdentity();
    if (state.busy || !identity || !/^[A-Za-z0-9_-]{1,128}$/.test(eventId) ||
        (playerId !== undefined && (identity.role !== 'parent' || !/^[A-Za-z0-9_-]{1,128}$/.test(playerId)))) return false;
    const operationRevision = passive ? calendarRevision : ++calendarRevision;
    const sessionToken = token;
    const organizationId = state.organization?.organization_id;
    const isCurrent = () => calendarRevision === operationRevision &&
      calendarScopeCurrent(identity, sessionToken, organizationId) && (!passive || passive.current());
    if (!passive) clearCalendarResponses();
    if (!passive) update({ calendar: null, calendarStatus: 'loading', calendarError: null, calendarLoadingMore: false });
    try {
      const result = responseData(await api.GET('/api/mobile/calendar/{event_type}/{event_id}', {
        headers: authorization(), cache:'no-store', signal:passive?.signal,
        params: { path: { event_type: kind, event_id: eventId },
          query: playerId ? { player_id: playerId } : {} }
      }));
      if (!isCurrent()) return false;
      const month = result.item?.date?.slice(0, 7) ?? '';
      const data: MobileCalendar = {
        identity_id: result.identity_id,
        role: result.role as MobileCalendar['role'],
        month,
        time_zone: result.time_zone,
        // Coach calendars are deliberately cross-organization and keep a null
        // selected organization; the event itself still carries its owner.
        organization_id: identity.role === 'coach' || identity.role==='management' && combinedManagement(state.organization) ? null : result.organization_id,
        selected_player_id: result.selected_player_id,
        players: result.players,
        items: [result.item],
        next_offset: null
      };
      if (!validCalendar(data, identity, month, playerId, 0) ||
          result.item.id !== eventId || result.item.kind !== kind ||
          (passive && (!sameSelection(state.calendar, data) || state.calendar?.items[0]?.organization_id !== result.item.organization_id)) ||
          (identity.role === 'management' && (!managementOwner(state.organization,result.organization_id) || result.item.organization_id!==result.organization_id))) {
        throw new Error('Unverified calendar event response');
      }
      calendarRead = {kind, id:eventId};
      update({ calendar: data, calendarStatus: 'ready', calendarError: null, calendarLoadingMore: false });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 && error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else if (error instanceof ApiFailure && error.status === 403) denyCalendarAccess(error);
      else update({ calendar:null, calendarStatus: 'error', calendarError: message(error), calendarLoadingMore: false });
      return false;
    }
  }

  async function loadCalendarResponses(item: MobileCalendarItem, append = false) {
    const identity = calendarIdentity();
    const key = calendarItemKey(item);
    const currentItem = state.calendar?.items.find((candidate) => calendarItemKey(candidate) === key);
    if (state.busy || !identity || (identity.role !== 'coach' && identity.role !== 'management') ||
        state.calendarStatus !== 'ready' || !currentItem) return false;
    const previous = state.calendarResponses;
    const offset = append ? previous?.next_offset : 0;
    if (append && (state.calendarResponsesLoadingMore || state.calendarResponsesStatus !== 'ready' ||
        state.calendarResponsesKey !== key || offset == null)) return false;
    if (typeof offset !== 'number' || !Number.isInteger(offset) || offset < 0 || offset > 100000) return false;
    const operationRevision = ++calendarResponsesRevision;
    const monthRevision = calendarRevision;
    const sessionToken = token;
    const organizationId = state.organization?.organization_id;
    const isCurrent = () => operationRevision === calendarResponsesRevision && monthRevision === calendarRevision &&
      calendarScopeCurrent(identity, sessionToken, organizationId);
    update(append ? { calendarResponsesLoadingMore: true, calendarResponsesError: null }
      : { calendarResponses: null, calendarResponsesKey: key, calendarResponsesStatus: 'loading', calendarResponsesError: null, calendarResponsesLoadingMore: false });
    try {
      const data = responseData(await api.GET('/api/mobile/calendar/{event_type}/{event_id}/responses', { headers: authorization(),
        params: { path: { event_id: currentItem.id, event_type: currentItem.kind }, query: { offset: String(offset) } } }));
      if (!isCurrent()) return false;
      if (!data || data.event_id !== currentItem.id || data.event_type !== currentItem.kind ||
          data.organization_id !== currentItem.organization_id || !validOffset(data.next_offset, offset) ||
          (data.next_offset !== null && (typeof data.next_offset !== 'number' || data.next_offset > 100000 || data.next_offset !== offset + 200)) ||
          !Array.isArray(data.players) || data.players.length > 200 ||
          new Set(data.players.map(player => player?.id)).size !== data.players.length || !data.players.every((player) => player && typeof player.id === 'string' && !!player.id.trim() &&
            typeof player.name === 'string' && typeof player.number === 'number' && Number.isInteger(player.number) &&
            typeof player.position === 'string' && (player.image_url == null || typeof player.image_url === 'string') &&
            (player.status === null || player.status === 'no_response' || isAvailabilityStatus(player.status)) &&
            (player.updated_at == null || typeof player.updated_at === 'string'))) {
        throw new Error('Invalid calendar replies');
      }
      const players = new Map([...(append ? previous?.players ?? [] : []), ...data.players].map((player) => [player.id, player]));
      update({ calendarResponses: { ...data, players: [...players.values()] }, calendarResponsesStatus: 'ready',
        calendarResponsesError: null, calendarResponsesLoadingMore: false });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 && error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else if (error instanceof ApiFailure && error.status === 403) denyCalendarAccess(error);
      else if (append && error instanceof ApiFailure && error.status === 503)
        update({ calendarResponsesStatus: 'ready', calendarResponsesError: message(error), calendarResponsesLoadingMore: false });
      else update({ calendarResponses: null, calendarResponsesStatus: 'error', calendarResponsesError: message(error), calendarResponsesLoadingMore: false });
      return false;
    }
  }

  async function loadFamily() {
    const identity = state.user;
    if (state.busy || state.familyStatus === 'loading' || state.guardianPending ||
        state.guardianRevokingId || state.familyRevokingPlayerId || state.outgoingCancellingId || state.status !== 'authenticated' ||
        !identity?.current_role_available || identity.role !== 'parent' || !token) return false;
    // A different set of children invalidates all three dependent permission lists.
    clearFamily();
    const operationRevision = familyRevision;
    const bearer = token;
    const isCurrent = () => familyRevision === operationRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'parent' &&
      state.user.current_role_available;
    update({ family: null, familyStatus: 'loading', familyError: null });
    try {
      const data = responseData(await api.GET('/api/mobile/family', { headers: authorization() }));
      if (!isCurrent()) return false;
      const ids = new Set<string>();
      if (!data || !Array.isArray(data.children) || data.children.length > 100 ||
          !data.children.every((child) => child && typeof child.id === 'string' &&
            child.id.length > 0 && child.id.length <= 128 && !ids.has(child.id) && !!ids.add(child.id) &&
            typeof child.name === 'string' && child.name.length > 0 && child.name.length <= 200 &&
            (child.organization_id === 'lefteria_fc' || child.organization_id === 'lefteria_fc_academy') &&
            (child.team_type === 'First Team' || child.team_type === 'Academy') &&
            (child.team_id === null || typeof child.team_id === 'string') &&
            Array.isArray(child.academy_group_ids) && child.academy_group_ids.length <= 100 &&
            child.academy_group_ids.every((group) => typeof group === 'string' && group.length > 0 && group.length <= 128))) {
        throw new Error('Invalid family response');
      }
      update({ family: data, familyStatus: 'ready', familyError: null });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 && error.code === 'account_unavailable')
        revokeCurrentRole(error.message);
      else update({ family: null, familyStatus: 'error', familyError: message(error) });
      return false;
    }
  }

  async function loadActiveFamilyDelegations() {
    const identity = state.user;
    const family = state.family;
    if (state.busy || state.activeFamilyStatus === 'loading' ||
        state.status !== 'authenticated' || !identity?.current_role_available ||
        identity.role !== 'parent' || !token || !family || state.familyStatus !== 'ready') return false;
    const operationRevision = ++activeFamilyRevision;
    const linkedRevision = familyRevision;
    const bearer = token;
    const isCurrent = () => activeFamilyRevision === operationRevision &&
      familyRevision === linkedRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'parent' &&
      state.user.current_role_available && state.family === family;
    update({activeFamilyDelegations:null,activeFamilyStatus:'loading',activeFamilyError:null});
    try {
      const data=responseData(await api.GET('/api/mobile/family/active-children',
        {headers:authorization()}));
      if (!isCurrent()) return false;
      const allowed=new Map(family.children.map(child=>[child.id,child.organization_id]));
      const seen=new Set<string>();
      if (!data || !Array.isArray(data.items) || data.items.length>100 ||
          !data.items.every(item=>item && typeof item.player_id==='string' &&
            allowed.get(item.player_id)===item.organization_id &&
            !seen.has(item.player_id) && !!seen.add(item.player_id)))
        throw new Error('Invalid active delegation response');
      const items=data.items.map(item=>({player_id:item.player_id,organization_id:item.organization_id}));
      update({activeFamilyDelegations:{items},activeFamilyStatus:'ready',activeFamilyError:null});
      return true;
    } catch(error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status===401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status===403 &&
          error.code==='account_unavailable') revokeCurrentRole(error.message);
      else update({activeFamilyDelegations:null,activeFamilyStatus:'error',activeFamilyError:message(error)});
      return false;
    }
  }

  async function revokeFamilyDelegation(playerId: string) {
    const identity = state.user;
    const family = state.family;
    if (state.status !== 'authenticated' || !identity?.current_role_available ||
        identity.role !== 'parent' || !token || state.busy || state.familyRevokingPlayerId ||
        state.familyStatus !== 'ready' || !family || state.activeFamilyStatus !== 'ready' ||
        !state.activeFamilyDelegations?.items.some(item=>item.player_id===playerId &&
          family.children.some(child=>child.id===item.player_id &&
            child.organization_id===item.organization_id))) return false;
    const operationRevision = familyRevision;
    const bearer = token;
    const isCurrent = () => familyRevision === operationRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'parent' &&
      state.user.current_role_available && state.family === family;
    update({ familyRevokingPlayerId: playerId, familyRevokeError: null,
      familyRevokeSuccess: null });
    try {
      const result = responseData(await api.POST('/api/mobile/family/children/{playerId}/revoke', {
        headers: authorization(), params: {path: {playerId}}
      }));
      if (!isCurrent()) return false;
      if (!result || result.ok !== true) throw new Error('Invalid revocation response');
      update({familyRevokingPlayerId: null,
        activeFamilyDelegations: state.activeFamilyDelegations ? {
          items:state.activeFamilyDelegations.items.filter(item=>item.player_id!==playerId)
        } : null,
        familyRevokeSuccess: 'Η οικογενειακή πρόσβαση ανακλήθηκε.',familyRevokeError: null});
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 &&
          error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else if (error instanceof ApiFailure && error.status === 403) {
        clearFamily();
        update({familyRevokeError: 'Η σύνδεση γονέα άλλαξε. Ανανέωσε τα στοιχεία.'});
      } else update({familyRevokingPlayerId: null,
        familyRevokeError: error instanceof ApiFailure && error.status === 404
          ? 'Δεν υπάρχει ενεργή οικογενειακή πρόσβαση για ανάκληση.' : message(error)});
      return false;
    }
  }

  async function loadGuardianPermissions() {
    const identity=state.user,family=state.family;
    if(state.status!=='authenticated'||!identity?.current_role_available||
      identity.role!=='parent'||!token||state.familyStatus!=='ready'||!family||
      state.guardianStatus==='loading')return false;
    const op=++guardianRevision;
    const current=()=>op===guardianRevision&&state.user?.id===identity.id&&
      state.user?.role==='parent'&&state.family===family&&state.status==='authenticated';
    update({guardianPermissions:null,guardianStatus:'loading',guardianError:null});
    try{
      const raw=await chatRequest('/api/mobile/family/guardian-permissions');
      if(!current())return false;
      if(!validGuardianPage(raw,family.children))throw Error('Μη έγκυρα δικαιώματα οικογένειας.');
      update({guardianPermissions:raw,guardianStatus:'ready',guardianError:null});
      return true;
    }catch(e){
      if(current())update({guardianPermissions:null,guardianStatus:'error',guardianError:message(e)});
      return false;
    }
  }

  async function createFamilyPermission(playerId:string,kind:'player'|'guardian',
    phone:string,requestId:string) {
    const identity=state.user,family=state.family;
    if(state.status!=='authenticated'||identity?.role!=='parent'||
      !identity.current_role_available||!family||state.familyStatus!=='ready'||
      !family.children.some(ch=>ch.id===playerId)||!uuidPattern.test(requestId)||
      !/^\+?[0-9 ()-]{8,24}$/.test(phone)||state.guardianPending)return false;
    const op=guardianRevision,linked=familyRevision;
    const current=()=>op===guardianRevision&&linked===familyRevision&&
      state.user?.id===identity.id&&state.family===family&&state.status==='authenticated';
    update({guardianPending:true,guardianError:null});
    try{
      const path='/api/mobile/family/children/'+encodeURIComponent(playerId)+
        (kind==='guardian'?'/guardian-permissions':'/invitations');
      const raw=await chatRequest(path,'POST',kind==='guardian'?
        {phone,request_id:requestId}:{phone});
      if(!current())return false;
      if(!raw||typeof raw!=='object'||!('id' in raw)||
        typeof raw.id!=='string'||!uuidPattern.test(raw.id)||
        !('status' in raw)||raw.status!==(kind==='guardian'?'granted':'pending')||
        (kind==='guardian'&&raw.id!==requestId))
        throw Error('Η καταχώριση της άδειας δεν επαληθεύτηκε.');
      update({guardianPending:false});
      if(kind==='guardian')await loadGuardianPermissions();
      else await loadOutgoingInvitations();
      return true;
    }catch(e){
      if(current())update({guardianPending:false,guardianError:message(e)});
      return false;
    }
  }

  async function createManyGuardianPermissions(
    children:Array<{player_id:string;request_id:string}>,phone:string) {
    const identity=state.user,family=state.family;
    if(state.status!=='authenticated'||identity?.role!=='parent'||
      !identity.current_role_available||!family||state.familyStatus!=='ready'||
      children.length<2||children.length>100||
      new Set(children.map(x=>x.player_id)).size!==children.length||
      new Set(children.map(x=>x.request_id)).size!==children.length||
      children.some(child=>!uuidPattern.test(child.request_id)||
        !family.children.some(linked=>linked.id===child.player_id))||
      !/^\\+?[0-9 ()-]{8,24}$/.test(phone)||state.guardianPending)return false;
    const op=guardianRevision,linked=familyRevision,bearer=token;
    const current=()=>op===guardianRevision&&linked===familyRevision&&
      token===bearer&&state.user?.id===identity.id&&
      state.family===family&&state.status==='authenticated';
    update({guardianPending:true,guardianError:null});
    try{
      const raw=await chatRequest('/api/mobile/family/guardian-permissions/bulk',
        'POST',{phone,children});
      if(!current())return false;
      if(!raw||typeof raw!=='object'||!('items' in raw)||
        !Array.isArray(raw.items)||raw.items.length!==children.length||
        raw.items.some((v:unknown,i:number)=>{
          if(!v||typeof v!=='object')return true;
          const item=v as Record<string,unknown>;
          return item.status!=='granted'||item.kind!=='guardian'||
            item.player_id!==children[i].player_id||
            item.id!==children[i].request_id;
        }))throw Error('Δεν επαληθεύτηκε η καταχώριση για όλα τα παιδιά.');
      update({guardianPending:false});
      await loadGuardianPermissions();
      return true;
    }catch(e){
      if(current())update({guardianPending:false,guardianError:message(e)});
      return false;
    }
  }

  async function revokeGuardianPermission(id:string) {
    const identity=state.user,family=state.family,listed=state.guardianPermissions;
    if(state.status!=='authenticated'||identity?.role!=='parent'||
      !identity.current_role_available||!family||!listed||
      !uuidPattern.test(id)||!listed.items.some(p=>p.id===id)||
      state.guardianPending||state.guardianRevokingId)return false;
    const op=guardianRevision;
    const current=()=>op===guardianRevision&&state.user?.id===identity.id&&
      state.family===family&&state.status==='authenticated';
    update({guardianRevokingId:id,guardianError:null});
    try{
      const raw=await chatRequest('/api/mobile/family/guardian-permissions/'+
        encodeURIComponent(id)+'/revoke','POST');
      if(!current())return false;
      if(!raw||typeof raw!=='object'||!('ok' in raw)||raw.ok!==true)
        throw Error('Η ανάκληση δεν επαληθεύτηκε.');
      update({guardianRevokingId:null,guardianPermissions:{
        items:listed.items.filter(p=>p.id!==id)}});
      return true;
    }catch(e){
      if(current())update({guardianRevokingId:null,guardianError:message(e)});
      return false;
    }
  }

  async function loadOutgoingInvitations() {
    const identity = state.user;
    const family = state.family;
    if (state.busy || state.outgoingStatus === 'loading' ||
        state.status !== 'authenticated' || !identity?.current_role_available ||
        identity.role !== 'parent' || !token || state.familyStatus !== 'ready' || !family) return false;
    const operationRevision = ++outgoingRevision;
    const linkedRevision = familyRevision;
    const bearer = token;
    const isCurrent = () => outgoingRevision === operationRevision &&
      familyRevision === linkedRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'parent' &&
      state.user.current_role_available && state.familyStatus === 'ready' &&
      state.family === family;
    update({ outgoingInvitations: null, outgoingStatus: 'loading', outgoingError: null });
    try {
      const data = responseData(await api.GET('/api/mobile/family/outgoing-invitations',
        { headers: authorization() }));
      if (!isCurrent()) return false;
      const byChild = new Map(family.children.map(child => [child.id, child.organization_id]));
      const seenInvitations = new Set<string>();
      const seenChildren = new Set<string>();
      const now = Date.now();
      if (!data || !Array.isArray(data.items) || data.items.length > 100 ||
          !data.items.every((item) =>
            item && typeof item.id === 'string' &&
            /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(item.id) &&
            !seenInvitations.has(item.id) && !!seenInvitations.add(item.id) &&
            typeof item.player_id === 'string' && !seenChildren.has(item.player_id) &&
            !!seenChildren.add(item.player_id) &&
            typeof item.organization_id === 'string' &&
            byChild.get(item.player_id) === item.organization_id &&
            item.status === 'pending' &&
            typeof item.created_at === 'string' && Number.isFinite(Date.parse(item.created_at)) &&
            typeof item.expires_at === 'string' && Number.isFinite(Date.parse(item.expires_at)) &&
            Date.parse(item.expires_at) > Date.parse(item.created_at) &&
            Date.parse(item.expires_at) > now)) throw new Error('Invalid outgoing invitation response');
      update({ outgoingInvitations: data, outgoingStatus: 'ready', outgoingError: null });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 && error.code === 'account_unavailable')
        revokeCurrentRole(error.message);
      else update({ outgoingInvitations: null, outgoingStatus: 'error', outgoingError: message(error) });
      return false;
    }
  }

  async function cancelOutgoingInvitation(invitationId: string) {
    const identity = state.user;
    const family = state.family;
    const outbox = state.outgoingInvitations;
    if (!identity || state.status !== 'authenticated' || !identity.current_role_available ||
        identity.role !== 'parent' || !token || state.busy || state.outgoingCancellingId ||
        state.familyStatus !== 'ready' || !family || state.outgoingStatus !== 'ready' || !outbox ||
        !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(invitationId))
      return false;
    const invite = outbox.items.find(item => item.id === invitationId &&
      family.children.some(child => child.id === item.player_id &&
        child.organization_id === item.organization_id));
    if (!invite) return false;

    const operationRevision = ++outgoingRevision;
    const linkedRevision = familyRevision;
    const bearer = token;
    const isCurrent = () => outgoingRevision === operationRevision &&
      familyRevision === linkedRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'parent' &&
      state.user.current_role_available && state.family === family;
    update({ outgoingCancellingId: invitationId, outgoingCancelError: null });
    try {
      const result = responseData(await api.POST('/api/mobile/family/invitations/{invitationId}/cancel', {
        headers: authorization(), params: {path: {invitationId}}
      }));
      if (!isCurrent()) return false;
      if (!result || result.ok !== true) throw new Error('Invalid cancellation response');
      update({ outgoingInvitations: {items: outbox.items.filter(item => item.id !== invitationId)},
        outgoingCancellingId: null, outgoingCancelError: null });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 &&
          error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else if (error instanceof ApiFailure && (error.status === 403 || error.status === 404)) {
        clearFamily();
        update({ outgoingCancelError: 'Η οικογενειακή σύνδεση άλλαξε. Ανανέωσε τα στοιχεία.' });
      }
      else update({ outgoingCancellingId: null, outgoingCancelError: message(error) });
      return false;
    }
  }

  async function loadDelegationAvailability() {
    const identity = state.user;
    if (state.busy || state.delegationStatus === 'loading' ||
        state.status !== 'authenticated' || !identity?.current_role_available ||
        identity.role !== 'fan' || !token) return false;
    const operationRevision = ++delegationRevision;
    const bearer = token;
    const isCurrent = () => delegationRevision === operationRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'fan' &&
      state.user.current_role_available;
    // A status refresh invalidates previously displayed private child data
    // until the current grant is verified again by the server.
    clearDelegatedCalendar();
    update({ delegationAvailability: null, delegationStatus: 'loading', delegationError: null });
    try {
      const data = responseData(await api.GET('/api/mobile/family/active-delegation',
        { headers: authorization() }));
      if (!isCurrent()) return false;
      if (!data || typeof data.has_active_delegation !== 'boolean')
        throw new Error('Invalid recipient delegation status');
      // Whitelist the sole public field; never retain unexpected player,
      // guardian, grant, or phone information returned by a faulty server.
      if (!data.has_active_delegation) clearDelegatedCalendar();
      update({ delegationAvailability: {has_active_delegation: data.has_active_delegation},
        delegationStatus: 'ready', delegationError: null });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 &&
          error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else update({ delegationAvailability: null, delegationStatus: 'error',
        delegationError: message(error) });
      return false;
    }
  }

  // The fan can read and respond only for the athlete in the current grant.
  async function loadDelegatedCalendar(month: string, append = false) {
    const identity=state.user;
    const grant=state.delegationAvailability;
    const previous=state.delegatedCalendar;
    if (state.busy || state.delegatedRespondingKey || state.delegatedCalendarStatus==='loading' ||
        state.delegatedCalendarLoadingMore || !isCalendarMonth(month) ||
        state.status!=='authenticated' || !identity?.current_role_available ||
        identity.role!=='fan' || !token || state.delegationStatus!=='ready' ||
        !grant?.has_active_delegation ||
        (append && (!previous || previous.month!==month || previous.next_offset===null))) return false;
    const operationRevision=++delegatedCalendarRevision;
    const bearer=token;
    const offset=append ? Number(previous!.next_offset) : 0;
    if (!Number.isSafeInteger(offset) || offset<0 || offset>100000) return false;
    const isCurrent=()=>delegatedCalendarRevision===operationRevision && token===bearer &&
      state.status==='authenticated' && state.user?.id===identity.id &&
      state.user?.phone===identity.phone && state.user?.role==='fan' &&
      state.user.current_role_available && state.delegationAvailability===grant &&
      state.delegationStatus==='ready';
    update(append?{delegatedCalendarLoadingMore:true,delegatedCalendarError:null}:
      {delegatedCalendar:null,delegatedCalendarStatus:'loading',delegatedCalendarError:null,
        ...(previous?.month===month?{}:{delegatedRespondError:null,delegatedRespondSuccess:null})});
    let receivedPage=false;
    try {
      const data=responseData(await api.GET('/api/mobile/family/calendar',{
        headers:authorization(),params:{query:{month,offset:String(offset)}}
      }));
      if (!isCurrent()) return false;
      receivedPage=true;
      const child=data?.players?.[0];
      // An active grant can be replaced while paging or reloading after an RSVP.
      // Never associate the previous events with a different athlete or club.
      if (!data || data.identity_id!==identity.id || data.role!=='fan' || data.month!==month ||
          (previous && (previous.selected_player_id!==data.selected_player_id ||
            previous.organization_id!==data.organization_id)) ||
          typeof data.time_zone!=='string' || !data.time_zone.trim() ||
          !Array.isArray(data.players) || data.players.length!==1 ||
          !child || typeof child.id!=='string' || !child.id.trim() || typeof child.name!=='string' ||
          (data.organization_id!=='lefteria_fc' && data.organization_id!=='lefteria_fc_academy') ||
          child.organization_id!==data.organization_id ||
          data.selected_player_id!==child.id || !Array.isArray(data.items) ||
          data.items.length>200 ||
          (data.next_offset!==null && (typeof data.next_offset!=='number' ||
            !Number.isSafeInteger(data.next_offset) || data.next_offset<=offset || data.next_offset>100000)) ||
          !data.items.every(item=>item && typeof item.id==='string' && !!item.id.trim() &&
            isCalendarKind(item.kind) && typeof item.is_cancelled==='boolean' &&
            [item.start_time,item.location,item.location_url,item.member_summary,item.preparation]
              .every(value=>value==null||typeof value==='string') &&
            isCalendarDate(item.date) && isCalendarDate(item.end_date) &&
            item.end_date>=item.date && item.date<=month+'-31' && item.end_date>=month+'-01' &&
            typeof item.title==='string' &&
            item.title.length>0 && item.title.length<=2048 &&
            item.organization_id===data.organization_id && Array.isArray(item.responses) &&
            item.responses.length<=1 && item.responses.every(response=>response &&
              response.player_id===child.id && isAvailabilityStatus(response.status))))
        throw new Error('Invalid delegated calendar response');
      const prior=append ? previous!.items : [];
      const keys=new Set(prior.map(calendarItemKey));
      if(data.items.some(item=>{const key=calendarItemKey(item);if(keys.has(key))return true;keys.add(key);return false;}))
        throw new Error('Repeated delegated calendar event');
      update({delegatedCalendar:{...data,items:[...prior,...data.items]},
        delegatedCalendarStatus:'ready',delegatedCalendarLoadingMore:false,delegatedCalendarError:null});
      return true;
    } catch(error) {
      if (!isCurrent()) return false;
      if(error instanceof ApiFailure && error.status===401) endSession(error.message);
      else if(error instanceof ApiFailure && error.status===403){
        invalidateDelegation();
      } else if(receivedPage){
        clearDelegatedCalendar();
        update({delegatedCalendarStatus:'error',
          delegatedCalendarError:'Το πρόγραμμα δεν επαληθεύτηκε. Έλεγξε ξανά την οικογενειακή σύνδεση.'});
      } else update({delegatedCalendar:append?previous:null,
        delegatedCalendarStatus:append?'ready':'error',delegatedCalendarLoadingMore:false,
        delegatedCalendarError:message(error)});
      return false;
    }
  }

  async function submitDelegatedAvailability(item: MobileCalendarItem,status: AvailabilityStatus) {
    const identity=state.user;
    const calendar=state.delegatedCalendar;
    const grant=state.delegationAvailability;
    const key=calendarItemKey(item);
    const original=calendar?.items.find(candidate=>calendarItemKey(candidate)===key);
    if(state.busy || state.delegatedCalendarLoadingMore || state.delegatedRespondingKey || !isAvailabilityStatus(status) ||
        state.status!=='authenticated' || !identity?.current_role_available ||
        identity.role!=='fan' || !token || state.delegationStatus!=='ready' ||
        !grant?.has_active_delegation || state.delegatedCalendarStatus!=='ready' ||
        !calendar || !original || original.is_cancelled ||
        !calendar.selected_player_id || original.organization_id!==calendar.organization_id)
      return false;
    const operationRevision=++delegatedCalendarRevision;
    const bearer=token;
    const isCurrent=()=>delegatedCalendarRevision===operationRevision && token===bearer &&
      state.status==='authenticated' && state.user?.id===identity.id &&
      state.user?.phone===identity.phone && state.user?.role==='fan' &&
      state.user.current_role_available && state.delegationStatus==='ready' &&
      state.delegationAvailability===grant && state.delegatedCalendar===calendar;
    update({delegatedRespondingKey:key,delegatedRespondError:null,delegatedRespondSuccess:null});
    try {
      const result=responseData(await api.POST('/api/mobile/family/availability',{
        headers:authorization(),body:{event_id:original.id,event_type:original.kind,status}
      }));
      if(!isCurrent())return false;
      if(!result || result.player_id!==calendar.selected_player_id ||
          result.event_id!==original.id || result.event_type!==original.kind ||
          result.status!==status) {
        invalidateDelegation();
        return false;
      }
      update({delegatedRespondingKey:null,delegatedRespondError:null,
        delegatedRespondSuccess:'Η δήλωση συμμετοχής αποθηκεύτηκε.'});
      // Never infer the server's child data or replay previous attendance;
      // requery through the same live, revocation-aware calendar endpoint.
      return await loadDelegatedCalendar(calendar.month);
    }catch(error){
      if(!isCurrent())return false;
      if(error instanceof ApiFailure && error.status===401)endSession(error.message);
      else if(error instanceof ApiFailure && error.status===403){
        invalidateDelegation();
      }else update({delegatedRespondingKey:null,delegatedRespondError:message(error),
        delegatedRespondSuccess:null});
      return false;
    }
  }

  async function loadRecipientInvitations() {
    const identity = state.user;
    if (state.busy || state.recipientDecliningId || state.recipientAcceptingId || state.recipientStatus === 'loading' ||
        state.status !== 'authenticated' || !identity?.current_role_available ||
        identity.role !== 'fan' || !token) return false;
    const operationRevision = ++recipientRevision;
    const bearer = token;
    const isCurrent = () => recipientRevision === operationRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'fan' &&
      state.user.current_role_available;
    update({ recipientInvitations: null, recipientStatus: 'loading', recipientError: null,
      recipientAcceptSuccess:null,recipientAcceptError:null,recipientDeclineError:null });
    try {
      const data = responseData(await api.GET('/api/mobile/family/invitations',
        { headers: authorization() }));
      if (!isCurrent()) return false;
      const seen = new Set<string>();
      const now = Date.now();
      if (!data || !Array.isArray(data.items) || data.items.length > 1 ||
          !data.items.every(item => item &&
            typeof item.id === 'string' &&
            /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(item.id) &&
            !seen.has(item.id) && !!seen.add(item.id) &&
            (item.organization_id === 'lefteria_fc' ||
              item.organization_id === 'lefteria_fc_academy') &&
            item.status === 'pending' &&
            typeof item.created_at === 'string' &&
            typeof item.expires_at === 'string' &&
            Number.isFinite(Date.parse(item.created_at)) &&
            Number.isFinite(Date.parse(item.expires_at)) &&
            Date.parse(item.expires_at) > Date.parse(item.created_at) &&
            Date.parse(item.expires_at) > now))
        throw new Error('Invalid recipient invitation response');
      // Exact projection prevents retaining unexpected youth or guardian
      // fields even if a compromised upstream includes extra JSON keys.
      const items = data.items.map(item => ({
        id: item.id, organization_id: item.organization_id,
        status: item.status, created_at: item.created_at,
        expires_at: item.expires_at
      }));
      update({ recipientInvitations: {items}, recipientStatus: 'ready', recipientError: null });
      return true;
    } catch (error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 &&
          error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else update({ recipientInvitations: null, recipientStatus: 'error',
        recipientError: message(error) });
      return false;
    }
  }

  async function acceptRecipientInvitation(invitationId: string) {
    const identity = state.user;
    const inbox = state.recipientInvitations;
    if (state.status !== 'authenticated' || !identity?.current_role_available ||
        identity.role !== 'fan' || !token || state.busy || state.recipientDecliningId ||
        state.recipientAcceptingId || state.recipientStatus !== 'ready' || !inbox ||
        !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(invitationId) ||
        !inbox.items.some(item => item.id === invitationId && item.status === 'pending' &&
          Date.parse(item.expires_at) > Date.now())) return false;
    const operationRevision = ++recipientRevision;
    const bearer = token;
    const isCurrent = () => recipientRevision === operationRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'fan' &&
      state.user.current_role_available;
    update({recipientAcceptingId: invitationId, recipientAcceptError: null, recipientDeclineError:null,
      recipientAcceptSuccess: null});
    try {
      const result = responseData(await api.POST(
        '/api/mobile/family/invitations/{invitationId}/accept',
        {headers: authorization(), params: {path:{invitationId}}}));
      if (!isCurrent()) return false;
      if (!result || result.ok !== true) throw new Error('Invalid acceptance confirmation');
      update({recipientInvitations:{items:inbox.items.filter(item=>item.id!==invitationId)},
        recipientAcceptingId:null,recipientAcceptError:null,
        recipientAcceptSuccess:'Η οικογενειακή σύνδεση έγινε αποδεκτή. Ελέγχουμε την πρόσβαση στο πρόγραμμα και τις δηλώσεις συμμετοχής του αθλητή. Δεν ενεργοποιείται σύνδεση ως αθλητής.',
        delegationAvailability:null,delegationStatus:'idle',delegationError:null});
      // Server status is queried afresh, never inferred from the POST reply.
      void loadDelegationAvailability();
      return true;
    } catch(error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status===401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status===403 &&
          error.code==='account_unavailable') revokeCurrentRole(error.message);
      else if (error instanceof ApiFailure && (error.status===403 || error.status===404)) {
        clearRecipientInvitations();
        update({recipientAcceptError:'Η καταχώριση ή η επιβεβαίωση άλλαξε. Ανανέωσε τις προσκλήσεις σου.'});
      } else update({recipientAcceptingId:null,recipientAcceptError:message(error)});
      return false;
    }
  }

  async function declineRecipientInvitation(invitationId: string) {
    const identity = state.user;
    const inbox = state.recipientInvitations;
    if (state.status !== 'authenticated' || !identity?.current_role_available ||
        identity.role !== 'fan' || !token || state.busy || state.recipientDecliningId || state.recipientAcceptingId ||
        state.recipientStatus !== 'ready' || !inbox ||
        !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(invitationId) ||
        !inbox.items.some(item => item.id === invitationId && item.status === 'pending' &&
          item.expires_at && Date.parse(item.expires_at) > Date.now())) return false;

    const operationRevision = ++recipientRevision;
    const bearer = token;
    const isCurrent = () => recipientRevision === operationRevision && token === bearer &&
      state.status === 'authenticated' && state.user?.id === identity.id &&
      state.user?.phone === identity.phone && state.user?.role === 'fan' &&
      state.user.current_role_available;
    update({ recipientDecliningId: invitationId, recipientDeclineError: null,
      recipientAcceptError:null, recipientAcceptSuccess:null });
    try {
      const result = responseData(await api.POST(
        '/api/mobile/family/invitations/{invitationId}/decline',
        { headers: authorization(), params: {path:{invitationId}} }));
      if (!isCurrent()) return false;
      if (!result || result.ok !== true) throw new Error('Invalid decline confirmation');
      update({ recipientInvitations: {
          items: inbox.items.filter(item => item.id !== invitationId)
        }, recipientDecliningId: null, recipientDeclineError: null });
      return true;
    } catch(error) {
      if (!isCurrent()) return false;
      if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
      else if (error instanceof ApiFailure && error.status === 403 &&
          error.code === 'account_unavailable') revokeCurrentRole(error.message);
      else if (error instanceof ApiFailure && (error.status === 403 || error.status === 404)) {
        clearRecipientInvitations();
        update({ recipientDeclineError:
          'Η καταχώριση ή η πρόσβαση άλλαξε. Ανανέωσε τις προσκλήσεις σου.' });
      } else update({ recipientDecliningId: null, recipientDeclineError: message(error) });
      return false;
    }
  }

  return {
    subscribe: store.subscribe,
    getState: () => state,
    footVersSession,
    async reportFootVersPost(postId:string,version:number,reason:string,signal:AbortSignal){
      if(!fanSocialId(postId)||!Number.isSafeInteger(version)||version<1)throw Error();
      const receipt=await footVersRequest(async options=>{
        const result=await api.POST('/api/mobile/fan-community/social/posts/{postId}/reports',{
          ...options,params:{path:{postId}},body:{expected_version:version,reason}
        });
        if([403,404,409,429].includes(result.response.status))
          throw new ApiFailure(result.response.status,'Η αναφορά δεν επιβεβαιώθηκε.');
        return result;
      },signal);
      if(receipt?.accepted!==true)throw Error();
    },
    world:{
      read:(signal?:AbortSignal)=>timedWorld(o=>api.GET('/api/mobile/footvers/world',o),signal),
      createBusiness:(body:components['schemas']['FootVersBusinessRequest'])=>
        footVersRequest(o=>api.POST('/api/mobile/footvers/world/businesses',{...o,body})),
      bookCampaign:(body:components['schemas']['FootVersCampaignRequest'])=>
        footVersRequest(o=>api.POST('/api/mobile/footvers/world/campaigns',{...o,body})),
      withdraw:(body:components['schemas']['FootVersWithdrawal'])=>
        footVersRequest(o=>api.POST('/api/mobile/footvers/world/withdraw',{...o,body})),
      invite:(body:components['schemas']['FootVersMeetupRequest'])=>
        footVersRequest(o=>api.POST('/api/mobile/footvers/world/meetups',{...o,body})),
      respond:(body:components['schemas']['FootVersMeetupReply'])=>
        footVersRequest(o=>api.POST('/api/mobile/footvers/world/meetups/respond',{...o,body})),
      start:(body:components['schemas']['FootVersPresenceStart'])=>
        timedWorld(o=>api.POST('/api/mobile/footvers/world/presence/start',{...o,body})),
      sample:(body:components['schemas']['FootVersPresenceSample'],signal:AbortSignal)=>
        footVersRequest(o=>api.POST('/api/mobile/footvers/world/presence/update',{...o,body}),signal),
      stop:(body:components['schemas']['FootVersPresenceStop'])=>
        footVersRequest(o=>api.POST('/api/mobile/footvers/world/presence/stop',{...o,body})),
      alertSession:footVersSession,
      alerts:()=>footVersRequest(async o=>{
        const result=await api.GET('/api/mobile/footvers/alerts',{...o,cache:'no-store'});
        if(result.response.status===403)throw new ApiFailure(403,'Δεν υπάρχει πρόσβαση στις ειδοποιήσεις.');
        return result;
      }),
      subscribe:(body:components['schemas']['FootVersAlertSubscription'])=>
        footVersRequest(o=>api.PUT('/api/mobile/footvers/alerts',{...o,body})),
      unsubscribe:()=>footVersRequest(o=>api.DELETE('/api/mobile/footvers/alerts',o))
    },
    async authorizeFootVers(body:import('./footvers/handoff.ts').AuthorizationRequest) {
      const current = state.user, requestRevision = revision;
      if (options.footVers || state.busy || state.status!=='authenticated' || current?.role!=='player' ||
          !current.current_role_available) throw new Error('Current player required');
      const grant = responseData(await api.POST('/api/mobile/footvers/authorize',
        { headers:authorization(), body, redirect:'error', signal:AbortSignal.timeout(15000) }));
      if (revision !== requestRevision || state.user !== current || !state.user.current_role_available)
        throw new Error('Player changed');
      return grant;
    },
    async exchangeFootVers(body:{client_id:string;club_id:string;state:string;code:string;code_verifier:string}) {
      if (!options.footVers || state.status!=='anonymous') return false;
      return action(async operation => {
        const grant = responseData(await api.POST('/api/mobile/footvers/exchange',
          {body,redirect:'error',signal:AbortSignal.timeout(15000)}));
        await finishFootVersLogin(grant.token,operation);
      });
    },
    async bootstrap(launch?: { deadline: number; guestOnFailure: boolean }) {
      return action(async (operationRevision) => {
        clearPlayerOptions();
        clearCalendar();
        clearFamily();
        clearRecipientInvitations();
        pendingCode = null;
        update({ status: 'initializing', restoreDeferred: false, user: null, availableRoles: [], organization: null,
          organizationError: null, identities: [], detectedRole: null, phone: '', step: 'phone' });
        token = options.storage.readToken();
        if (!token) { anonymous(); return; }
        const headers = authorization();
        try {
          const result = options.footVers
            ? await restoreFootVers(headers, launch?.deadline ?? performance.now() + 5_000)
            : await api.GET('/api/mobile/auth/me', { headers });
          if (revision !== operationRevision) return;
          if (!options.footVers && result.response.status === 401) {
            const login = responseData(await api.POST('/api/mobile/auth/exchange-legacy', { headers }));
            if (revision !== operationRevision) return;
            await finishLogin(login, operationRevision);
          } else {
            const user = responseData(result);
            applyUser(user);
            if (user.role === 'management' && user.current_role_available) await organizationContext(authorization(), operationRevision);
          }
        } catch (error) {
          if (revision !== operationRevision) return;
          if (error instanceof ApiFailure && error.status === 401) anonymous(error.message);
          else if (options.footVers && launch?.guestOnFailure) {
            ++revision;
            anonymous(null, true);
            update({ busy: false });
          }
          else update({ status: 'unavailable', error: message(error), user: null, organization: null, availableRoles: [] });
        }
      });
    },
    async requestOtp(phone: string) {
      return action(async (operationRevision) => {
        clearPlayerOptions();
        clearCalendar();
        clearFamily();
        const data = options.footVers
          ? responseData(await api.POST('/api/mobile/footvers/request-otp',{ body:{phone},redirect:'error' }))
          : responseData(await api.POST('/api/mobile/auth/request-otp', { body: { phone } }));
        if (revision !== operationRevision) return;
        pendingCode = null;
        update({ status: 'anonymous', step: 'otp', phone: data.phone, identities: [],
          detectedRole: options.footVers ? 'fan' : isMobileRole(data.role_detected) ? data.role_detected : null, resendAvailableAt: now() + 60_000 });
      });
    },
    verifyOtp: verify,
    async chooseRole(role: MobileRole, rememberDays: RememberDays) {
      if (!pendingCode || !state.identities.some((identity) => identity.role === role)) return false;
      return verify(pendingCode, rememberDays, role);
    },
    async registerFan(registration: FanRegistrationForm) {
      return action(async (operationRevision) => {
        clearPlayerOptions();
        clearCalendar();
        clearFamily();
        const body = {phone:registration.phone,first_name:registration.firstName,last_name:registration.lastName,
          birthday:registration.birthday,name:null};
        const data = options.footVers
          ? responseData(await api.POST('/api/mobile/footvers/register-fan',{body,redirect:'error'}))
          : responseData(await api.POST('/api/mobile/auth/register-fan',{body}));
        if (revision !== operationRevision) return;
        pendingCode = null;
        update({ status: 'anonymous', step: 'otp', phone: data.phone, detectedRole: 'fan', identities: [], resendAvailableAt: now() + 60_000 });
      });
    },
    changeStep(step: MobileLoginStep) {
      if (state.busy) return;
      if (step === 'choose_role') return;
      pendingCode = null;
      update({ step, error: null, identities: [] });
    },
    async switchRole(role: MobileRole) {
      if (options.footVers) return false;
      if (!state.user || !isMobileRole(role) ||
          (!state.user.current_role_available && role !== 'fan')) return false;
      return action(async (operationRevision) => {
        clearPlayerOptions();
        clearCalendar();
        clearFamily();
        update({ organization: null, organizationError: null });
        const data = responseData(await api.POST('/api/mobile/auth/switch-role', { headers: authorization(), body: { role } }));
        if (revision !== operationRevision) return;
        if (data.noop === true && data.token === null) {
          const user = responseData(await api.GET('/api/mobile/auth/me', { headers: authorization() }));
          if (revision !== operationRevision) return;
          applyUser(user);
        } else {
          if (!data.token || !data.user || data.role !== role || data.user.role !== role) throw new Error('Invalid role response');
          token = data.token;
          applyUser(data.user);
        }
        if (state.user?.role === 'management' && state.user.current_role_available) await organizationContext(authorization(), operationRevision);
      }, true, state.user.role === 'management' ? 'organization' : 'general');
    },
    async selectOrganization(organizationId: string) {
      if (state.user?.role !== 'management' || !state.user.current_role_available) return false;
      return action(async (operationRevision) => {
        clearCalendar();
        update({ organization: null, organizationError: null });
        const data = responseData(await api.POST('/api/mobile/management/organization', {
          headers: authorization(), body: { organization_id: organizationId }
        }));
        if (revision !== operationRevision) return;
        update({ organization: data });
      }, true, 'organization');
    },
    async refreshOrganization() {
      if (state.user?.role !== 'management' || !state.user.current_role_available) return false;
      return action(async (operationRevision) => {
        clearCalendar();
        update({ organization: null, organizationError: null });
        await organizationContext(authorization(), operationRevision);
      }, true);
    },
    loadFamily,
    loadActiveFamilyDelegations,
    loadOutgoingInvitations,
    loadGuardianPermissions,
    createFamilyPermission,
    createManyGuardianPermissions,
    revokeGuardianPermission,
    revokeFamilyDelegation,
    cancelOutgoingInvitation,
    loadRecipientInvitations,
    loadDelegationAvailability,
    loadDelegatedCalendar,
    submitDelegatedAvailability,
    declineRecipientInvitation,
    acceptRecipientInvitation,
    loadCalendar,
    refreshCalendar,
    loadCalendarEvent,
    loadMoreCalendar() {
      const calendar = state.calendar;
      return calendar ? loadCalendar(calendar.month, calendar.selected_player_id ?? undefined, true) : Promise.resolve(false);
    },
    loadCalendarResponses,
    clearCalendarResponses,
    async submitAvailability(item: MobileCalendarItem, status: AvailabilityStatus, refresh: 'event'|'month' = 'month') {
      const identity = calendarIdentity();
      const calendar = state.calendar;
      const currentItem = calendar?.items.find((candidate) => calendarItemKey(candidate) === calendarItemKey(item));
      const kind = currentItem?.kind;
      if (!identity || (identity.role !== 'parent' && identity.role !== 'player') || state.calendarStatus !== 'ready' ||
          !calendar?.selected_player_id || !currentItem || currentItem.is_cancelled || !isCalendarKind(kind) || !isAvailabilityStatus(status)) return false;
      const playerId = calendar.selected_player_id;
      const sessionToken = token;
      const organizationId = state.organization?.organization_id;
      return action(async (operationRevision) => {
        ++calendarRevision;
        update({ calendarLoadingMore: false });
        clearCalendarResponses();
        const data = responseData(await api.POST('/api/mobile/availability', { headers: authorization(), body: {
          event_id: currentItem.id, event_type: currentItem.kind, player_id: playerId, status
        } }));
        if (revision !== operationRevision || !calendarScopeCurrent(identity, sessionToken, organizationId)) return;
        if (!data || data.event_id !== currentItem.id || data.event_type !== currentItem.kind ||
            data.player_id !== playerId || !isAvailabilityStatus(data.status)) throw new Error('Invalid availability response');
        // Read confirmed server state, including cancellation and assignment changes.
        // Release only this action's busy flag while its guarded refresh is pending.
        update({ busy: false });
        const confirmed = refresh === 'event'
          ? await loadCalendarEvent(kind, currentItem.id, identity.role === 'parent' ? playerId : undefined)
          : await loadCalendar(calendar.month, playerId);
        if (!confirmed && revision === operationRevision) {
          throw new ApiFailure(503, 'Η απάντηση αποθηκεύτηκε. Δεν ήταν δυνατή η ανανέωση του προγράμματος. Δοκιμάστε ξανά.');
        }
      }, true);
    },
    async loadPlayerOptions() {
      const identity = state.user;
      if (state.busy || state.status !== 'authenticated' || !identity?.current_role_available || state.playerOptionsStatus === 'loading') return false;
      const operationRevision = ++playerOptionsRevision;
      const sessionToken = token;
      const isCurrent = () => playerOptionsRevision === operationRevision && token === sessionToken &&
        state.status === 'authenticated' && state.user?.id === identity.id && state.user.role === identity.role &&
        state.user.phone === identity.phone && state.user.current_role_available;
      update({ playerOptions: [], playerOptionsStatus: 'loading', playerOptionsError: null });
      try {
        const result = responseData(await api.GET('/api/mobile/players-list', { headers: authorization() }));
        if (!isCurrent()) return false;
        if (!Array.isArray(result.players) || !result.players.every((player) =>
          typeof player.id === 'string' && player.id.length > 0 && typeof player.name === 'string' &&
          Number.isInteger(player.number) && typeof player.position === 'string' &&
          (player.image_url === null || typeof player.image_url === 'string'))) throw new Error('Invalid player options response');
        update({ playerOptions: result.players, playerOptionsStatus: 'ready', playerOptionsError: null });
        return true;
      } catch (error) {
        if (!isCurrent()) return false;
        if (error instanceof ApiFailure && error.status === 401) endSession(error.message);
        else update({ playerOptions: [], playerOptionsStatus: 'error', playerOptionsError: message(error) });
        return false;
      }
    },
    async updateFavoriteTeam(favoriteTeam: FavoriteTeam) {
      const identity = state.user;
      if (state.status !== 'authenticated' || !identity?.current_role_available) return false;
      return action(async (operationRevision) => {
        if (favoriteTeam !== null && favoriteTeam !== 'first_team' && favoriteTeam !== 'academy' && favoriteTeam !== 'both') {
          throw new Error('Invalid team preference');
        }
        const data = responseData(await api.PUT('/api/mobile/auth/me', {
          headers: authorization(), body: { favorite_team: favoriteTeam }
        }));
        if (revision !== operationRevision) return;
        if (data.ok !== true) throw new Error('Invalid preference response');
        applyOwnProfile(data.user, identity);
      }, true);
    },
    async updateProfile(changes: MobileProfileUpdate) {
      const identity = state.user;
      if (state.status !== 'authenticated' || !identity?.current_role_available) return false;
      return action(async (operationRevision) => {
        const body: MobileProfileUpdate = {
          ...(changes.name != null ? { name: changes.name } : {}),
          ...(changes.email != null ? { email: changes.email } : {}),
          ...(changes.first_name != null ? { first_name: changes.first_name } : {}),
          ...(changes.last_name != null ? { last_name: changes.last_name } : {}),
          ...(changes.birthday != null ? { birthday: changes.birthday } : {}),
          ...(changes.favourite_player_id != null ? { favourite_player_id: changes.favourite_player_id } : {}),
          ...(changes.notification_prefs != null ? { notification_prefs: changes.notification_prefs } : {})
        };
        const user = responseData(await api.PUT('/api/mobile/profile', { headers: authorization(), body }));
        if (revision !== operationRevision) return;
        applyOwnProfile(user, identity);
      }, true);
    },
    async uploadAvatar(file: File) {
      const identity = state.user;
      if (state.status !== 'authenticated' || !identity?.current_role_available) return false;
      return action(async (operationRevision) => {
        const validation = avatarFileError(file);
        if (validation) throw new ApiFailure(422, validation);
        const headers = authorization();
        const result = responseData(await api.POST('/api/mobile/profile/avatar', {
          headers, body: { file },
          bodySerializer: () => {
            const form = new FormData();
            form.append('file', file, file.name);
            return form;
          }
        }));
        if (revision !== operationRevision) return;
        if (!/^\/api\/uploads\/avatars\/[a-zA-Z0-9_-]+\.jpg$/.test(result.avatar_url)) throw new Error('Invalid avatar response');
        const user = responseData(await api.GET('/api/mobile/auth/me', { headers }));
        if (revision !== operationRevision) return;
        applyOwnProfile(user, identity);
      }, true);
    },
    async getDevicePushConfig():Promise<DevicePushConfig> {
      const raw=await chatRequest('/api/mobile/app/push');
      if(!validDevicePushConfig(raw))
        throw new Error('Unverified device push configuration.');
      return raw;
    },
    async subscribeDevicePush(endpoint:string,p256dh:string,auth:string):Promise<boolean> {
      if(typeof endpoint!=='string'||endpoint.length>2048||
         typeof p256dh!=='string'||typeof auth!=='string')
        throw new Error('Invalid browser push subscription.');
      const raw=await chatRequest('/api/mobile/app/push/subscriptions','POST',{
        endpoint,keys:{p256dh,auth}
      });
      if(!raw||typeof raw!=='object'||Array.isArray(raw)||
        !('subscribed' in raw)||raw.subscribed!==true)
        throw new Error('Unverified device subscription.');
      return true;
    },
    async unsubscribeDevicePush(endpoint:string):Promise<boolean> {
      if(typeof endpoint!=='string'||endpoint.length>2048)
        throw new Error('Invalid device endpoint.');
      const raw=await chatRequest('/api/mobile/app/push/subscriptions','DELETE',{endpoint});
      if(!raw||typeof raw!=='object'||Array.isArray(raw)||
        !('subscribed' in raw)||raw.subscribed!==false)
        throw new Error('Unverified device unsubscribe.');
      return true;
    },
    async getCoachPlayerGoals(owner:CoachGoalOwner,playerId:string):
      Promise<CoachPlayerGoalPage> {
      if(state.user?.role!=='coach'||!state.user.current_role_available||
        (owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy')||
        !/^[A-Za-z0-9_-]{1,128}$/.test(playerId))
        throw new Error('Verified coach and player selection required.');
      const path='/api/mobile/coach/players/'+encodeURIComponent(playerId)+
        '/development-goals?organization_id='+encodeURIComponent(owner);
      const result=await chatRequest(path);
      if(!validCoachGoalPage(result,owner,playerId))
        throw new Error('Unverified private coach goal summary.');
      return result;
    },
    async getFanAdvertisements(signal?:AbortSignal){
      requireCommunityFan();
      return readFanAdvertisementPage(await chatRequest('/api/mobile/fan-community/social/advertisements','GET',undefined,undefined,'json',signal));
    },
    async getFanAdvertisementImage(id:string,version:number,signal?:AbortSignal):Promise<Blob>{
      requireCommunityFan();if(!fanSocialId(id)||!fanAdInteger(version,1,2147483647))throw Error('Μη έγκυρη διαφήμιση.');
      return await chatRequest(fanAdImagePath(id,version),'GET',undefined,undefined,'fan-image',signal) as Blob;
    },
    async getFanSocialCapabilities(){
      requireCommunityFan();const value=await chatRequest('/api/mobile/fan-community/social/capabilities');
      if(!value||typeof value!=='object'||!('video_upload_enabled'in value)||typeof value.video_upload_enabled!=='boolean'||
        !('max_video_bytes'in value)||value.max_video_bytes!==50*1024*1024||!('max_video_seconds'in value)||value.max_video_seconds!==60)throw Error('Η διαθεσιμότητα βίντεο δεν επαληθεύτηκε.');
      return {video_upload_enabled:value.video_upload_enabled,max_video_bytes:value.max_video_bytes,max_video_seconds:value.max_video_seconds};
    },
    async getFanStories(offset:number,signal:AbortSignal){
      requireCommunityFan();
      if(!Number.isSafeInteger(offset)||offset<0||offset>10000)throw Error('Μη έγκυρη σελίδα.');
      const started=performance.now();
      return readStories(await chatRequest('/api/mobile/fan-community/social/stories?offset='+offset,'GET',undefined,undefined,'json',signal),offset,started);
    },
    async createFanStory(id:string,body:string,signal:AbortSignal){
      requireCommunityFan();
      if(!fanSocialId(id)||body.length>2000)throw Error('Μη έγκυρη ιστορία.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/stories/'+id+'/draft','PUT',{body},undefined,'json',signal));
      if(!post.own||!post.is_story||post.id!==id||post.state!=='draft'||post.audience!=='private')throw Error('Η ιστορία δεν επιβεβαιώθηκε.');
      return post;
    },
    async getFanStory(item:StoryItem,signal:AbortSignal){
      requireCommunityFan();
      if(!fanSocialId(item.id)||!Number.isSafeInteger(item.revision)||item.revision<1)throw Error('Μη έγκυρη ιστορία.');
      const started=performance.now();
      const data=await chatRequest('/api/mobile/fan-community/social/stories/'+item.id+'?revision='+item.revision,'GET',undefined,undefined,'json',signal);
      const source=readLiveSource(data,'story',started);
      if(source.post.id!==item.id||source.post.revision!==item.revision||source.post.author.member_id!==item.member_id||
        source.post.own!==item.own)throw Error('Η ιστορία άλλαξε.');
      return source;
    },
    async getShareFriends(query:string,offset:number,signal:AbortSignal){
      requireCommunityFan();
      if(query.length>60||!Number.isSafeInteger(offset)||offset<0||offset>10000)throw Error('Μη έγκυρη αναζήτηση.');
      const args=new URLSearchParams({query:query.trim().replace(/^@/,''),offset:String(offset)});
      return readShareFriends(await chatRequest('/api/mobile/fan-community/social/share-friends?'+args,'GET',undefined,undefined,'json',signal),offset);
    },
    async sendFanReference(kind:ReferenceKind,postId:string,revision:number,member:string,clientId:string,body:string,signal:AbortSignal){
      requireCommunityFan();
      if(![member,clientId,postId].every(fanSocialId)||!Number.isSafeInteger(revision)||revision<1||body.length>1000||
        (kind==='story'&&!body.trim()))throw Error('Μη έγκυρο μήνυμα.');
      const path=kind==='story'?'stories/'+postId+'/replies':'posts/'+postId+'/messages/'+member;
      const payload={client_id:clientId,expected_revision:revision,body:body.trim()};
      return readReceipt(await chatRequest('/api/mobile/fan-community/social/'+path,'POST',payload,undefined,'json',signal),clientId,member);
    },
    async getFanMessageSource(member:string,number:number,kind:ReferenceKind,signal?:AbortSignal){
      requireCommunityFan();
      if(!fanSocialId(member)||!Number.isSafeInteger(number)||number<1)throw Error('Μη έγκυρο συνημμένο.');
      const started=performance.now();
      const path='/api/mobile/fan-community/social/messages/'+number+'/source?memberId='+encodeURIComponent(member);
      return readLiveSource(await chatRequest(path,'GET',undefined,undefined,'json',signal),kind,started);
    },
    async getFanSocialChoices(){
      requireCommunityFan();
      return readFanChoices(await chatRequest('/api/mobile/fan-community/social/preferences'));
    },
    async saveFanSocialChoices(value:FanChoices){
      requireCommunityFan();
      const {revision,mentions,reposts,sharing,portrait}=readFanChoices(value);
      return readFanChoices(await chatRequest('/api/mobile/fan-community/social/preferences','PUT',
        {expected_revision:revision,mentions,reposts,sharing,portrait}));
    },
    async getFanInterests(signal:AbortSignal){
      requireCommunityFan();
      return readInterests(await chatRequest('/api/mobile/fan-community/social/my-topics','GET',undefined,undefined,'json',signal));
    },
    async changeFanInterest(tag:string,action:TopicAction,revision:number,signal:AbortSignal){
      requireCommunityFan();
      if(topicKey(tag)!==tag||!Number.isSafeInteger(revision)||revision<0||!['follow','mute','clear'].includes(action))
        throw Error('Μη έγκυρο θέμα.');
      const current=readInterests(await chatRequest('/api/mobile/fan-community/social/my-topics','PUT',
        {tag,action,expected_revision:revision},undefined,'json',signal));
      if(current.revision!==revision+1||current.followed.includes(tag)!==(action==='follow')||
        current.muted.includes(tag)!==(action==='mute'))throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      return current;
    },
    async getFanDay(signal:AbortSignal){
      requireCommunityFan();
      const started=performance.now();
      return readFanDay(await chatRequest('/api/mobile/fan-community/social/day','GET',undefined,undefined,'json',signal),started);
    },
    async getFanFeedVideos(view:FanSocialView,tag:string|null,offset=0){
      requireCommunityFan();
      if(!['for-you','following','topics','tag'].includes(view)||(view==='tag')!==(tag!==null)||
        !Number.isSafeInteger(offset)||offset<0||offset>10000)throw Error('Μη έγκυρη σελίδα.');
      const query=new URLSearchParams({view,offset:String(offset)});
      if(tag)query.set('tag',tag);
      return readReelPage(await chatRequest('/api/mobile/fan-community/social/feed-videos?'+query),offset,readReel);
    },
    async getFanActivity(filter:FanActivityFilter,offset:number,signal:AbortSignal){
      requireCommunityFan();
      if(!activityFilters.includes(filter)||!Number.isSafeInteger(offset)||offset<0||offset>10000)throw Error('Μη έγκυρη δραστηριότητα.');
      const query=new URLSearchParams({filter,offset:String(offset)});
      return readActivity(await chatRequest('/api/mobile/fan-community/social/activity?'+query,'GET',undefined,undefined,'json',signal),offset,filter);
    },
    async getFanActivityThread(postId:string,revision:number,commentId:string){
      requireCommunityFan();
      if(!fanSocialId(postId)||!fanSocialId(commentId)||!Number.isSafeInteger(revision)||revision<1)throw Error('Μη έγκυρη συζήτηση.');
      const query=new URLSearchParams({postId,revision:String(revision),commentId});
      return readActivityThread(await chatRequest('/api/mobile/fan-community/social/activity/thread?'+query),postId,commentId);
    },
    async replyToFanActivity(postId:string,revision:number,commentId:string,id:string,parentId:string,body:string){
      requireCommunityFan();
      if(![postId,commentId,id,parentId].every(fanSocialId)||!Number.isSafeInteger(revision)||revision<1||!body.trim()||body.length>1000)
        throw Error('Μη έγκυρη απάντηση.');
      const reply=readFanSocialComment(await chatRequest('/api/mobile/fan-community/social/activity/thread/'+commentId+'/replies/'+id,
        'PUT',{post_id:postId,expected_revision:revision,body:body.trim()}));
      if(reply.id!==id||!reply.own||reply.parent_id!==parentId)throw Error('Η απάντηση δεν επαληθεύτηκε.');
      return reply;
    },
    async getFanTopics(signal:AbortSignal){
      requireCommunityFan();
      const page=await chatRequest('/api/mobile/fan-community/social/topics','GET',undefined,undefined,'json',signal);
      if(!page||typeof page!=='object'||!('tags'in page)||!Array.isArray(page.tags)||page.tags.length>8||
        page.tags.some(tag=>typeof tag!=='string'||topicKey(tag)!==tag)||new Set(page.tags).size!==page.tags.length)
        throw Error('Μη έγκυρα θέματα.');
      return page.tags as string[];
    },
    async suggestFanMentions(query:string,signal:AbortSignal){
      requireCommunityFan();
      if(!/^[a-z0-9][a-z0-9_.-]{1,29}$/.test(query))return [];
      const value=await chatRequest('/api/mobile/fan-community/social/mentions?'+new URLSearchParams({query}),'GET',undefined,undefined,'json',signal);
      if(!value||typeof value!=='object'||!('items' in value))throw Error('Μη έγκυρη πρόταση.');
      return readMentions(value.items).filter(item=>item.handle.startsWith(query));
    },
    async setFanPostMark(id:string,revision:number,kind:'save'|'repost',enabled:boolean){
      requireCommunityFan();
      if(!fanSocialId(id)||!['save','repost'].includes(kind)||!Number.isSafeInteger(revision)||revision<1)throw Error('Μη έγκυρη ανάρτηση.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/'+kind,'PUT',{expected_revision:revision,enabled}));
      if(post.id!==id||post.revision!==revision||!post.signals||(kind==='save'?post.signals.saved:post.signals.reposted)!==enabled)
        throw Error('Η ενέργεια δεν επιβεβαιώθηκε.');
      return post;
    },
    async getFanShareReference(id:string,revision:number,signal:AbortSignal){
      requireCommunityFan();
      if(!fanSocialId(id)||!Number.isSafeInteger(revision)||revision<1)throw Error('Μη έγκυρη ανάρτηση.');
      const value=await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/share','PUT',{expected_revision:revision},undefined,'json',signal);
      if(!value||typeof value!=='object'||!('reference' in value)||!fanSocialId(value.reference))throw Error('Μη έγκυρος σύνδεσμος.');
      return value.reference;
    },
    async resolveFanShare(reference:string){
      requireCommunityFan();
      if(!fanSocialId(reference))throw Error('Ο σύνδεσμος δεν είναι διαθέσιμος.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/shared?'+new URLSearchParams({reference})));
      if(post.state!=='published'||post.audience!=='public')throw Error('Μη διαθέσιμη ανάρτηση.');
      return post;
    },
    async getFanSocialFeed(view:FanSocialView='for-you',offset=0,author:string|null=null,tag:string|null=null){
      requireCommunityFan();
      if(!socialViews.includes(view)||(view==='tag')!==(tag!==null)||!Number.isSafeInteger(offset)||offset<0||offset>10000||author!==null&&!fanSocialId(author))throw Error('Μη έγκυρη ροή.');
      const query=new URLSearchParams({view,offset:String(offset)});if(author)query.set('author',author);if(tag)query.set('tag',tag);
      const result=readFanSocialPage(await chatRequest('/api/mobile/fan-community/social/feed?'+query));
      if(view!=='mine'&&result.items.some(post=>post.is_story)||view==='mine'&&result.items.some(post=>!post.own)||author!==null&&view!=='reposts'&&result.items.some(post=>post.author.member_id!==author)||view==='saved'&&result.items.some(post=>!post.signals?.saved))throw Error('Το περιεχόμενο της ροής δεν επαληθεύτηκε.');
      if(result.next_offset!==null&&result.next_offset<=offset)throw Error('Η επόμενη σελίδα δεν επαληθεύτηκε.');
      return result;
    },
    async getFanSocialPost(id:string){
      requireCommunityFan();if(!fanSocialId(id))throw Error('Μη έγκυρη ανάρτηση.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/posts/'+id));
      if(post.id!==id)throw Error('Η ανάρτηση δεν επαληθεύτηκε.');return post;
    },
    async saveFanSocialPost(id:string,body:string,version:number){
      requireCommunityFan();if(!fanSocialId(id)||!Number.isSafeInteger(version)||version<0||body.length>2000)throw Error('Μη έγκυρη ανάρτηση.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/posts/'+id,'PUT',{body,expected_version:version}));
      if(post.id!==id||!post.own)throw Error('Η αποθήκευση δεν επαληθεύτηκε.');return post;
    },
    async publishFanSocialPost(id:string,audience:FanAudience,version:number){
      requireCommunityFan();if(!fanSocialId(id)||!fanAudiences.includes(audience)||!Number.isSafeInteger(version)||version<1)throw Error('Μη έγκυρη δημοσίευση.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/publication','POST',{audience,expected_version:version}));
      const expectedState=audience==='private'?post.state==='draft':['checking','pending','published'].includes(post.state);
      if(post.id!==id||!post.own||post.audience!==audience||!expectedState)throw Error('Η δημοσίευση δεν επαληθεύτηκε.');return post;
    },
    async removeFanSocialPost(id:string,version:number){
      requireCommunityFan();if(!fanSocialId(id)||!Number.isSafeInteger(version)||version<1)throw Error('Μη έγκυρη ανάρτηση.');
      const result=await chatRequest('/api/mobile/fan-community/social/posts/'+id+'?version='+version,'DELETE');
      if(!result||typeof result!=='object'||!('deleted' in result)||result.deleted!==true)throw Error('Η διαγραφή δεν επιβεβαιώθηκε.');
      return result;
    },
    async changeFanSocialImage(id:string,slot:number,version:number,file:File|null,signal?:AbortSignal){
      requireCommunityFan();if(!fanSocialId(id)||!Number.isInteger(slot)||slot<1||slot>4||!Number.isInteger(version)||version<1)throw Error('Μη έγκυρη φωτογραφία.');
      const path='/api/mobile/fan-community/social/posts/'+id+'/images/'+slot+'?version='+version;
      if(!file){const post=readFanSocialPost(await chatRequest(path,'DELETE'));if(post.id!==id||!post.own||post.images.includes(slot))throw Error('Η αφαίρεση φωτογραφίας δεν επαληθεύτηκε.');return post;}
      const invalid=fanSocialFileError(file);if(invalid||!file.type.startsWith('image/'))throw Error(invalid??'Επίλεξε φωτογραφία.');
      const form=new FormData();form.append('file',file,file.name);
      const post=readFanSocialPost(await chatRequest(path,'POST',form,undefined,'json',signal));
      if(post.id!==id||!post.own||!post.images.includes(slot))throw Error('Η φωτογραφία δεν επαληθεύτηκε.');return post;
    },
    async getFanSocialImage(id:string,slot:number,signal?:AbortSignal):Promise<Blob>{
      requireCommunityFan();if(!fanSocialId(id)||!Number.isInteger(slot)||slot<1||slot>4)throw Error('Μη έγκυρη φωτογραφία.');
      return await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/images/'+slot,'GET',undefined,undefined,'fan-image',signal) as Blob;
    },
    async uploadFanSocialVideo(id:string,videoId:string,version:number,file:File,signal?:AbortSignal){
      requireCommunityFan();if(!fanSocialId(id)||!fanSocialId(videoId)||!Number.isInteger(version)||version<1)throw Error('Μη έγκυρο βίντεο.');
      const invalid=fanSocialFileError(file);if(invalid||!file.type.startsWith('video/'))throw Error(invalid??'Επίλεξε βίντεο.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/video/'+videoId+'?version='+version,'PUT',file,undefined,'json',signal));
      if(post.id!==id||!post.own||post.video?.id!==videoId)throw Error('Το ανέβασμα βίντεο δεν επαληθεύτηκε.');return post;
    },
    async removeFanSocialVideo(id:string,videoId:string,version:number){
      requireCommunityFan();if(!fanSocialId(id)||!fanSocialId(videoId)||!Number.isInteger(version)||version<1)throw Error('Μη έγκυρο βίντεο.');
      const post=readFanSocialPost(await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/video/'+videoId+'?version='+version,'DELETE'));
      if(post.id!==id||!post.own||post.video!==null)throw Error('Η αφαίρεση βίντεο δεν επαληθεύτηκε.');return post;
    },
    async getFanSocialVideo(id:string,videoId:string,thumbnail=false,signal?:AbortSignal):Promise<Blob>{
      requireCommunityFan();if(!fanSocialId(id)||!fanSocialId(videoId))throw Error('Μη έγκυρο βίντεο.');
      return await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/video/'+videoId+'/'+(thumbnail?'thumbnail':'content'),'GET',undefined,undefined,thumbnail?'fan-image':'fan-video',signal) as Blob;
    },
    async getFanSocialTargets(kind:FanTargetKind|'all'='all',view:'discover'|'following'='discover',query='',offset=0){
      requireCommunityFan();if(!['all','fan','official','player'].includes(kind)||!['discover','following'].includes(view)||query.length>64||!Number.isInteger(offset)||offset<0||offset>10000)throw Error('Μη έγκυρη αναζήτηση.');
      const result=readFanTargetPage(await chatRequest('/api/mobile/fan-community/social/targets?'+new URLSearchParams({kind,view,query,offset:String(offset)})));
      if(result.next_offset!==null&&result.next_offset<=offset)throw Error('Η επόμενη σελίδα δεν επαληθεύτηκε.');return result;
    },
    async changeFanSocialFollow(kind:FanTargetKind,id:string,action:'follow'|'unfollow'){
      requireCommunityFan();if(!['fan','official','player'].includes(kind)||!id||id.length>128||!['follow','unfollow'].includes(action))throw Error('Μη έγκυρη ακολούθηση.');
      const result=await chatRequest('/api/mobile/fan-community/social/targets/'+kind+'/'+encodeURIComponent(id)+'/relationships','POST',{action});
      if(!result||typeof result!=='object'||!('updated'in result)||result.updated!==true)throw Error('Η ακολούθηση δεν επιβεβαιώθηκε.');return result;
    },
    async setFanSocialLike(id:string,liked:boolean){
      requireCommunityFan();if(!fanSocialId(id))throw Error('Μη έγκυρη ανάρτηση.');
      return readReelLike(await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/like','PUT',{liked}),liked);
    },
    async getFanSocialComments(id:string,offset=0,mentions=false){
      requireCommunityFan();if(!fanSocialId(id)||!Number.isInteger(offset)||offset<0)throw Error('Μη έγκυρα σχόλια.');
      const page=readFanSocialComments(await chatRequest('/api/mobile/fan-community/social/posts/'+id+'/comments?offset='+offset+(mentions?'&mentions=true':'')));
      if(page.next_offset!==null&&page.next_offset<=offset)throw Error('Η επόμενη σελίδα σχολίων δεν επαληθεύτηκε.');return page;
    },
    async saveFanSocialComment(postId:string,id:string,body:string,parent_id:string|null=null){
      requireCommunityFan();if(!fanSocialId(postId)||!fanSocialId(id)||parent_id!==null&&!fanSocialId(parent_id)||!body.trim()||body.length>1000)throw Error('Μη έγκυρο σχόλιο.');
      const comment=readFanSocialComment(await chatRequest('/api/mobile/fan-community/social/posts/'+postId+'/comments/'+id,'PUT',{body:body.trim(),parent_id}));
      if(comment.id!==id||!comment.own||comment.parent_id!==parent_id)throw Error('Το σχόλιο δεν επαληθεύτηκε.');return comment;
    },
    async removeFanSocialComment(postId:string,id:string){
      requireCommunityFan();if(!fanSocialId(postId)||!fanSocialId(id))throw Error('Μη έγκυρο σχόλιο.');
      return await chatRequest('/api/mobile/fan-community/social/posts/'+postId+'/comments/'+id,'DELETE',undefined,undefined,'empty');
    },
    async getFanSocialPlayerLinks(){
      requireCommunityFan();
      const result=await chatRequest('/api/mobile/fan-community/social/player-links');
      if(!result||typeof result!=='object'||!('items' in result)||!Array.isArray(result.items)||result.items.length>20)throw Error('Οι συνδέσεις παικτών δεν επαληθεύτηκαν.');
      return result.items.map((row:unknown)=>{
        if(!row||typeof row!=='object'||!('player_id' in row)||typeof row.player_id!=='string'||row.player_id.length>128||!('name' in row)||typeof row.name!=='string'||!('linked' in row)||typeof row.linked!=='boolean')throw Error('Μη έγκυρη σύνδεση παίκτη.');
        return {player_id:row.player_id,name:row.name,linked:row.linked};
      });
    },
    async setFanSocialPlayerLink(id:string,linked:boolean){
      requireCommunityFan();if(!id||id.length>128)throw Error('Μη έγκυρος παίκτης.');
      const result=await chatRequest('/api/mobile/fan-community/social/player-links/'+encodeURIComponent(id),'PUT',{linked});
      if(!result||typeof result!=='object'||!('updated'in result)||result.updated!==true)throw Error('Η σύνδεση δεν επιβεβαιώθηκε.');return result;
    },
    async getFanNetworkOwner(){
      requireCommunityFan();
      return networkOwner(await chatRequest('/api/mobile/fan-community/network/preferences'));
    },
    async updateFanNetwork(action:'submit'|'withdraw'|'preferences',expected_version:number,discoverable:boolean,allow_follows:boolean,allow_messages:boolean){
      requireCommunityFan();
      return networkOwner(await chatRequest('/api/mobile/fan-community/network/preferences','PUT',
        {action,expected_version,discoverable,allow_follows,allow_messages}));
    },
    async findFanMembers(view:NetworkView,query='',member:string|null=null,offset=0){
      requireCommunityFan();
      const search=new URLSearchParams({view,query,offset:String(offset)});
      if(member){if(!networkId(member))throw new Error('Μη έγκυρο μέλος.');search.set('member',member);}
      return networkPage(await chatRequest('/api/mobile/fan-community/network/members?'+search));
    },
    async changeFanRelationship(member:string,action:NetworkAction){
      requireCommunityFan();
      if(!networkId(member))throw new Error('Μη έγκυρο μέλος.');
      const result=await chatRequest('/api/mobile/fan-community/network/members/'+member+'/relationships','POST',{action});
      if(!result||typeof result!=='object'||!('updated' in result)||result.updated!==true)throw new Error('Η αλλαγή δεν αποθηκεύτηκε.');
    },
    async fetchFanMail(member:string,before:number|null=null){
      requireCommunityFan();
      if(!networkId(member))throw new Error('Μη έγκυρο μέλος.');
      const started=performance.now();
      return networkMail(await chatRequest('/api/mobile/fan-community/network/members/'+member+'/messages'+(before?'?before='+before:'')),started);
    },
    async sendFanMail(member:string,client_id:string,body:string){
      requireCommunityFan();
      if(!networkId(member)||!networkId(client_id))throw new Error('Μη έγκυρο μήνυμα.');
      const started=performance.now();
      return networkMail(await chatRequest('/api/mobile/fan-community/network/members/'+member+'/messages','POST',{client_id,body}),started);
    },
    async listFanPosts(tag:string|null,offset=0){
      requireCommunityFan();
      const query=new URLSearchParams({offset:String(offset)});
      if(tag)query.set('tag',tag);
      return readFanPostPage(await chatRequest('/api/mobile/fan-community/posts?'+query));
    },
    async getFanPost(id:string){
      requireCommunityFan();
      if(!fanPostId(id))throw new Error('Μη έγκυρη ανάρτηση.');
      return readFanPost(await chatRequest('/api/mobile/fan-community/posts/'+id));
    },
    async saveFanPost(id:string,body:string,version:number){
      requireCommunityFan();
      if(!fanPostId(id))throw new Error('Μη έγκυρη ανάρτηση.');
      return readFanPost(await chatRequest('/api/mobile/fan-community/posts/'+id,'PUT',{body,expected_version:version}));
    },
    async removeFanPost(id:string,version:number){
      requireCommunityFan();
      if(!fanPostId(id))throw new Error('Μη έγκυρη ανάρτηση.');
      const result=await chatRequest('/api/mobile/fan-community/posts/'+id+'?version='+version,'DELETE');
      if(!result||typeof result!=='object'||!('deleted' in result)||result.deleted!==true)throw new Error('Αδυναμία διαγραφής.');
    },
    async getFanPostImage(id:string,slot:number){
      requireCommunityFan();
      if(!fanPostId(id)||!Number.isInteger(slot)||slot<1||slot>4)throw new Error('Μη έγκυρη εικόνα.');
      return await chatRequest('/api/mobile/fan-community/posts/'+id+'/images/'+slot,'GET',undefined,undefined,'jpeg') as Blob;
    },
    async changeFanPostImage(id:string,slot:number,version:number,file:File|null){
      requireCommunityFan();
      if(!fanPostId(id)||!Number.isInteger(slot)||slot<1||slot>4)throw new Error('Μη έγκυρη εικόνα.');
      const path='/api/mobile/fan-community/posts/'+id+'/images/'+slot+'?version='+version;
      if(!file)return readFanPost(await chatRequest(path,'DELETE'));
      if(!['image/jpeg','image/png','image/webp'].includes(file.type)||avatarFileError(file))throw new Error('Επίλεξε εικόνα JPG, PNG ή WebP έως 5 MiB.');
      const data=new FormData();
      data.append('file',file,file.name);
      return readFanPost(await chatRequest(path,'POST',data));
    },
    async getFanCommunityProfile(){
      requireCommunityFan();
      return readFanCommunityProfile(await chatRequest('/api/mobile/fan-community/profile'));
    },
    async saveFanCommunityProfile(changes:FanProfileChanges){
      requireCommunityFan();
      return readFanCommunityProfile(await chatRequest('/api/mobile/fan-community/profile','PUT',changes));
    },
    async getFanCommunityCover():Promise<Blob>{
      requireCommunityFan();
      return await chatRequest('/api/mobile/fan-community/profile/cover','GET',undefined,undefined,'jpeg') as Blob;
    },
    async updateFanCommunityCover(version:number,file:File|null){
      requireCommunityFan();
      const path='/api/mobile/fan-community/profile/cover?version='+encodeURIComponent(version);
      if(!file)return readFanCommunityProfile(await chatRequest(path,'DELETE'));
      if(!['image/jpeg','image/png','image/webp'].includes(file.type)||avatarFileError(file))throw new Error('Επίλεξε εικόνα JPG, PNG ή WebP έως 5 MiB.');
      const data=new FormData();
      data.append('file',file,file.name);
      return readFanCommunityProfile(await chatRequest(path,'POST',data));
    },
    async publishFamilyCoachReport(target:CoachFeedbackTarget,requestId:string,text:string):Promise<void> {
      if(state.user?.role!=='coach'||!state.user.current_role_available||
        !validCoachFeedbackTargets({items:[target]})||!requestId||
        !text.trim()||text.length>1600)throw new Error('Invalid family report.');
      const result=await chatRequest('/api/mobile/coach/players/'+encodeURIComponent(target.id)+'/family-reports',
        'POST',{organization_id:target.organization_id,request_id:requestId,text});
      if(!result||typeof result!=='object'||!('id' in result)||typeof result.id!=='string'||
        !/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(result.id)||
        !('player_id' in result)||result.player_id!==target.id||
        !('organization_id' in result)||result.organization_id!==target.organization_id)
        throw new Error('Unverified family report receipt.');
    },
    async getCoachFeedbackTargets():Promise<CoachFeedbackTargets> {
      if(state.user?.role!=='coach'||!state.user.current_role_available)
        throw new Error('Current verified coach role required.');
      const result=await chatRequest('/api/mobile/coach/feedback/targets');
      if(!validCoachFeedbackTargets(result))
        throw new Error('Unverified coach feedback player directory.');
      return result;
    },
    async createCoachFeedbackDraft(
      target:CoachFeedbackTarget,observation:string,focusPoint:string,
      language:'el'|'en'):Promise<CoachFeedbackDraft> {
      if(state.user?.role!=='coach'||!state.user.current_role_available||
        !validCoachFeedbackTargets({items:[target]})||
        !validCoachText(observation,5,500)||!validCoachText(focusPoint,5,500)||
        (language!=='el'&&language!=='en'))
        throw new Error('Invalid feedback draft or coach role.');
      const result=await chatRequest('/api/mobile/coach/feedback/drafts','POST',{
        organizationId:target.organization_id,playerId:target.id,
        observation,focusPoint,language
      });
      if(!validCoachDraft(result,target,language))
        throw new Error('Unverified feedback draft.');
      return result;
    },
    async approveCoachFeedbackDraft(
      draft:CoachFeedbackDraft,finalText:string):Promise<CoachFeedbackApproved> {
      if(state.user?.role!=='coach'||!state.user.current_role_available||
        draft.status!=='draft'||draft.version!==1||
        !validCoachText(finalText,30,1600))
        throw new Error('Invalid coach sign-off request.');
      const result=await chatRequest('/api/mobile/coach/feedback/drafts/'+
        encodeURIComponent(draft.id)+'/approve','POST',{version:1,finalText});
      if(!validCoachApproval(result,draft))
        throw new Error('Unverified coach sign-off.');
      return result;
    },
    async sendCoachFeedback(
      approved:CoachFeedbackApproved):Promise<CoachFeedbackSent> {
      if(state.user?.role!=='coach'||!state.user.current_role_available||
        approved.status!=='approved'||approved.version!==2||
        !approved.authorized_by_coach||approved.delivered)
        throw new Error('This feedback has not been approved by its coach.');
      const result=await chatRequest('/api/mobile/coach/feedback/drafts/'+
        encodeURIComponent(approved.id)+'/send','POST',{version:2});
      if(!validCoachSend(result,approved))
        throw new Error('Unverified coach feedback delivery.');
      return result;
    },
    async getPolls(organization:'lefteria_fc'|'lefteria_fc_academy'):Promise<unknown> {
      requirePollOwner(organization);
      const result=await chatRequest('/api/mobile/polls?organization_id='+encodeURIComponent(organization));
      requirePollOwner(organization);
      return result;
    },
    async votePoll(organization:'lefteria_fc'|'lefteria_fc_academy',pollId:string,optionIds:string[]):Promise<unknown> {
      requirePollOwner(organization);
      if(!/^[0-9a-fA-F-]{36}$/.test(pollId)||
        optionIds.length<1||optionIds.length>8||new Set(optionIds).size!==optionIds.length||
        optionIds.some(id=>!/^[0-9a-fA-F-]{36}$/.test(id)))
        throw new ApiFailure(422,'Άκυρη ψήφος.');
      const result=await chatRequest('/api/mobile/polls/'+pollId+'/vote?organization_id='+encodeURIComponent(organization),'POST',{option_ids:optionIds});
      requirePollOwner(organization);
      return result;
    },
    async getFanMatchBallot(fixtureId: string) {
      if (state.user?.role !== 'fan') throw new ApiFailure(403,'Απαιτείται ρόλος φιλάθλου.');
      return readMatchBallot(await chatRequest('/api/mobile/fixtures/'+encodeURIComponent(fixtureId)+'/mvp'),fixtureId);
    },
    async castFanMatchVote(fixtureId: string, playerId: string) {
      if (state.user?.role !== 'fan') throw new ApiFailure(403,'Απαιτείται ρόλος φιλάθλου.');
      const result=readMatchBallot(await chatRequest('/api/mobile/fixtures/'+encodeURIComponent(fixtureId)+'/mvp',
        'POST',{player_id:playerId}),fixtureId);
      if (result.my_vote_player_id!==playerId) throw new Error('Η ψήφος δεν επιβεβαιώθηκε.');
      return result;
    },
    async getFanReels(offset=0) {
      requireCommunityFan();
      if (!Number.isSafeInteger(offset)||offset<0) throw Error('Μη έγκυρη σελίδα.');
      return readReelPage(await chatRequest('/api/mobile/fan-reels?offset='+offset),offset,readReel);
    },
    async getFanReel(reelId:string) {
      requireCommunityFan();
      if (!reelUuid(reelId)) throw Error('Μη έγκυρο βίντεο.');
      const row=readReel(await chatRequest('/api/mobile/fan-reels/'+reelId));
      if (row.id.toLowerCase()!==reelId.toLowerCase()) throw Error('Το επιλεγμένο βίντεο δεν επαληθεύτηκε.');
      return row;
    },
    async setReelLike(reelId:string,liked:boolean) {
      requireCommunityFan();
      if(!reelUuid(reelId)) throw Error('Μη έγκυρο βίντεο.');
      return readReelLike(await chatRequest('/api/mobile/fan-reels/'+reelId+'/like','PUT',{liked}),liked);
    },
    async getReelComments(reelId:string,offset=0) {
      requireCommunityFan();
      if(!reelUuid(reelId)||!Number.isSafeInteger(offset)||offset<0) throw Error('Μη έγκυρη σελίδα.');
      return readReelPage(await chatRequest('/api/mobile/fan-reels/'+reelId+'/comments?offset='+offset),offset,readComment);
    },
    async saveReelComment(reelId:string,id:string,parent_id:string|null,text:string) {
      requireCommunityFan();
      const body=text.trim();
      if(!reelUuid(reelId)||!reelUuid(id)||(parent_id!==null&&!reelUuid(parent_id))||!body||body.length>1000)
        throw Error('Μη έγκυρο σχόλιο.');
      const row=readComment(await chatRequest('/api/mobile/fan-reels/'+reelId+'/comments/'+id,'PUT',{parent_id,body}));
      if(row.id!==id||!row.own||row.parent_id!==parent_id)throw Error('Το σχόλιο δεν επιβεβαιώθηκε.');
      return row;
    },
    async deleteReelComment(reelId:string,id:string) {
      requireCommunityFan();
      if(!reelUuid(reelId)||!reelUuid(id))throw Error('Μη έγκυρο σχόλιο.');
      await chatRequest('/api/mobile/fan-reels/'+reelId+'/comments/'+id,'DELETE',undefined,undefined,'empty');
    },
    async getFanPredictionFixtures(fixtureId?:string) {
      if (state.user?.role !== 'fan') throw new ApiFailure(403,'Απαιτείται ρόλος φιλάθλου.');
      const query=fixtureId ? '?'+new URLSearchParams({fixture_id:fixtureId}) : '';
      const rows=readPredictionFixtures(await chatRequest('/api/mobile/predictions/upcoming'+query));
      if(fixtureId && (rows.length>1 || rows.some(row=>row.fixture_id!==fixtureId)))
        throw new Error('Η πρόβλεψη δεν αντιστοιχεί στον αγώνα.');
      return rows;
    },
    async getFanPredictionBoard() {
      if (state.user?.role !== 'fan') throw new ApiFailure(403,'Απαιτείται ρόλος φιλάθλου.');
      return readPredictionBoard(await chatRequest('/api/mobile/predictions/leaderboard'));
    },
    async saveFanPrediction(fixtureId: string, guess: ScoreGuess) {
      if (state.user?.role !== 'fan') throw new ApiFailure(403,'Απαιτείται ρόλος φιλάθλου.');
      if (!fixtureId || !validScore(guess.home_score) || !validScore(guess.away_score))
        throw new Error('Μη έγκυρη πρόβλεψη.');
      const response = await chatRequest('/api/mobile/predictions','POST',{fixture_id:fixtureId,...guess});
      if (!response || typeof response !== 'object' || !('ok' in response) || response.ok !== true)
        throw new Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
    },
    async getPotmBallot():Promise<PotmBallot> {
      if(state.user?.role!=='fan'||!state.user.current_role_available)
        throw new ApiFailure(403,'Απαιτείται ενεργός λογαριασμός φιλάθλου.');
      const result=await chatRequest('/api/mobile/potm/ballot');
      if(!validPotmBallot(result))throw new Error('Unverified ballot.');
      return result;
    },
    async getPotmCandidates(month:string):Promise<PotmBallotCandidate[]> {
      if(state.user?.role!=='fan'||!state.user.current_role_available||!validPotmMonth(month)||!token)
        throw new ApiFailure(403,'Απαιτείται ενεργός λογαριασμός φιλάθλου.');
      const actor=state.user.id,savedToken=token,version=revision;
      const canonical=await chatRequest('/api/mobile/players-list');
      // Public projection only, no bearer, cookie or private identity in the request.
      const reply=await (options.fetch??globalThis.fetch)(options.baseUrl+'/api/public/sections?organization_id=lefteria_fc',{
        credentials:'omit',cache:'no-store',headers:{Accept:'application/json'}
      });
      if(!reply.ok)throw new ApiFailure(503,'Το δημοσιευμένο ρόστερ δεν είναι διαθέσιμο.');
      const raw:unknown=await reply.json();
      if(state.user?.id!==actor||state.user.role!=='fan'||!state.user.current_role_available||
         savedToken!==token||version!==revision)throw new ApiFailure(401,'Η συνεδρία άλλαξε.');
      return potmCandidateOptions(raw,canonical,month);
    },
    async savePotmBallot(previous:PotmBallot,playerId:string|null):Promise<PotmBallot> {
      if(state.user?.role!=='fan'||!state.user.current_role_available||!validPotmBallot(previous)||
         !previous.voting_open||(playerId!==null&&!validPotmPlayerId(playerId)))
        throw new ApiFailure(403,'Δεν επιτρέπεται η υποβολή ψήφου.');
      const result=await chatRequest('/api/mobile/potm/ballot','PUT',{
        month_key:previous.month_key,expected_revision:previous.revision,player_id:playerId
      });
      if(!validPotmMutationResult(previous,playerId,result))throw new Error('Unverified ballot update.');
      return result;
    },
    async getFanHubPlans(organization:FanHubOrganization):Promise<FanHubPlans>{
      if(state.user?.role!=='fan'||!state.user.current_role_available)
        throw new Error('Verified fan identity required.');
      const identity=state.user.id,savedToken=token,version=revision;
      if(!savedToken)throw new Error('No verified fan session.');
      const result=await chatRequest('/api/mobile/hub/fan-subscription/plans?organization_id='+
        encodeURIComponent(organization));
      if(state.user?.id!==identity||state.user.role!=='fan'||
         !state.user.current_role_available||token!==savedToken||revision!==version)
        throw new Error('Fan identity changed.');
      if(!validFanHubPlans(result,organization))
        throw new Error('Unverified subscription pricing.');
      return result;
    },
    async getFanHubSubscription(
      organization:FanHubOrganization):Promise<FanHubStatus>{
      if(state.user?.role!=='fan'||!state.user.current_role_available)
        throw new Error('Verified fan identity required.');
      const identity=state.user.id,savedToken=token,version=revision;
      if(!savedToken)throw new Error('Missing fan session.');
      const result=await chatRequest('/api/mobile/hub/fan-subscription?organization_id='+
        encodeURIComponent(organization));
      if(state.user?.id!==identity||state.user.role!=='fan'||
         !state.user.current_role_available||token!==savedToken||revision!==version)
        throw new Error('Fan identity changed.');
      if(!validFanHubStatus(result,organization))
        throw new Error('Unverified subscription status.');
      return result;
    },
    async startFanHubCheckout(organization:FanHubOrganization,
      track:FanHubTrack,email:string,firstName:string,lastName:string,
      consent:boolean,expectedAmountCents:number):Promise<FanHubCheckout>{
      if(state.user?.role!=='fan'||!state.user.current_role_available||
         !consent||!Number.isSafeInteger(expectedAmountCents)||
         expectedAmountCents<100||expectedAmountCents>1000000||
         !email.includes('@')||email.length>50||
         firstName.length>50||lastName.length>50)
        throw new Error('Valid fan consent and payer details are required.');
      const identity=state.user.id,savedToken=token,version=revision;
      if(!savedToken)throw new Error('Missing fan session.');
      const result=await chatRequest('/api/mobile/hub/fan-subscription/checkout',
        'POST',{organization_id:organization,track,email,
          first_name:firstName,last_name:lastName,consent:true,
          expected_amount_cents:expectedAmountCents});
      if(state.user?.id!==identity||state.user.role!=='fan'||
         !state.user.current_role_available||token!==savedToken||revision!==version)
        throw new Error('Fan identity changed.');
      if(!validFanHubCheckout(result))
        throw new Error('Unverified Payabl checkout.');
      return result;
    },
    async enrollFanWeeklyLessonDelivery(
      organization:FanHubOrganization,audience:FanHubAudience):Promise<FanHubDeliverySchedule>{
      if(state.user?.role!=='fan'||!state.user.current_role_available)
        throw new Error('Verified fan account required.');
      const identity=state.user.id,savedToken=token,version=revision;
      if(!savedToken)throw new Error('No verified fan session.');
      const result=await chatRequest('/api/mobile/hub/fan-learning/schedule',
        'POST',{organization_id:organization,audience});
      if(state.user?.id!==identity||state.user.role!=='fan'||
         !state.user.current_role_available||savedToken!==token||version!==revision)
        throw new Error('Fan identity changed.');
      if(!validFanHubDeliverySchedule(result,organization,audience))
        throw new Error('Unverified fan lesson schedule.');
      return result;
    },
    async getFanWeeklyLessonDeliveries(
      organization:FanHubOrganization,audience:FanHubAudience):Promise<FanHubDeliveryInbox>{
      if(state.user?.role!=='fan'||!state.user.current_role_available)
        throw new Error('Verified fan account required.');
      const identity=state.user.id,savedToken=token,version=revision;
      if(!savedToken)throw new Error('No verified fan session.');
      const result=await chatRequest('/api/mobile/hub/fan-learning/deliveries?organization_id='+
        encodeURIComponent(organization)+'&audience='+encodeURIComponent(audience));
      if(state.user?.id!==identity||state.user.role!=='fan'||
         !state.user.current_role_available||savedToken!==token||version!==revision)
        throw new Error('Fan identity changed.');
      if(!validFanHubDeliveryInbox(result,organization,audience))
        throw new Error('Unverified fan weekly delivery inbox.');
      return result;
    },
    async getFanHubNextLesson(
      organization:FanHubOrganization,audience:FanHubAudience):Promise<FanHubLessonPage>{
      if(state.user?.role!=='fan'||!state.user.current_role_available)
        throw new Error('Verified fan account required.');
      const identity=state.user.id,savedToken=token,version=revision;
      if(!savedToken)throw new Error('Missing fan session.');
      const result=await chatRequest('/api/mobile/hub/fan-learning/next?organization_id='+
        encodeURIComponent(organization)+'&audience='+encodeURIComponent(audience));
      if(state.user?.id!==identity||state.user.role!=='fan'||
         !state.user.current_role_available||token!==savedToken||revision!==version)
        throw new Error('Fan identity changed.');
      if(!validFanHubLesson(result,organization,audience))
        throw new Error('Unverified subscription lesson.');
      return result;
    },
    async completeFanHubLesson(page:FanHubLessonPage):Promise<FanHubLessonCompleted>{
      const item=page.next;
      if(state.user?.role!=='fan'||!state.user.current_role_available||!item||
         !validFanHubLesson(page,page.organization_id,page.audience))
        throw new Error('No eligible fan lesson.');
      const identity=state.user.id,savedToken=token,version=revision;
      if(!savedToken)throw new Error('Missing fan session.');
      const result=await chatRequest('/api/mobile/hub/fan-learning/complete','POST',{
        organization_id:page.organization_id,audience:page.audience,
        content_id:item.id,revision_id:item.revision_id
      });
      if(state.user?.id!==identity||state.user.role!=='fan'||
         !state.user.current_role_available||token!==savedToken||revision!==version)
        throw new Error('Fan identity changed.');
      if(!validFanHubCompleted(result,page))
        throw new Error('Unverified fan completion.');
      return result;
    },
    academyAgePathwaySession():AcademyAgeSession|null {
      const current=state.user,sessionToken=token,sessionRevision=revision;
      const isCurrent=()=>!!current&&!!sessionToken&&current.role==='player'&&state.status==='authenticated'&&
        state.user?.id===current.id&&state.user.phone===current.phone&&state.user.role==='player'&&
        state.user.current_role_available&&token===sessionToken&&revision===sessionRevision;
      if(!isCurrent())return null;
      const request=(path:typeof ACADEMY_AGE_PATHWAY|typeof ACADEMY_ADULT_PATHWAY,signal:AbortSignal)=>{
        if(signal.aborted||!isCurrent())throw new ApiFailure(401,'Η συνεδρία δεν επιβεβαιώθηκε.');
        return (options.fetch??globalThis.fetch)(options.baseUrl+path,{
          method:'GET',credentials:'same-origin',cache:'no-store',redirect:'error',signal,
          headers:{Authorization:`Bearer ${sessionToken}`,Accept:'application/json'}
        });
      };
      return {isCurrent,async read(signal,liveView){
        const valid=()=>!signal.aborted&&isCurrent()&&liveView();
        if(!valid())return null;
        try{
          const reply=await request(ACADEMY_AGE_PATHWAY,signal);
          const status=await readAcademyPathwayStatus(reply,signal,valid);
          if(!valid()||status===null)return null;
          if(status==='youth'){
            const current=()=>isCurrent()&&liveView()&&!signal.aborted;
            const invoke=(path:typeof ACADEMY_YOUTH_LESSON_STATE|typeof ACADEMY_YOUTH_LESSON_START|typeof ACADEMY_YOUTH_LESSON_READ|
              typeof ACADEMY_YOUTH_EXACT_REMINDERS|typeof ACADEMY_REMINDER_PREFERENCE|typeof ACADEMY_REMINDER_DISABLE,
              nextSignal:AbortSignal,body?:object)=>{
              if(nextSignal.aborted||!current())throw new ApiFailure(403,'Η διαδρομή δεν επιβεβαιώθηκε.');
              return (options.fetch??globalThis.fetch)(options.baseUrl+path,{
                method:body===undefined&&path!==ACADEMY_REMINDER_DISABLE?'GET':'POST',credentials:'same-origin',cache:'no-store',redirect:'error',signal:nextSignal,
                headers:{Authorization:`Bearer ${sessionToken}`,Accept:'application/json',
                  ...(body===undefined?{}:{'Content-Type':'application/json'})},
                body:body===undefined?undefined:JSON.stringify(body)
              });
            };
            const access:AcademyYouthLessonAccess={
              isCurrent:current,
              async state(nextSignal){
                try{
                  const wire=await boundedYouthJSON(await invoke(ACADEMY_YOUTH_LESSON_STATE,nextSignal),nextSignal,current,384);
                  return wire!==null&&current()&&!nextSignal.aborted?youthLessonState(wire):null;
                }catch{return null;}
              },
              async quietDelivery(action,nextSignal){
                try{
                  // Preserve explicit core operations without opting this route
                  // into claim-capable v3 delivery of any just-replaced unit.
                  const wire=await boundedYouthJSON(await invoke(ACADEMY_YOUTH_LESSON_READ,nextSignal,action),nextSignal,current,450_000);
                  if(wire===null||!current()||nextSignal.aborted)return null;
                  const decoded:unknown=JSON.parse(wire);
                  if(!validTrainingDelivery(decoded,action)||
                    Object.hasOwn(decoded,'quiz_reminders_enabled')||Object.hasOwn(decoded,'quiz_reminder')||
                    Object.hasOwn(decoded,'lesson_ready_notice')||Object.hasOwn(decoded,'quiz_ready_notice'))return null;
                  return decoded;
                }catch{return null;}
              },
              async preference(nextSignal){
                try{
                  const wire=await boundedYouthJSON(await invoke(ACADEMY_REMINDER_PREFERENCE,nextSignal),nextSignal,current,64);
                  return wire!==null&&current()&&!nextSignal.aborted?academyReminderPreference(wire):null;
                }catch{return null;}
              },
              async disableReminder(nextSignal){
                try{
                  const wire=await boundedYouthJSON(await invoke(ACADEMY_REMINDER_DISABLE,nextSignal),nextSignal,current,64);
                  return wire!==null&&current()&&!nextSignal.aborted&&academyReminderPreference(wire)===false;
                }catch{return false;}
              },
              async reminders(pair,nextSignal,wanted){
                if(!validYouthLessonId(pair.assignment_id)||!validYouthLessonId(pair.unit_version_id))return null;
                try{
                  const body={operation:wanted===undefined?'read':'set_reminders',
                    assignment_id:pair.assignment_id,unit_version_id:pair.unit_version_id,
                    ...(wanted===undefined?{}:{reminders_enabled:wanted})};
                  const wire=await boundedYouthJSON(await invoke(ACADEMY_YOUTH_EXACT_REMINDERS,nextSignal,body),nextSignal,current,450_000);
                  return wire!==null&&current()&&!nextSignal.aborted?youthExactReminderUnit(wire,pair,wanted):null;
                }catch{return null;}
              },
              async start(pair,nextSignal){
                if(!validYouthLessonId(pair.assignment_id)||!validYouthLessonId(pair.unit_version_id))return false;
                try{
                  const reply=await invoke(ACADEMY_YOUTH_LESSON_START,nextSignal,{
                    assignment_id:pair.assignment_id,unit_version_id:pair.unit_version_id
                  });
                  return await confirmYouthStart(reply,nextSignal,current)&&current()&&!nextSignal.aborted;
                }catch{return false;}
              }
            };
            return {status,access};
          }
          const access:AcademyAdultPathwayAccess={
            isCurrent:()=>isCurrent()&&liveView(),
            subscribe(invalidate){
              let invalid=false;
              return store.subscribe(()=>{
                if(!invalid&&!access.isCurrent()){invalid=true;invalidate();}
              });
            },
            request(path,init){
              if(path!==ACADEMY_ADULT_PATHWAY||!init.signal||!access.isCurrent())
                throw new ApiFailure(403,'Η διαδρομή δεν επιβεβαιώθηκε.');
              return request(ACADEMY_ADULT_PATHWAY,init.signal);
            }
          };
          // Separate exact bearer-only continuation capability, issued only
          // after the current server decision confirmed the adult Academy path.
          const continuation:AcademyYouthContinuationAccess={
            isCurrent:access.isCurrent,
            subscribe:access.subscribe,
            request(path,init){
              const {state:statePath,read,finish}=ACADEMY_YOUTH_CONTINUATION_ROUTES;
              const active=init.signal;
              const checking=path===statePath;
              if(!active||active.aborted||!continuation.isCurrent()||
                (!checking&&path!==read&&path!==finish)||init.method!==(checking?'GET':'POST'))
                throw new ApiFailure(403,'Η συνέχιση του μαθήματος δεν επιβεβαιώθηκε.');
              let body:string|undefined;
              if(checking){
                if(init.body!==undefined)throw new ApiFailure(400,'Δεν επιτρέπονται στοιχεία αναζήτησης.');
              }else{
                // Rebuild rather than forward caller request options, larger
                // objects, extra fields or ambiguous JSON to the native API.
                if(typeof init.body!=='string'||init.body.length>128)
                  throw new ApiFailure(400,'Το μάθημα δεν επιβεβαιώθηκε.');
                const input=JSON.parse(init.body) as unknown;
                if(!input||typeof input!=='object'||Array.isArray(input)||Object.keys(input).length!==2)
                  throw new ApiFailure(400,'Το μάθημα δεν επιβεβαιώθηκε.');
                const exact=parseContinuationState({...input,status:'can_continue'});
                if(!exact||exact.status!=='can_continue')throw new ApiFailure(400,'Το μάθημα δεν επιβεβαιώθηκε.');
                body=JSON.stringify({assignment_id:exact.assignment_id,unit_version_id:exact.unit_version_id});
                if(body!==init.body)throw new ApiFailure(400,'Το μάθημα δεν επιβεβαιώθηκε.');
              }
              return (options.fetch??globalThis.fetch)(options.baseUrl+path,{
                method:checking?'GET':'POST',credentials:'omit',cache:'no-store',redirect:'error',signal:active,
                headers:{Authorization:`Bearer ${sessionToken}`,Accept:'application/json',
                  ...(checking?{}:{'Content-Type':'application/json'}),
                  ...(path===read?{[ACADEMY_YOUTH_CONTINUATION_LOCALE_HEADER]:ACADEMY_YOUTH_CONTINUATION_LOCALE_VERSION}:{})},
                ...(body!==undefined?{body}:{})
              });
            }
          };
          // Issued only by the confirmed adult Academy branch. Two fixed
          // methods, no caller URI/options/body and no enabling capability.
          const currentAdult=access.isCurrent;
          async function readReminderPreference(disable:boolean,signal:AbortSignal):Promise<boolean|null>{
            const live=()=>currentAdult()&&!signal.aborted;
            if(!live())return null;
            try{
              const response=await (options.fetch??globalThis.fetch)(
                options.baseUrl+(disable?ACADEMY_REMINDER_DISABLE:ACADEMY_REMINDER_PREFERENCE),{
                  method:disable?'POST':'GET',credentials:'omit',cache:'no-store',redirect:'error',signal,
                  headers:{Authorization:`Bearer ${sessionToken}`,Accept:'application/json'}
                });
              const result=await readAcademyReminderPreference(response,signal,live);
              return live()&&(!disable||result===false)?result:null;
            }catch{return null;}
          }
          const reminderPreference:AcademyReminderPreferenceAccess={
            isCurrent:currentAdult,
            preference:signal=>readReminderPreference(false,signal),
            disableReminder:async signal=>await readReminderPreference(true,signal)===false
          };
          return {status,access,continuation,reminderPreference};
        }catch{return null;}
      }};
    },
    async trainingEnrollment(start=false):Promise<TrainingAccess> {
      const role=state.user?.role;
      if((role!=='player'&&role!=='fan')||!state.user?.current_role_available)
        return {state:'unavailable'};
      try{
        const result=await chatRequest('/api/mobile/hub/training-enrollment'+(start?'/start':''),start?'POST':'GET');
        if(!validTrainingEnrollment(result,role,start))throw new Error('Unverified training enrollment.');
        return {state:'available',enrollment:result};
      }catch(error){
        if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))
          return {state:'unavailable'};
        throw error;
      }
    },
    async trainingDelivery(request:TrainingDeliveryRequest):Promise<TrainingDelivery|null> {
      const role=state.user?.role;
      if((role!=='player'&&role!=='fan')||!state.user?.current_role_available)return null;
      try{
        const result=await chatRequest('/api/mobile/hub/training-delivery','POST',request,request.operation==='submit'
          ?{'X-Lefteria-Lesson-Notice':'3','X-Lefteria-Assessment-Feedback':'1'}:{'X-Lefteria-Lesson-Notice':'3'});
        if(!validTrainingDelivery(result,request))throw new Error('Unverified learning response.');
        return result;
      }catch(error){
        if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
        throw error;
      }
    },
    // A game capability is bound to the exact current authenticated actor,
    // token and controller generation. It cannot be reused after a role switch.
    educationalCelebrationSession() {
      const current=state.user,sessionToken=token,sessionRevision=revision;
      const isCurrent=()=>!!current&&!!sessionToken&&state.status==='authenticated'&&
        (current.role==='player'||current.role==='fan')&&state.user?.id===current.id&&
        state.user.role===current.role&&state.user.current_role_available&&
        token===sessionToken&&revision===sessionRevision;
      if(!isCurrent())return null;
      return {isCurrent,async read(code?:EducationCode):Promise<EducationalCelebrations|null>{
        if(!isCurrent())return null;
        try{
          const base='/api/mobile/hub/training-achievements/celebrations';
          const data=code===undefined?await chatRequest(base,'GET'):
            await chatRequest(base+'/acknowledge','POST',{code});
          if(!isCurrent()||!validEducationalCelebrations(data,code))return null;
          return data;
        }catch(error){
          if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
          throw error;
        }
      }};
    },
    educationalAchievementSession() {
      const current=state.user,sessionToken=token,sessionRevision=revision;
      const isCurrent=()=>!!current&&!!sessionToken&&state.status==='authenticated'&&
        (current.role==='player'||current.role==='fan')&&state.user?.id===current.id&&
        state.user.role===current.role&&state.user.current_role_available&&
        token===sessionToken&&revision===sessionRevision;
      if(!isCurrent())return null;
      return {isCurrent,async read():Promise<EducationalAchievements|null>{
        if(!isCurrent())return null;
        try{
          const data=await chatRequest('/api/mobile/hub/training-achievements','GET');
          if(!isCurrent())return null;
          if(!validEducationalAchievements(data))throw new Error('Unverified educational achievements.');
          return data;
        }catch(error){
          if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
          throw error;
        }
      }};
    },
    coachTrainingAttendanceSession(identityId: string, month: string) {
      const actor = state.user, bearer = token, sessionRevision = revision;
      const isCurrent = () => !!actor && !!bearer && actor.id === identityId && actor.role === 'coach' &&
        token === bearer && revision === sessionRevision && !state.busy && calendarScopeCurrent(actor, bearer, null);
      if (!isCalendarMonth(month) || !isCurrent()) return null;
      return {
        isCurrent,
        async read(signal: AbortSignal) {
          if (!isCurrent() || signal.aborted) throw new Error('Η συνεδρία άλλαξε.');
          try {
            const result = await api.GET('/api/mobile/coach/attendance/stats', {
              params: { query: { month } }, headers: authorization(), cache: 'no-store', signal
            });
            if (!isCurrent() || signal.aborted) throw new Error('Η συνεδρία άλλαξε.');
            const summary = parseCoachTrainingAttendance(responseData(result), month);
            if (!summary) throw new Error('Τα στοιχεία παρουσιών δεν επαληθεύτηκαν.');
            return summary;
          } catch (error) {
            if (!isCurrent() || signal.aborted) throw error;
            if (error instanceof ApiFailure) {
              if (error.status === 401) endSession(error.message);
              else if (error.status === 403 && error.code === 'account_unavailable') revokeCurrentRole(error.message);
              else if (error.status === 403) return null;
            }
            throw error;
          }
        }
      };
    },
    playerTeamSession(identityId:string):PlayerTeamSession|null {
      const actor=state.user,bearer=token,actorRevision=revision;
      let directory:PlayerTeamDirectory|null=null;
      const isCurrent=()=>!!actor&&!!bearer&&actor.id===identityId&&actor.role==='player'&&
        calendarScopeCurrent(actor,bearer,null)&&!state.busy&&revision===actorRevision&&
        state.user?.linked_player_id===actor.linked_player_id;
      if(!isCurrent())return null;
      const changed=()=>new Error('Η πρόσβαση στην ομάδα άλλαξε.');
      async function request<T>(signal:AbortSignal,send:()=>Promise<{data?:unknown;error?:unknown;response:Response}>,read:(raw:unknown)=>T|null) {
        if(!isCurrent()||signal.aborted)throw changed();
        try {
          const response=await send();
          if(!isCurrent()||signal.aborted)throw changed();
          return read(responseData(response));
        } catch(error) {
          if(!isCurrent()||signal.aborted)throw error;
          if(error instanceof ApiFailure) {
            if(error.status===401){endSession(error.message);return null;}
            if(error.status===403&&error.code==='account_unavailable'){revokeCurrentRole(error.message);return null;}
            if(error.status===403||error.status===404)return null;
          }
          throw error;
        }
      }
      const options=(signal:AbortSignal)=>({headers:authorization(),cache:'no-store' as const,signal});
      return {isCurrent,
        async teams(signal:AbortSignal):Promise<PlayerTeamDirectory|null> {
          directory=null;
          const result=await request(signal,()=>api.GET('/api/mobile/player/teams',options(signal)),
            raw=>readPlayerTeams(raw,identityId));
          if(!isCurrent()||signal.aborted)throw changed();
          if(result&&actor?.linked_player_id&&result.player_id!==actor.linked_player_id)return null;
          directory=result;
          return result;
        },
        detail(kind:PlayerTeamKind,teamId:string,signal:AbortSignal):Promise<PlayerTeamDetail|null> {
          const verified=directory;
          if(!verified||!verified.teams.some(team=>team.kind===kind&&team.id===teamId))return Promise.resolve(null);
          return request(signal,()=>api.GET('/api/mobile/player/teams/{kind}/{team_id}',{
            ...options(signal),params:{path:{kind,team_id:teamId}}
          }),raw=>directory===verified?readPlayerTeamDetail(raw,verified,kind,teamId,clubToday()):null);
        }
      };
    },
    guardianTeamSession(identityId:string, childId:string) {
      const actor=state.user, bearer=token, actorRevision=revision, linksRevision=familyRevision;
      const child=state.family?.children.find(item=>item.id===childId);
      const owner=child?.organization_id;
      const isCurrent=()=>!!actor && !!bearer && !!child && actor.id===identityId && actor.role==='parent' &&
        calendarScopeCurrent(actor,bearer,null) && !state.busy && revision===actorRevision &&
        familyRevision===linksRevision && state.familyStatus==='ready' && !state.familyRevokingPlayerId &&
        !!state.family?.children.some(item=>item.id===childId && item.organization_id===owner);
      if (!owner || !isCurrent()) return null;
      const changed=()=>new Error('Η πρόσβαση στην ομάδα άλλαξε.');
      async function request<T>(signal:AbortSignal, send:()=>Promise<{data?:unknown;error?:unknown;response:Response}>, read:(raw:unknown)=>T|null) {
        if (!isCurrent() || signal.aborted) throw changed();
        try {
          const result=await send();
          if (!isCurrent() || signal.aborted) throw changed();
          const data=read(responseData(result));
          if (data===null) throw new Error('Τα στοιχεία της ομάδας δεν επαληθεύτηκαν.');
          return data;
        } catch (error) {
          if (!isCurrent() || signal.aborted) throw error;
          if (error instanceof ApiFailure) {
            if (error.status===401) endSession(error.message);
            else if (error.status===403 && error.code==='account_unavailable') revokeCurrentRole(error.message);
            else if (error.status===403 || error.status===404) return null;
          }
          throw error;
        }
      }
      const options=(signal:AbortSignal)=>({headers:authorization(),cache:'no-store' as const,signal});
      return {isCurrent,
        list(signal:AbortSignal) {
          return request(signal,()=>api.GET('/api/mobile/family/children/{player_id}/teams',{
            ...options(signal),params:{path:{player_id:childId}}
          }),raw=>readParentTeams(raw,childId,owner));
        },
        detail(kind:TeamKind,teamId:string,signal:AbortSignal) {
          return request(signal,()=>api.GET('/api/mobile/family/children/{player_id}/teams/{kind}/{team_id}',{
            ...options(signal),params:{path:{player_id:childId,kind,team_id:teamId}}
          }),raw=>readParentTeamDetail(raw,childId,owner,kind,teamId,clubToday()));
        },
        parents(teamId:string,playerId:string,signal:AbortSignal) {
          if (playerId===childId) throw changed();
          return request(signal,()=>api.GET('/api/mobile/family/children/{child_id}/teams/{organization_id}/{team_id}/players/{player_id}/parents',{
            ...options(signal),params:{path:{child_id:childId,organization_id:owner,team_id:teamId,player_id:playerId}}
          }),readGuardianOptions);
        },
        invite(teamId:string,playerId:string,parentKey:string,signal:AbortSignal) {
          if (playerId===childId || !/^[a-f\d]{64}$/i.test(parentKey)) throw changed();
          return request(signal,()=>api.POST('/api/mobile/family/children/{child_id}/teams/{organization_id}/{team_id}/players/{player_id}/parent-conversation',{
            ...options(signal),params:{path:{child_id:childId,organization_id:owner,team_id:teamId,player_id:playerId}},body:{parent_key:parentKey}
          }),raw=>validPrivateConversation(raw) && raw.organization_id===owner && raw.group_id===teamId &&
            raw.partner_role==='parent' && raw.partner_id!==identityId ? raw.id : null);
        }
      };
    },
    athleticGoalsSession(identityId: string, childId?: string) {
      const actor = state.user, bearer = token, sessionRevision = revision, linksRevision = familyRevision;
      const role = childId === undefined ? 'player' : 'parent';
      const player = childId ?? actor?.linked_player_id;
      if (!actor || !bearer || !player || actor.id !== identityId || actor.role !== role) return null;
      const isCurrent = () => !state.busy && calendarScopeCurrent(actor, bearer, null) && revision === sessionRevision &&
        (role === 'player' ? state.user?.linked_player_id === player :
          familyRevision === linksRevision && state.familyStatus === 'ready' && state.familyRevokingPlayerId === null &&
          !!state.family?.children.some(child => child.id === player && child.organization_id === 'lefteria_fc_academy' && child.team_type === 'Academy'));
      if (!isCurrent()) return null;
      return {isCurrent, async read(signal: AbortSignal) {
        if (signal.aborted || !isCurrent()) throw new Error('Η πρόσβαση άλλαξε.');
        const options = {headers:authorization(), cache:'no-store' as const, signal};
        const response = role === 'player'
          ? await api.GET('/api/mobile/player/athletic-goals', options)
          : await api.GET('/api/mobile/family/children/{player_id}/athletic-goals', {...options,params:{path:{player_id:player}}});
        if (signal.aborted || !isCurrent()) throw new Error('Η πρόσβαση άλλαξε.');
        if (response.response.status === 401) endSession('Η συνεδρία έληξε.');
        if (response.response.status === 403 && role === 'player') return null;
        return memberAthleticGoals(responseData(response), identityId, player);
      }};
    },
    guardianChildProgressSession(identityId: string, playerId: string) {
      const actor = state.user, bearer = token, actorRevision = revision, linksRevision = familyRevision;
      const child = state.family?.children.find(item => item.id === playerId);
      const isCurrent = () => !!actor && !!bearer && !!child && actor.id === identityId && actor.role === 'parent' &&
        !state.busy && calendarScopeCurrent(actor, bearer, null) && revision === actorRevision &&
        familyRevision === linksRevision && state.familyStatus === 'ready' &&
        !!state.family?.children.some(item => item.id === playerId && item.organization_id === child.organization_id);
      if (!child || !isCurrent()) return null;
      return { isCurrent, async read(signal: AbortSignal) {
        if (!isCurrent() || signal.aborted) throw new Error('Η πρόσβαση άλλαξε.');
        try {
          const response = await api.GET('/api/mobile/family/children/{player_id}/training-progress', {
            params:{path:{player_id:playerId}}, headers:authorization(), cache:'no-store', signal
          });
          if (!isCurrent() || signal.aborted) throw new Error('Η πρόσβαση άλλαξε.');
          const data = responseData(response);
          if (!verifiedGuardianChildProgress(data, playerId, child.organization_id)) throw new Error('Τα στοιχεία δεν επαληθεύτηκαν.');
          return data;
        } catch (error) {
          if (!isCurrent() || signal.aborted) throw error;
          if (error instanceof ApiFailure) {
            if (error.status === 401) endSession(error.message);
            else if (error.status === 403 && error.code === 'account_unavailable') revokeCurrentRole(error.message);
            else if (error.status === 403 || error.status === 404) return null;
          }
          throw error;
        }
      }};
    },
    guardianLearningSummarySession(identityId:string,playerId:string){
      const actor=state.user,sessionToken=token,sessionRevision=revision,verifiedFamilyRevision=familyRevision;
      const isCurrent=()=>!!actor&&!!sessionToken&&actor.id===identityId&&actor.role==='parent'&&
        state.status==='authenticated'&&!state.busy&&state.user?.id===actor.id&&state.user.role==='parent'&&
        state.user.current_role_available&&token===sessionToken&&revision===sessionRevision&&
        familyRevision===verifiedFamilyRevision&&state.familyStatus==='ready'&&state.familyRevokingPlayerId===null&&
        !!state.family?.children.some(ch=>ch.id===playerId&&ch.organization_id==='lefteria_fc_academy'&&ch.team_type==='Academy');
      if(!isCurrent())return null;
      return Object.freeze({isCurrent,async read():Promise<GuardianLearningSummary|null>{
        if(!isCurrent()||(typeof document!=='undefined'&&document.visibilityState!=='visible'))return null;
        try{
          const data=await chatRequest('/api/mobile/hub/training-guardian-learning/summary','POST',{player_id:playerId});
          return isCurrent()?parseGuardianLearningSummary(data):null;
        }catch{return null;}
      }});
    },
    guardianSportingConsentSession(identityId:string,playerId:string) {
      const actor=state.user,sessionToken=token,sessionRevision=revision,verifiedFamilyRevision=familyRevision;
      const isCurrent=()=>!!actor&&!!sessionToken&&actor.id===identityId&&actor.role==='parent'&&
        state.status==='authenticated'&&!state.busy&&state.user?.id===actor.id&&state.user.role==='parent'&&
        state.user.current_role_available&&token===sessionToken&&revision===sessionRevision&&
        familyRevision===verifiedFamilyRevision&&state.familyStatus==='ready'&&state.familyRevokingPlayerId===null&&
        !!state.family?.children.some(ch=>ch.id===playerId&&ch.organization_id==='lefteria_fc_academy'&&ch.team_type==='Academy');
      if(!isCurrent())return null;
      const key=JSON.stringify([identityId,playerId]);
      const visible=()=>isCurrent()&&(typeof document==='undefined'||document.visibilityState==='visible');
      return Object.freeze({isCurrent,async consent(decision?:SportingConsentDecision):Promise<SportingConsent|null>{
        if(!visible()||(decision!==undefined&&!validSportingDecision(decision)))return null;
        const pending=sportingDecisions.get(key);
        if(pending){
          if(decision)return null;
          await pending;
          if(!visible()||sportingDecisions.has(key))return null;
        }
        let release:(()=>void)|undefined;
        const saving=decision?new Promise<void>(resolve=>{release=resolve;}):null;
        if(saving)sportingDecisions.set(key,saving);
        try{
          const body=decision?{player_id:playerId,operation:decision.operation,policy_version:decision.policy_version,
            revision:decision.revision,request_id:decision.request_id}:{player_id:playerId,operation:'read'};
          const data=await chatRequest('/api/mobile/family/sporting-publication/consent','POST',body);
          if(!visible()||!validSportingConsent(data,playerId))return null;
          if(decision&&data.revision<=decision.revision)return null;
          return data;
        }catch(error){
          if(!isCurrent()||error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===404||error.status===503))return null;
          throw error;
        }finally{
          if(saving&&sportingDecisions.get(key)===saving)sportingDecisions.delete(key);
          release?.();
        }
      }});
    },
    guardianEducationalShareSession(playerId:string) {
      const current=state.user,sessionToken=token,sessionRevision=revision;
      const isCurrent=()=>!!current&&!!sessionToken&&state.status==='authenticated'&&
        current.role==='parent'&&state.user?.id===current.id&&state.user.role===current.role&&
        state.user.current_role_available&&token===sessionToken&&revision===sessionRevision&&
        state.familyStatus==='ready'&&!!state.family?.children.some(ch=>ch.id===playerId&&
          ch.organization_id==='lefteria_fc_academy'&&ch.team_type==='Academy');
      if(!isCurrent())return null;
      async function consent(decision?:GuardianShareDecision):Promise<GuardianShareConsent|null>{
        if(!isCurrent())return null;
        try{
          const body=decision?{player_id:playerId,operation:decision.operation,revision:decision.revision,request_id:decision.request_id}:
            {player_id:playerId,operation:'read'};
          const data=await chatRequest('/api/mobile/hub/training-achievements/guardian/consent','POST',body);
          if(!isCurrent()||!validGuardianShareConsent(data))return null;
          return data;
        }catch(error){
          if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
          throw error;
        }
      }
      return {isCurrent,consent,async earned():Promise<GuardianEarnedBadges|null>{
        if(!isCurrent())return null;
        try{
          const data=await chatRequest('/api/mobile/hub/training-achievements/guardian/earned','POST',{player_id:playerId});
          if(!isCurrent()||!validGuardianEarnedBadges(data))return null;
          return data;
        }catch(error){
          if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
          throw error;
        }
      },async authorize(code:EducationCode,format:ShareCardFormat):Promise<unknown>{
        if(!isCurrent())return null;
        try{
          const data=await chatRequest('/api/mobile/hub/training-achievements/guardian/share','POST',{player_id:playerId,code,format});
          if(!isCurrent()||!authorizedEducationalShareCard(data,code,format))return null;
          return data;
        }catch(error){
          if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
          throw error;
        }
      }};
    },
    educationalShareSession() {
      const current=state.user,sessionToken=token,sessionRevision=revision;
      const isCurrent=()=>!!current&&!!sessionToken&&state.status==='authenticated'&&
        current.role==='fan'&&state.user?.id===current.id&&state.user.role===current.role&&
        state.user.current_role_available&&token===sessionToken&&revision===sessionRevision;
      if(!isCurrent())return null;
      return {isCurrent,async authorize(code:EducationCode,format:ShareCardFormat):Promise<unknown>{
        if(!isCurrent())return null;
        try{
          const data=await chatRequest('/api/mobile/hub/training-achievements/share','POST',{code,format});
          if(!isCurrent()||!authorizedEducationalShareCard(data,code,format))return null;
          return data;
        }catch(error){
          if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
          throw error;
        }
      }};
    },
    passingGameSession() {
      const current=state.user,sessionToken=token,sessionRevision=revision;
      const isCurrent=()=>!!current&&!!sessionToken&&state.status==='authenticated'&&
        (current.role==='player'||current.role==='fan')&&state.user?.id===current.id&&
        state.user.role===current.role&&state.user.current_role_available&&
        token===sessionToken&&revision===sessionRevision;
      if(!isCurrent())return null;
      async function quietHours(role:'player'|'fan',path:string,hash:string,request:TrainingPushQuietHoursRequest):Promise<TrainingPushQuietHours|null>{
        if(current?.role!==role||!isCurrent()||typeof hash!=='string'||hash.length!==64||!/^[a-f0-9]{64}$/.test(hash)||
          !validTrainingPushQuietHoursRequest(request))return null;
        // Copy the exact fields before awaiting. A draft mutated during
        // the request must not change the expected server projection.
        const sent:TrainingPushQuietHoursRequest=request.operation==='set'
          ?{operation:'set',timezone_name:request.timezone_name,quiet_start_minute:request.quiet_start_minute,
            quiet_end_minute:request.quiet_end_minute}
          :{operation:request.operation};
        try{
          const data=await chatRequest(path,'POST',{hash,...sent});
          if(!isCurrent())return null;
          if(!validTrainingPushQuietHours(data,sent))throw new Error('Unverified educational notification quiet hours.');
          return data;
        }catch(error){
          if(!isCurrent()||error instanceof ApiFailure&&
            ([401,403,404].includes(error.status)||error.status===503&&sent.operation==='read'))return null;
          throw error;
        }
      }
      return Object.freeze({
        isCurrent,
        async signalCohortDemand():Promise<void>{
          if(current?.role!=='player'||!isCurrent())return;
          const time=now();
          if(cohortSignalRevision===sessionRevision&&time<cohortSignalAfter)return;
          // Set before the request to coalesce concurrent checks and failures.
          cohortSignalRevision=sessionRevision;cohortSignalAfter=time+15*60*1000;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/cohort-demand','POST');
            if(!isCurrent())return;
            if(!data||typeof data!=='object'||Array.isArray(data)||Object.keys(data).length!==1||
              !('status' in data)||data.status!=='accepted')return;
          }catch{/* Optional internal signal: never block the approved learning activity. */}
        },
        async materialAcknowledgment(target?:MaterialAcknowledgmentTarget):Promise<MaterialAcknowledgment|null>{
          if(!isCurrent())return null;
          try{
            const data=target?await chatRequest('/api/mobile/hub/football-iq/passing/material/acknowledgment','POST',target):
              await chatRequest('/api/mobile/hub/football-iq/passing/material/acknowledgment','GET');
            if(!isCurrent())return null;
            if(!validMaterialAcknowledgment(data)||target&&acknowledgedFor(data,target)!==true)
              throw new Error('Unverified Football IQ material acknowledgment.');
            return data;
          }catch(error){
            if(error instanceof ApiFailure&&[401,403,404,409,503].includes(error.status))return null;
            throw error;
          }
        },
        async materialPushPreference(hash:string,enabled:boolean|null):Promise<boolean|null>{
          if(current?.role!=='player'||!isCurrent()||!/^[a-f0-9]{64}$/.test(hash))return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/material/push-preference','POST',{endpoint_hash:hash,enabled});
            if(!isCurrent())return null;
            if(!data||typeof data!=='object'||Array.isArray(data)||Object.keys(data).length!==1||
              !('enabled' in data)||typeof data.enabled!=='boolean'||enabled!==null&&data.enabled!==enabled)
              throw new Error('Unverified educational notification preference.');
            return data.enabled;
          }catch(error){
            if(error instanceof ApiFailure&&[401,403,404,503].includes(error.status))return null;
            throw error;
          }
        },
        async fanMaterialPushConfig():Promise<string|null>{
          if(current?.role!=='fan'||!isCurrent())return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/material/fan-push-config','GET');
            if(!isCurrent())return null;
            if(!data||typeof data!=='object'||Array.isArray(data)||Object.keys(data).length!==1||
               !('public_key' in data)||typeof data.public_key!=='string'||!/^[A-Za-z0-9_-]{80,128}$/.test(data.public_key))
              throw new Error('Unverified educational device configuration.');
            return data.public_key;
          }catch(error){
            if(error instanceof ApiFailure&&[401,403,404,503].includes(error.status))return null;
            throw error;
          }
        },
        async fanMaterialPushDevice(hash:string,enabled:boolean|null,endpoint:string|null):Promise<boolean|null>{
          if(current?.role!=='fan'||!isCurrent()||!/^[a-f0-9]{64}$/.test(hash)||
            (enabled===true?(typeof endpoint!=='string'||endpoint.length>2048):endpoint!==null))return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/material/fan-push-device','POST',{endpoint_hash:hash,enabled,endpoint});
            if(!isCurrent())return null;
            if(!data||typeof data!=='object'||Array.isArray(data)||Object.keys(data).length!==1||
              !('enabled' in data)||typeof data.enabled!=='boolean'||enabled!==null&&data.enabled!==enabled)
              throw new Error('Unverified educational notification preference.');
            return data.enabled;
          }catch(error){
            if(error instanceof ApiFailure&&[401,403,404,503].includes(error.status))return null;
            throw error;
          }
        },
        materialPushQuietHours(hash:string,request:TrainingPushQuietHoursRequest):Promise<TrainingPushQuietHours|null>{
          return quietHours('player','/api/mobile/hub/football-iq/passing/material/push-quiet-hours',hash,request);
        },
        fanMaterialPushQuietHours(hash:string,request:TrainingPushQuietHoursRequest):Promise<TrainingPushQuietHours|null>{
          return quietHours('fan','/api/mobile/hub/football-iq/passing/material/fan-push-quiet-hours',hash,request);
        },
        async materialAvailability():Promise<PassingMaterialAvailability|null>{
          if(!isCurrent())return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/material/availability','GET');
            if(!isCurrent())return null;
            if(!validPassingMaterialAvailability(data))throw new Error('Unverified Football IQ material availability.');
            return data;
          }catch(error){
            if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503||error.status===404))return null;
            throw error;
          }
        },
        async material():Promise<PassingMaterial|null>{
          if(!isCurrent())return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/material','GET');
            if(!isCurrent())return null;
            if(!validPassingMaterial(data))throw new Error('Unverified Football IQ material.');
            return data;
          }catch(error){
            if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
            throw error;
          }
        },
        async recommendation():Promise<PassingRecommendation|null>{
          if(!isCurrent())return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/recommendation','GET');
            if(!isCurrent())return null;
            if(!validPassingRecommendation(data))throw new Error('Unverified Football IQ recommendation.');
            return data;
          }catch(error){
            if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
            throw error;
          }
        },
        async history():Promise<PassingHistory|null>{
          if(!isCurrent())return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing/history','GET');
            if(!isCurrent())return null;
            if(!validPassingHistory(data))throw new Error('Unverified Football IQ history.');
            return data;
          }catch(error){
            if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
            throw error;
          }
        },
        async game(request:PassingGameRequest):Promise<PassingGameResult|null>{
          if(!isCurrent())return null;
          try{
            const data=await chatRequest('/api/mobile/hub/football-iq/passing','POST',request);
            if(!isCurrent())return null;
            if(!validPassingGame(data,request))throw new Error('Unverified Football IQ game.');
            return data;
          }catch(error){
            if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503))return null;
            throw error;
          }
        },
        async submit(request:PassingSubmission):Promise<unknown>{
          if(!isCurrent())throw new Error('Football IQ session changed.');
          const data=await chatRequest('/api/mobile/hub/football-iq/passing/submit','POST',request);
          if(!isCurrent())throw new Error('Football IQ session changed.');
          return data;
        }
      });
    },
    async trainingAutoRelease(wanted?:boolean):Promise<TrainingAutoReleasePreference|null> {
      const current=state.user;
      if(!current||(current.role!=='fan'&&current.role!=='player')||!current.current_role_available)return null;
      const expectedToken=token,expectedRevision=revision;
      try{
        const result=await chatRequest('/api/mobile/hub/training-delivery','POST',wanted===undefined
          ? {operation:'read_auto_release'}:{operation:'set_auto_release',auto_release_enabled:wanted},
          {'X-Lefteria-Lesson-Notice':current.role==='player'?'5':'4'});
        if(state.user?.id!==current.id||state.user.role!==current.role||!state.user.current_role_available||
          token!==expectedToken||revision!==expectedRevision)return null;
        if(!validTrainingAutoRelease(result,wanted))throw new Error('Unverified automatic delivery preference.');
        return result;
      }catch(error){
        if(error instanceof ApiFailure&&(error.status===401||error.status===403||error.status===503||
          (wanted===undefined&&error.status===422)))return null;
        throw error;
      }
    },
    async getPlayerClassrooms(
      organization:PlayerQuizOrganization):Promise<PlayerClassroomPage> {
      if(state.user?.role!=='player'||!state.user.current_role_available)
        throw new Error('Verified player role required.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorToken)throw new Error('No verified player session.');
      const result=await chatRequest('/api/mobile/hub/player-classrooms?organization_id='+
        encodeURIComponent(organization));
      if(state.user?.id!==actorId||state.user.role!=='player'||
         !state.user.current_role_available||token!==actorToken||
         revision!==actorRevision)throw new Error('Player identity changed.');
      if(!validPlayerClassroomPage(result,organization))
        throw new Error('Unverified player classroom response.');
      return result;
    },
    async startPlayerWeeklyQuiz(
      organization:PlayerQuizOrganization):Promise<PlayerQuizStart> {
      if(state.user?.role!=='player'||!state.user.current_role_available)
        throw new Error('Active player role required.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorToken)throw new Error('No verified player session.');
      const result=await chatRequest('/api/mobile/hub/player-quizzes/start?organization_id='+
        encodeURIComponent(organization),'POST');
      if(state.user?.id!==actorId||state.user.role!=='player'||
         !state.user.current_role_available||token!==actorToken||
         revision!==actorRevision)throw new Error('Quiz identity changed.');
      if(!validPlayerQuizStart(result,organization))
        throw new Error('Unverified quiz enrollment.');
      return result;
    },
    async getPlayerWeeklyQuiz(
      organization:PlayerQuizOrganization):Promise<PlayerQuizPage> {
      if(state.user?.role!=='player'||!state.user.current_role_available)
        throw new Error('Active player role required.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorToken)throw new Error('No verified player session.');
      const result=await chatRequest('/api/mobile/hub/player-quizzes/next?organization_id='+
        encodeURIComponent(organization));
      if(state.user?.id!==actorId||state.user.role!=='player'||
         !state.user.current_role_available||token!==actorToken||
         revision!==actorRevision)throw new Error('Quiz identity changed.');
      if(!validPlayerQuizPage(result,organization))
        throw new Error('Unverified player quiz.');
      return result;
    },
    async submitPlayerWeeklyQuiz(organization:PlayerQuizOrganization,quiz:PlayerQuiz,
      answers:readonly PlayerQuizAnswer[]):Promise<PlayerQuizScore> {
      if(state.user?.role!=='player'||!state.user.current_role_available||
         !validPlayerQuizAnswers(quiz,answers))
        throw new Error('Complete each quiz question before submitting.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorToken)throw new Error('No verified player session.');
      const result=await chatRequest('/api/mobile/hub/player-quizzes/submit?organization_id='+
        encodeURIComponent(organization),'POST',{
          quiz_id:quiz.id,answers
        });
      if(state.user?.id!==actorId||state.user.role!=='player'||
         !state.user.current_role_available||token!==actorToken||
         revision!==actorRevision)throw new Error('Quiz identity changed.');
      if(!validPlayerQuizScore(result,organization,quiz))
        throw new Error('Unverified quiz score.');
      return result;
    },
    async getPublishedHubEducation(
      organization:'lefteria_fc'|'lefteria_fc_academy',offset=0):Promise<PublishedHubPage> {
      const role=state.user?.role;
      if((role!=='parent'&&role!=='player')||!state.user?.current_role_available)
        throw new Error('A verified parent or player role is required.');
      if((organization!=='lefteria_fc'&&organization!=='lefteria_fc_academy')||
         !Number.isSafeInteger(offset)||offset<0||offset>1000)
        throw new Error('Invalid published education query.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorToken)throw new Error('Missing verified mobile token.');
      const result=await chatRequest('/api/mobile/hub/education?organization_id='+
        encodeURIComponent(organization)+'&offset='+offset);
      if(state.user?.id!==actorId||state.user.role!==role||
         !state.user.current_role_available||token!==actorToken||
         revision!==actorRevision)
        throw new Error('Identity changed during education request.');
      if(!validPublishedHubPage(result,role,organization))
        throw new Error('Unverified published education response.');
      return result;
    },
    async enrollPersonalLessonSchedule(
      organization:'lefteria_fc'|'lefteria_fc_academy'):Promise<PersonalLessonSchedule>{
      const role=state.user?.role;
      if((role!=='parent'&&role!=='player')||!state.user?.current_role_available)
        throw new Error('Verified parent/player role required.');
      const id=state.user.id,oldToken=token,oldRevision=revision;
      if(!oldToken)throw new Error('No verified session.');
      const result=await chatRequest('/api/mobile/hub/learning/schedule?organization_id='+
        encodeURIComponent(organization),'POST');
      if(state.user?.id!==id||state.user.role!==role||
         !state.user.current_role_available||oldToken!==token||
         oldRevision!==revision)
        throw new Error('Learning identity changed.');
      if(!validPersonalLessonSchedule(result,organization,role))
        throw new Error('Unverified lesson schedule.');
      return result;
    },
    async getPersonalLessonDeliveries(
      organization:'lefteria_fc'|'lefteria_fc_academy'):Promise<PersonalLessonInbox>{
      const role=state.user?.role;
      if((role!=='parent'&&role!=='player')||!state.user?.current_role_available)
        throw new Error('Verified parent/player role required.');
      const id=state.user.id,oldToken=token,oldRevision=revision;
      if(!oldToken)throw new Error('No verified session.');
      const result=await chatRequest('/api/mobile/hub/learning/deliveries?organization_id='+
        encodeURIComponent(organization));
      if(state.user?.id!==id||state.user.role!==role||
         !state.user.current_role_available||oldToken!==token||
         oldRevision!==revision)
        throw new Error('Learning identity changed.');
      if(!validPersonalLessonInbox(result,organization,role))
        throw new Error('Unverified lesson deliveries.');
      return result;
    },
    async getNextHubLesson(
      organization:'lefteria_fc'|'lefteria_fc_academy'):Promise<PublishedHubNextPage> {
      const role=state.user?.role;
      if((role!=='parent'&&role!=='player')||!state.user?.current_role_available)
        throw new Error('Verified parent or player role required.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorToken)throw new Error('No verified session.');
      const result=await chatRequest('/api/mobile/hub/learning/next?organization_id='+
        encodeURIComponent(organization));
      if(state.user?.id!==actorId||state.user.role!==role||
         !state.user.current_role_available||token!==actorToken||
         revision!==actorRevision)
        throw new Error('Identity changed during learning request.');
      if(!validPublishedHubNext(result,role,organization))
        throw new Error('Unverified learning response.');
      return result;
    },
    async completeNextHubLesson(page:PublishedHubNextPage):Promise<PublishedHubCompletion> {
      const role=state.user?.role,lesson=page.next;
      if((role!=='parent'&&role!=='player')||!state.user?.current_role_available||
         !validPublishedHubNext(page,role,page.organization_id)||!lesson)
        throw new Error('No authorized lesson to complete.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorToken)throw new Error('No verified session.');
      const result=await chatRequest('/api/mobile/hub/learning/complete?organization_id='+
        encodeURIComponent(page.organization_id),'POST',{
          content_id:lesson.id,revision_id:lesson.revision_id
        });
      if(state.user?.id!==actorId||state.user.role!==role||
         !state.user.current_role_available||token!==actorToken||
         revision!==actorRevision)
        throw new Error('Identity changed during learning completion.');
      if(!validPublishedHubCompletion(result,page))
        throw new Error('Unverified completion response.');
      return result;
    },
    async getPlayerCoachFeedback(offset=0):Promise<PlayerCoachFeedbackPage> {
      if(state.user?.role!=='player'||!state.user.current_role_available)
        throw new Error('Player role is required for private coach feedback.');
      if(!Number.isSafeInteger(offset)||offset<0||offset>10000)
        throw new Error('Invalid coach feedback offset.');
      const actorId=state.user.id,actorToken=token,actorRevision=revision;
      if(!actorId||!actorToken)throw new Error('Missing verified player identity.');
      const result=await chatRequest('/api/mobile/player/coach-feedback?offset='+offset);
      // A same-role player identity switch can happen while this request
      // is in flight. Never return previous identity data to the new user.
      if(state.user?.role!=='player'||!state.user.current_role_available||
         state.user.id!==actorId||token!==actorToken||revision!==actorRevision)
        throw new Error('Player identity changed during private feedback request.');
      if(!validPlayerCoachFeedbackPage(result))
        throw new Error('Unverified private coach feedback response.');
      return result;
    },
    // Read-only calendar snapshot for the actions panel. Do not mutate the
    // calendar tab's selected child, cached items, paging or RSVP state.
    async getMemberActionCalendar(month:string,playerId?:string):Promise<MobileCalendar> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity||!isCalendarMonth(month)||
        (playerId!==undefined&&(identity.role!=='parent'||!playerId.trim()||playerId.length>128)))
        throw new Error('Invalid action calendar scope.');
      const query=new URLSearchParams({month,offset:'0'});
      if(playerId!==undefined)query.set('player_id',playerId);
      const raw=await chatRequest('/api/mobile/calendar?'+query.toString());
      if(!calendarScopeCurrent(identity,bearer,owner)||
        (identity.role==='management'&&state.organization?.requires_organization_selection)||
        !validCalendar(raw as MobileCalendar,identity,month,playerId,0))
        throw new Error('Unverified action calendar.');
      return raw as MobileCalendar;
    },
    async getPendingFamilyInvitationCount():Promise<number> {
      if(state.user?.role!=='fan')throw new Error('Family recipient scope required.');
      return pendingFamilyInvitationCount(await chatRequest('/api/mobile/family/invitations'));
    },
    async getPendingPrivateInvitationCount():Promise<number> {
      const identity=state.user,owner=state.organization?.organization_id??null;
      if(!identity||!canOpenPrivateChat(identity.role)||
        (identity.role==='management'&&!managementReady(state.organization)))
        throw new Error('Private invitation scope required.');
      const result=await chatRequest('/api/mobile/private/conversations');
      if(!validPrivateInbox(result)||
        (identity.role==='management'&&(state.organization?.organization_id!==owner||
          state.organization?.requires_organization_selection)))
        throw new Error('Unverified private invitation response.');
      return pendingPrivateInvitations(result.conversations,identity.role,owner);
    },
    async acknowledgeAchievementCelebrations(keys:string[]):Promise<void> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity||identity.role!=='player'||!validCelebrationKeys(keys))throw new Error('Invalid achievement acknowledgement.');
      const result=await chatRequest('/api/mobile/profile/matchday-awards/acknowledge','POST',{keys});
      if(!calendarScopeCurrent(identity,bearer,owner)||!result||typeof result!=='object'||
        !('acknowledged' in result)||!validCelebrationKeys(result.acknowledged)||
        result.acknowledged.length!==keys.length||keys.some(key=>!(result.acknowledged as string[]).includes(key)))
        throw new Error('Achievement acknowledgement was not verified.');
    },
    async getMatchdayAwards(offset=0):Promise<MatchdayAwardsPage> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity||(identity.role!=='player'&&identity.role!=='parent')||!Number.isSafeInteger(offset)||offset<0||offset>100000)
        throw new Error('Δεν υπάρχει ενεργή πρόσβαση στα βραβεία.');
      const result=await chatRequest('/api/mobile/profile/matchday-awards?offset='+offset);
      if(!calendarScopeCurrent(identity,bearer,owner)||!validMatchdayAwards(result,offset))
        throw new Error('Τα βραβεία δεν επαληθεύτηκαν.');
      return result;
    },
    async getMatchday(item:MobileCalendarItem,command?:MatchdayCommand):Promise<Matchday> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      const current=state.calendarStatus==='ready'&&state.calendar?.items.find(candidate=>
        candidate.kind==='match'&&candidate.id===item.id&&candidate.organization_id===item.organization_id);
      if(!identity||(identity.role!=='parent'&&identity.role!=='player')||!current||current.is_cancelled||
        !['completed','finished','ft','final'].includes((current.status??'').toLowerCase()))
        throw new Error('Δεν υπάρχει ενεργή πρόσβαση στον ολοκληρωμένο αγώνα.');
      const result=await chatRequest('/api/mobile/calendar/match/'+encodeURIComponent(current.id)+'/matchday',command?'POST':'GET',command);
      if(!calendarScopeCurrent(identity,bearer,owner)||!validMatchday(result,current.id,current.organization_id)||
        (command?.action==='vote'&&result.my_vote_player_id!==command.player_id)||
        (command?.action==='submit'&&!result.reports.some(r=>r.request_id===command.request_id&&r.player_id===command.player_id&&r.minutes_played===command.minutes_played&&r.goals===command.goals&&r.assists===command.assists&&
          (r.home_score??null)===(command.home_score??null)&&(r.away_score??null)===(command.away_score??null))))
        throw new Error('Η απάντηση του αγώνα δεν επαληθεύτηκε.');
      return result;
    },
    async getStaffMatchday(item:MobileCalendarItem,review?:MatchdayReview):Promise<StaffMatchday> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      const current=state.calendarStatus==='ready'&&state.calendar?.items.find(candidate=>
        candidate.kind==='match'&&candidate.id===item.id&&candidate.organization_id===item.organization_id);
      if(!identity||(identity.role!=='coach'&&identity.role!=='management')||!current||current.is_cancelled||
        (identity.role==='management'&&!managementOwner(state.organization,current.organization_id)))throw new Error('Δεν υπάρχει ενεργή πρόσβαση στον αγώνα.');
      const result=await chatRequest('/api/mobile/calendar/match/'+encodeURIComponent(current.id)+'/matchday/staff',review?'POST':'GET',review);
      if(!calendarScopeCurrent(identity,bearer,owner)||!validStaffMatchday(result,current.id,current.organization_id)||
        (review&&!result.reports.some(r=>r.id===review.report_id&&r.status===(review.action==='approve'?'approved':'rejected'))))
        throw new Error('Η αναφορά του αγώνα δεν επαληθεύτηκε.');
      return result;
    },
    async openMatchday(item:MobileCalendarItem,finishedAt:string):Promise<MatchdayWindow> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      const current=state.calendarStatus==='ready'&&state.calendar?.items.find(candidate=>
        candidate.kind==='match'&&candidate.id===item.id&&candidate.organization_id===item.organization_id);
      if(!identity||(identity.role!=='coach'&&identity.role!=='management')||!current||current.is_cancelled||
        (identity.role==='management'&&!managementOwner(state.organization,current.organization_id)))
        throw new Error('Δεν υπάρχει ενεργή πρόσβαση στον αγώνα.');
      const result=await chatRequest('/api/mobile/calendar/match/'+encodeURIComponent(current.id)+'/matchday/open','POST',{finished_at:finishedAt});
      if(!calendarScopeCurrent(identity,bearer,owner)||!validMatchdayWindow(result,current.id)||
        Date.parse(result.finished_at)!==Date.parse(finishedAt))
        throw new Error('Η ώρα λήξης δεν επαληθεύτηκε.');
      return result;
    },
    async rotationDeviceAlert(item:MobileCalendarItem,operation:'status'|'enable'|'disable',endpoint:string):Promise<boolean>{
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(identity?.role!=='coach'||item.kind!=='match'||item.organization_id!=='lefteria_fc_academy'||
        !state.calendar?.items.some(row=>row.kind==='match'&&row.id===item.id&&row.organization_id===item.organization_id))
        throw new Error('Απαιτείται ανάθεση προπονητή στον αγώνα.');
      const raw=await chatRequest('/api/mobile/calendar/match/'+encodeURIComponent(item.id)+'/rotation-alerts','POST',{operation,endpoint});
      if(!calendarScopeCurrent(identity,bearer,owner)||!raw||typeof raw!=='object'||!('enabled' in raw)||typeof raw.enabled!=='boolean')
        throw new Error('Η ρύθμιση ειδοποιήσεων δεν επιβεβαιώθηκε.');
      return raw.enabled;
    },
    async rotationClock(item:MobileCalendarItem,command:ClockCommand):Promise<RotationClock>{
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity||identity.role!=='coach'||item.kind!=='match'||item.organization_id!=='lefteria_fc_academy'||
        !state.calendar?.items.some(row=>row.kind==='match'&&row.id===item.id&&row.organization_id===item.organization_id&&!row.is_cancelled))
        throw new Error('Απαιτείται ανάθεση προπονητή.');
      const result=await chatRequest('/api/mobile/calendar/match/'+encodeURIComponent(item.id)+'/rotation-clock','POST',command);
      if(!calendarScopeCurrent(identity,bearer,owner)||!validRotationClock(result))throw new Error('Μη έγκυρο χρονόμετρο.');
      return result;
    },
    async coachTrainingClock(item:MobileCalendarItem,command:TrainingClockCommand):Promise<TrainingClock> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      const current=state.calendarStatus==='ready' && state.calendar?.items.some(row=>
        row.kind==='training' && row.id===item.id && row.organization_id==='lefteria_fc_academy' && !row.is_cancelled);
      if(identity?.role!=='coach' || item.kind!=='training' || item.organization_id!=='lefteria_fc_academy' || !current)
        throw new Error('Δεν υπάρχει ενεργή πρόσβαση στην προπόνηση.');
      const raw=await chatRequest('/api/mobile/calendar/training/'+encodeURIComponent(item.id)+'/training-clock','POST',command);
      if(!calendarScopeCurrent(identity,bearer,owner) || !isTrainingClock(raw)) throw new Error('Μη έγκυρο πλάνο προπόνησης.');
      return raw;
    },
    async pairRotationWatch(matchId:string,action:'status'|'pair'|'revoke',code?:string,kind:'match'|'training'='match'):Promise<{paired:boolean;expires_at:string|null}> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      const current=state.calendarStatus==='ready'&&state.calendar?.items.find(candidate=>
        candidate.kind===kind&&candidate.id===matchId&&!candidate.is_cancelled);
      if(identity?.role!=='coach'||!current)throw new Error('Δεν υπάρχει ενεργή πρόσβαση.');
      const path=kind==='training'?'/api/mobile/calendar/training/'+encodeURIComponent(matchId)+'/training-watch':
        '/api/mobile/calendar/match/'+encodeURIComponent(matchId)+'/rotation-watch';
      const raw=await chatRequest(path,'POST',
        action==='pair'?{action,code}:{action});
      if(!calendarScopeCurrent(identity,bearer,owner)||typeof raw!=='object'||raw===null||
        !('paired' in raw)||!('expires_at' in raw)||typeof raw.paired!=='boolean'||
        (raw.paired?typeof raw.expires_at!=='string'||!Number.isFinite(Date.parse(raw.expires_at)):raw.expires_at!==null))
        throw new Error('Η σύνδεση ρολογιού δεν επαληθεύτηκε.');
      return {paired:raw.paired,expires_at:typeof raw.expires_at==='string'?raw.expires_at:null};
    },
    async getMatchWorkspace(item:MobileCalendarItem,command?:MatchCommand):Promise<MatchWorkspace> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      const current=state.calendarStatus==='ready'&&state.calendar?.items.find(candidate=>
        candidate.kind==='match'&&candidate.id===item.id&&candidate.organization_id===item.organization_id);
      if(!identity||(identity.role!=='coach'&&identity.role!=='management')||!current||current.is_cancelled||
        (identity.role==='management'&&!managementOwner(state.organization,current.organization_id)))
        throw new Error('Δεν υπάρχει ενεργή πρόσβαση στον αγώνα.');
      const result=await chatRequest('/api/mobile/calendar/match/'+encodeURIComponent(current.id)+'/workspace',
        command?'POST':'GET',command);
      if(!calendarScopeCurrent(identity,bearer,owner)||
        (identity.role==='management'&&state.organization?.requires_organization_selection)||
        !validMatchWorkspace(result,current.id,current.organization_id)||
        (command&&result.version!==command.expected_version+1))
        throw new Error('Η απάντηση του αγώνα δεν επαληθεύτηκε.');
      return result;
    },
    async getNotificationActivity(filter:ActivityFilter='all',offset=0):Promise<NotificationActivityPage> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity||!validActivityFilter(filter)||!Number.isSafeInteger(offset)||offset<0||offset>100000||
        (filter==='private_message'&&!canOpenPrivateChat(identity.role)))
        throw new Error('Invalid notification activity scope.');
      const query=new URLSearchParams({kind:filter,offset:String(offset)});
      const result=await chatRequest('/api/mobile/app/notifications/activity?'+query.toString());
      if(!calendarScopeCurrent(identity,bearer,owner)||
        (identity.role==='management'&&state.organization?.requires_organization_selection)||
        !validActivityPage(result,filter,offset,canOpenPrivateChat(identity.role),
          identity.role==='management'?owner:null)||
        (identity.role==='parent'&&result.items.some(item=>item.channel==='players')))
        throw new Error('Unverified notification activity.');
      return result;
    },
    async getNotificationUnreadSummary():Promise<NotificationUnreadSummary> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity)throw new Error('Notification scope required.');
      const result=await chatRequest('/api/mobile/app/notifications/unread-summary');
      if(!calendarScopeCurrent(identity,bearer,owner)||
        (identity.role==='management'&&state.organization?.requires_organization_selection)||
        !validNotificationUnreadSummary(result,canOpenPrivateChat(identity.role)))
        throw new Error('Unverified notification summary.');
      return result;
    },
    async getAppNotificationInbox(offset=0):Promise<AppNotificationInbox> {
      if(!Number.isSafeInteger(offset)||offset<0||offset>100000)
        throw new Error('Invalid notification page.');
      const result=await chatRequest('/api/mobile/app/notifications?offset='+offset);
      if(!validAppNotificationInbox(result)||result.notifications.some(item=>!announcementAudienceAllows(item.audience,state.user?.role)))
        throw new Error('Unverified notification inbox.');
      return result;
    },
    async getAnnouncementArchive(offset=0):Promise<AnnouncementArchivePage> {
      if(!Number.isSafeInteger(offset)||offset<0||offset>100000||offset%20!==0)
        throw new Error('Μη έγκυρη σελίδα ανακοινώσεων.');
      const result=await chatRequest('/api/mobile/app/announcements?offset='+offset);
      if(!validAnnouncementArchive(result,offset)||result.announcements.some(item=>!announcementAudienceAllows(item.audience,state.user?.role)))throw new Error('Μη έγκυρη λίστα ανακοινώσεων.');
      return result;
    },
    async getAppAnnouncementById(room:GroupChatRoom,notice:string):Promise<AppAnnouncementPage> {
      if(!validRoom(room)||!/^ann_[a-f0-9]{32}$/.test(notice))throw new Error('Μη έγκυρη ανακοίνωση.');
      const result=await chatRequest('/api/mobile/app/announcements/'+encodeURIComponent(room.organization_id)+
        '/'+encodeURIComponent(room.group_id)+'?notice='+encodeURIComponent(notice));
      if(!validAppAnnouncementPage(result,room)||result.next_offset!==null||result.announcements.length!==1||
          result.announcements[0].id!==notice||!announcementAudienceAllows(result.announcements[0].audience,state.user?.role))throw new Error('Η ανακοίνωση δεν είναι διαθέσιμη.');
      return result;
    },
    async getAppAnnouncements(room:GroupChatRoom,offset=0):Promise<AppAnnouncementPage> {
      if(!validRoom(room)||!Number.isInteger(offset)||offset<0||offset>100000)
        throw new Error('Invalid announcement scope.');
      const path='/api/mobile/app/announcements/'+encodeURIComponent(room.organization_id)+
        '/'+encodeURIComponent(room.group_id)+'?offset='+offset;
      const result=await chatRequest(path);
      if(!validAppAnnouncementPage(result,room)||result.announcements.some(item=>!announcementAudienceAllows(item.audience,state.user?.role)))
        throw new Error('Unverified app announcement response.');
      return result;
    },
    async getAppAnnouncementMedia(room:GroupChatRoom,announcementId:string,
      media:AppAnnouncementMedia):Promise<Blob> {
      if(!validRoom(room)||!/^ann_[a-f0-9]{32}$/.test(announcementId)||
        !validAppAnnouncementMedia(media))
        throw new Error('Invalid announcement media reference.');
      const path='/api/mobile/app/announcements/'+encodeURIComponent(room.organization_id)+
        '/'+encodeURIComponent(room.group_id)+'/'+encodeURIComponent(announcementId)+
        '/media/'+encodeURIComponent(media.id);
      const response=await chatRequest(path);
      if(!validAppAnnouncementMediaDownload(response,media))
        throw new Error('Unverified private announcement media.');
      const binary=atob(response.base64.replace(/\s/g,''));
      if(binary.length!==media.size)throw new Error('Unexpected media size.');
      const bytes=new Uint8Array(binary.length);
      for(let i=0;i<binary.length;i++)bytes[i]=binary.charCodeAt(i);
      if(media.kind==='banner'&&
        (bytes[0]!==0xff||bytes[1]!==0xd8||
         bytes[bytes.length-2]!==0xff||bytes[bytes.length-1]!==0xd9))
        throw new Error('Unverified banner format.');
      if(media.kind==='attachment'&&
        (binary.slice(0,5)!=='%PDF-'||binary.slice(-5)!=='%%EOF'))
        throw new Error('Unverified PDF format.');
      return new Blob([bytes],{type:media.content_type});
    },
    async acknowledgeAppAnnouncementRead(room:GroupChatRoom,announcementId:string):
      Promise<boolean> {
      if(!validRoom(room)||!/^ann_[a-f0-9]{32}$/.test(announcementId))
        throw new Error('Invalid announcement read acknowledgement.');
      // An explicit POST from a visible card; GET does not grant read status.
      const path='/api/mobile/app/announcements/'+encodeURIComponent(room.organization_id)+
        '/'+encodeURIComponent(room.group_id)+'/'+encodeURIComponent(announcementId)+'/seen';
      const result=await chatRequest(path,'POST');
      if(!result||typeof result!=='object'||Array.isArray(result)||
        !('announcement_id' in result)||result.announcement_id!==announcementId||
        !('seen' in result)||result.seen!==true)
        throw new Error('Announcement read was not verified.');
      return true;
    },
    async setAppAnnouncementReaction(room:GroupChatRoom,announcementId:string,
      emoji:string,active:boolean):Promise<AppAnnouncementReactionSnapshot> {
      if(!validRoom(room)||!/^ann_[a-f0-9]{32}$/.test(announcementId)||
        !['👍','❤️','😂','⚽','👏','🎉','🙏','🔥'].includes(emoji)||
        typeof active!=='boolean')throw new Error('Invalid announcement reaction.');
      const path='/api/mobile/app/announcements/'+encodeURIComponent(room.organization_id)+
        '/'+encodeURIComponent(room.group_id)+'/'+encodeURIComponent(announcementId)+'/reactions';
      const response=await chatRequest(path,'POST',{emoji,active});
      if(!validAppAnnouncementReactionSnapshot(response,announcementId)||
        response.reactions.some(r=>r.emoji===emoji&&r.mine!==active)||
        (active&&!response.reactions.some(r=>r.emoji===emoji&&r.mine)))
        throw new Error('Server did not confirm announcement reaction.');
      return response;
    },
    async getGroupChatUnreadSummary():Promise<GroupChatUnreadSummary> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity)throw new Error('Group chat scope required.');
      const result=await chatRequest('/api/mobile/chat/unread-summary');
      if(!calendarScopeCurrent(identity,bearer,owner)||
        (identity.role==='management'&&state.organization?.requires_organization_selection)||
        !validGroupChatUnreadSummary(result))
        throw new Error('Unverified group chat unread summary.');
      return result;
    },
    async getChatRooms():Promise<GroupChatRoom[]> {
      const result=await chatRequest('/api/mobile/chat/groups');
      if(!validChatDirectory(result))throw new Error('Invalid group directory response.');
      return result.groups.map(g=>({organization_id:g.organization_id,group_id:g.id,kind:g.kind,name:g.name}));
    },
    async getChatMessages(room:GroupChatRoom,offset=0):Promise<GroupChatPage> {
      if(!Number.isInteger(offset)||offset<0||offset>100000)throw new Error('Invalid page.');
      const result=await chatRequest(chatRoomPath(room)+chatChannelQuery(room,{offset:String(offset)}));
      if(!validPage(result,room))throw new Error('Invalid chat messages response.');
      if(room.channel==='players')verifiedPlayerChannels.set(chatRoomPath(room),{bearer:token,revision});
      return result;
    },
    async sendChatMessage(room:GroupChatRoom,content:string):Promise<GroupChatMessage> {
      if(room.channel==='players'){
        const proof=verifiedPlayerChannels.get(chatRoomPath(room));
        if(!proof||proof.bearer!==token||proof.revision!==revision)throw new Error('Reload the verified players channel before sending.');
      }
      if(!validTextMessage(content))throw new Error('Invalid chat message.');
      const result=await chatRequest(chatRoomPath(room)+chatChannelQuery(room),'POST',{content});
      if(!validMessage(result,room))throw new Error('Server did not confirm message.');
      return result;
    },
    async editChatMessage(room:GroupChatRoom,messageId:string,version:number,content:string):Promise<GroupChatMessage> {
      if(!/^[a-f0-9-]{36}$/i.test(messageId)||!Number.isSafeInteger(version)||version<1||
         !validTextMessage(content))throw new Error('Invalid message edit.');
      const result=await chatRequest(chatRoomPath(room)+'/'+encodeURIComponent(messageId)+chatChannelQuery(room),'PUT',{content,version});
      if(!validMessage(result,room)||result.id!==messageId||
         result.version!==version+1||result.is_deleted||result.content!==content)
        throw new Error('Server did not confirm message edit.');
      return result;
    },
    async deleteChatMessage(room:GroupChatRoom,messageId:string,version:number):Promise<GroupChatMessage> {
      if(!/^[a-f0-9-]{36}$/i.test(messageId)||!Number.isSafeInteger(version)||version<1)
        throw new Error('Invalid message deletion.');
      const result=await chatRequest(chatRoomPath(room)+'/'+encodeURIComponent(messageId)+
        chatChannelQuery(room,{version:String(version)}),'DELETE');
      if(!validMessage(result,room)||result.id!==messageId||
        result.version!==version+1||!result.is_deleted||result.content!=='')
        throw new Error('Server did not confirm message deletion.');
      return result;
    },
    async setChatReaction(room:GroupChatRoom,messageId:string,emoji:string,active:boolean):
      Promise<GroupChatReactionSnapshot> {
      if(!/^[a-f0-9-]{36}$/i.test(messageId)||
         !['👍','❤️','😂','⚽','👏','🎉','🙏','🔥'].includes(emoji)||
         typeof active!=='boolean')throw new Error('Invalid reaction request.');
      const response=await chatRequest(
        chatRoomPath(room)+'/'+encodeURIComponent(messageId)+'/reactions'+chatChannelQuery(room),
        'POST',{emoji,active});
      if(!validReactionSnapshot(response,messageId) ||
         response.reactions.some(r=>r.emoji===emoji && r.mine!==active) ||
         (active&&!response.reactions.some(r=>r.emoji===emoji&&r.mine)))
        throw new Error('Server did not confirm the reaction.');
      return response;
    },
    async acknowledgeChatRead(room:GroupChatRoom,messageId:string,version:number):Promise<boolean> {
      if(!/^[a-f0-9-]{36}$/i.test(messageId)||!Number.isSafeInteger(version)||version<1)
        throw new Error('Invalid receipt ID or version.');
      // Explicit POST after verified visibility; fetching a message never
      // creates a read receipt.
      const result=await chatRequest(chatRoomPath(room)+'/'+encodeURIComponent(messageId)+'/seen'+chatChannelQuery(room),'POST',{version});
      if(!result||typeof result!=='object'||Array.isArray(result)||
         !('message_id' in result)||result.message_id!==messageId||
         !('seen' in result)||result.seen!==true||
         !('version' in result)||result.version!==version)
        throw new Error('Read acknowledgement not confirmed.');
      return true;
    },
    async getChatReaders(room:GroupChatRoom,messageId:string):Promise<unknown> {
      if(!/^[a-f0-9-]{36}$/i.test(messageId))throw new Error('Invalid receipt ID.');
      const result=await chatRequest(chatRoomPath(room)+'/'+encodeURIComponent(messageId)+'/readers'+chatChannelQuery(room));
      if(!validReaders(result,150))throw new Error('Unexpected verified readers format.');
      return result;
    },
    async getPrivateContacts(room:GroupChatRoom):Promise<PrivateContact[]> {
      const actor=state.user;
      if(!actor||!canStartPrivateChat(actor.role))throw new Error('Private invitation scope required.');
      if(!validRoom(room))throw new Error('Invalid shared room.');
      const q=new URLSearchParams({organization:room.organization_id,group:room.group_id});
      const result=await chatRequest('/api/mobile/private/contacts?'+q.toString());
      if(!validPrivateContactsForRole(result,actor.role))throw new Error('Invalid private contacts.');
      return result.contacts;
    },
    async getPrivateConversations():Promise<PrivateConversation[]> {
      const actor=state.user;
      if(!actor||!canOpenPrivateChat(actor.role))throw new Error('Private inbox scope required.');
      const result=await chatRequest('/api/mobile/private/conversations');
      if(!validPrivateInboxForRole(result,actor.role))throw new Error('Invalid private inbox.');
      return result.conversations;
    },
    async invitePrivateContact(room:GroupChatRoom,recipientId:string):Promise<PrivateConversation> {
      const actor=state.user;
      if(!actor||!canStartPrivateChat(actor.role))throw new Error('Private invitation scope required.');
      if(!validRoom(room)||!validUuid(recipientId))throw new Error('Invalid invitation.');
      const result=await chatRequest('/api/mobile/private/invitations','POST',
        {organization_id:room.organization_id,group_id:room.group_id,recipient_id:recipientId});
      if(!validPrivateConversationForRole(result,actor.role)||result.partner_id!==recipientId||
        result.organization_id!==room.organization_id||result.group_id!==room.group_id||
        !result.is_initiator||result.status!=='pending')
        throw new Error('Invitation was not confirmed.');
      return result;
    },
    async respondPrivateInvitation(id:string,accept:boolean):Promise<PrivateConversation|null> {
      const actor=state.user;
      if(!actor||!canOpenPrivateChat(actor.role))throw new Error('Private inbox scope required.');
      if(!validUuid(id)||typeof accept!=='boolean')throw new Error('Invalid response.');
      const result=await chatRequest('/api/mobile/private/conversations/'+encodeURIComponent(id)+
        '/respond','POST',{accept});
      if(!result||typeof result!=='object'||Array.isArray(result)||
         !('id' in result)||result.id!==id||!('status' in result)||
         result.status!==(accept?'accepted':'declined')||
         !('is_initiator' in result)||result.is_initiator!==false)
        throw new Error('The recipient response was not confirmed.');
      if(!accept)return null;
      if(!validPrivateConversationForRole(result,actor.role))throw new Error('Invalid private conversation.');
      return result;
    },
    async getPrivateChatUnreadSummary():Promise<GroupChatUnreadSummary> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity||!canOpenPrivateChat(identity.role))
        throw new Error('Private chat scope required.');
      const result=await chatRequest('/api/mobile/private/unread-summary');
      if(!calendarScopeCurrent(identity,bearer,owner)||
        (identity.role==='management'&&state.organization?.requires_organization_selection)||
        !validGroupChatUnreadSummary(result))
        throw new Error('Unverified private chat unread summary.');
      return result;
    },
    async acknowledgePrivateRead(conversation:string,message:string,version:number):Promise<boolean> {
      const identity=calendarIdentity(),bearer=token,owner=state.organization?.organization_id;
      if(!identity||!canOpenPrivateChat(identity.role)||!validUuid(conversation)||
        !validUuid(message)||!Number.isSafeInteger(version)||version<1)
        throw new Error('Invalid private receipt scope.');
      const result=await chatRequest('/api/mobile/private/conversations/'+encodeURIComponent(conversation)+
        '/messages/'+encodeURIComponent(message)+'/seen','POST',{version});
      if(!calendarScopeCurrent(identity,bearer,owner)||
        (identity.role==='management'&&state.organization?.requires_organization_selection)||
        !result||typeof result!=='object'||Array.isArray(result)||
        !('conversation_id' in result)||result.conversation_id!==conversation||
        !('message_id' in result)||result.message_id!==message||
        !('seen' in result)||result.seen!==true||!('version' in result)||result.version!==version)
        throw new Error('Private read acknowledgement not confirmed.');
      return true;
    },
    async getPrivateMessages(id:string,offset=0):Promise<PrivatePage> {
      if(!validUuid(id)||!Number.isInteger(offset)||offset<0||offset>100000)
        throw new Error('Invalid private message page.');
      const result=await chatRequest('/api/mobile/private/conversations/'+encodeURIComponent(id)+
        '/messages?offset='+offset);
      if(!validPrivatePage(result,id))throw new Error('Invalid private message page.');
      return result;
    },
    async sendPrivateMessage(id:string,content:string):Promise<PrivateMessage> {
      if(!validUuid(id)||!validPrivateText(content))throw new Error('Invalid private message.');
      const result=await chatRequest('/api/mobile/private/conversations/'+encodeURIComponent(id)+
        '/messages','POST',{content});
      if(!validPrivateMessage(result,id)||result.content!==content||result.is_deleted)
        throw new Error('Private message not confirmed.');
      return result;
    },
    async editPrivateMessage(id:string,message:string,version:number,content:string):Promise<PrivateMessage> {
      if(!validUuid(id)||!validUuid(message)||!Number.isSafeInteger(version)||version<1||
        !validPrivateText(content))throw new Error('Invalid private message edit.');
      const result=await chatRequest('/api/mobile/private/conversations/'+encodeURIComponent(id)+
        '/messages/'+encodeURIComponent(message),'PUT',{version,content});
      if(!validPrivateMessage(result,id)||result.id!==message||
         result.version!==version+1||result.is_deleted||result.content!==content)
        throw new Error('Private message edit not confirmed.');
      return result;
    },
    async deletePrivateMessage(id:string,message:string,version:number):Promise<PrivateMessage> {
      if(!validUuid(id)||!validUuid(message)||!Number.isSafeInteger(version)||version<1)
        throw new Error('Invalid private message deletion.');
      const result=await chatRequest('/api/mobile/private/conversations/'+encodeURIComponent(id)+
        '/messages/'+encodeURIComponent(message)+'?version='+version,'DELETE');
      if(!validPrivateMessage(result,id)||result.id!==message||result.version!==version+1||
         !result.is_deleted||result.content!=='')
        throw new Error('Private message deletion not confirmed.');
      return result;
    },
    async hidePrivateConversationForMe(id:string):Promise<boolean> {
      if(!validUuid(id))throw new Error('Invalid private conversation.');
      const result=await chatRequest('/api/mobile/private/conversations/'+encodeURIComponent(id)+
        '/for-me','DELETE');
      if(!result||typeof result!=='object'||Array.isArray(result)||
        !('conversation_id' in result)||result.conversation_id!==id||
        !('hidden' in result)||result.hidden!==true)
        throw new Error('Private chat hide not confirmed.');
      return true;
    },
    async downloadTrainingInvoice(ids:string[]):Promise<Blob> {
      if(state.user?.role!=='parent'||state.status!=='authenticated'||
         !state.user.current_role_available||!token||
         ids.length<1||ids.length>20||ids.some(id=>!/^[0-9a-f-]{36}$/i.test(id))||
         new Set(ids.map(id=>id.toLowerCase())).size!==ids.length)
        throw new ApiFailure(403,'Μη έγκυρη επιλογή οικονομικού παραστατικού.');
      const actor=state.user.id;
      const tokenAtStart=token;
      const operationRevision=revision;
      const path=ids.length===1
        ? '/api/mobile/finance/invoices/'+encodeURIComponent(ids[0])+'.pdf'
        : '/api/mobile/finance/invoices/multi.pdf?ids='+encodeURIComponent(ids.join(','));
      const response=await (options.fetch??globalThis.fetch)(options.baseUrl+path,{
        method:'GET',cache:'no-store',
        headers:{Authorization:'Bearer '+tokenAtStart,Accept:'application/pdf'}
      });
      if(token!==tokenAtStart||revision!==operationRevision||
         state.user?.id!==actor||state.user?.role!=='parent'||
         !state.user?.current_role_available)
        throw new ApiFailure(401,'Η συνεδρία άλλαξε. Δοκιμάστε ξανά.');
      if(!response.ok){
        if(response.status===401)endSession('Η συνεδρία έληξε.');
        throw new ApiFailure(response.status,'Δεν ήταν δυνατή η λήψη παραστατικού.');
      }
      const declared=Number(response.headers.get('content-length')||0);
      if(!response.headers.get('content-type')?.startsWith('application/pdf')||
         declared>2_000_000)
        throw new ApiFailure(503,'Μη επαληθευμένο PDF.');
      const pdf=await response.blob();
      if(pdf.size<500||pdf.size>2_000_000||
         await pdf.slice(0,5).text()!=='%PDF-')
        throw new ApiFailure(503,'Μη έγκυρο PDF.');
      if(token!==tokenAtStart||revision!==operationRevision||state.user?.id!==actor)
        throw new ApiFailure(401,'Η συνεδρία άλλαξε.');
      return pdf;
    },
    async getTrainingFees():Promise<unknown> {
      if(state.user?.role!=='parent')throw new ApiFailure(403,'Μόνο ο επαληθευμένος γονέας μπορεί να δει οφειλές.');
      return chatRequest('/api/mobile/finance/training-fees');
    },
    async saveTrainingFeePreferences(day:number,saveCard:boolean,automatic:boolean):Promise<unknown> {
      if(state.user?.role!=='parent'||!Number.isInteger(day)||day<1||day>31||
         typeof saveCard!=='boolean'||typeof automatic!=='boolean'||(automatic&&!saveCard))
        throw new ApiFailure(403,'Μη έγκυρες προτιμήσεις πληρωμής.');
      return chatRequest('/api/mobile/finance/preferences','PUT',{
        preferred_day:day,save_card_requested:saveCard,
        automatic_collection_requested:automatic
      });
    },
    async logout() {
      const sessionToken = token;
      // This decode only selects the logout protocol. It grants no access;
      // the API validates the signature, selected identity and generation.
      let tracked = false;
      if (sessionToken) {
        try {
          const payload = sessionToken.split('.')[1];
          const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
          const claims = JSON.parse(atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '=')));
          const generation = claims.training_generation;
          tracked = (typeof generation === 'string' || typeof generation === 'number') &&
            /^[1-9][0-9]*$/.test(String(generation));
        } catch { /* Older tokens retain their local logout behavior. */ }
      }
      if (!tracked) { endSession(); return true; }
      // Never discard a newly rotated credential while its switch is in flight.
      if (state.busy) return false;
      const operationRevision = ++revision;
      update({ busy: true, error: null });
      try {
        const response = await (options.fetch ?? globalThis.fetch)(
          options.baseUrl + '/api/mobile/auth/training-session/logout', {
            method: 'POST', cache: 'no-store', headers: { Authorization: 'Bearer ' + sessionToken }
          });
        if (revision !== operationRevision || token !== sessionToken) return false;
        // An expired or stale token can no longer revoke the selected session.
        if (response.status === 401) { endSession(); return true; }
        if (!response.ok) throw new Error('Session revocation failed');
        const result = await response.json();
        if (revision !== operationRevision || token !== sessionToken) return false;
        if (result?.revoked !== true) throw new Error('Session revocation not confirmed');
        endSession();
        return true;
      } catch {
        if (revision === operationRevision)
          update({ error: 'Η ασφαλής αποσύνδεση δεν επιβεβαιώθηκε. Δοκιμάστε ξανά.' });
        return false;
      } finally {
        if (revision === operationRevision) update({ busy: false });
      }
    },
    dispose() { ++revision; restoring?.abort(); pendingCode = null; clearPlayerOptions(); clearCalendar(); clearFamily(); clearRecipientInvitations(); }
  };
}

export type MobileAuthController = ReturnType<typeof createMobileAuthController>;
