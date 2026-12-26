# Contextual controls in the staff and member apps

Part of #996 and draft PR #1034. The public website is outside this change. Staff who work on content use the same controls as the other staff screens.

## Using the controls

- Keep the main task in reach. Adding a player, opening Player 360, approving content, assigning an operator, saving changes, search, filters, tabs, pagination, status and time-sensitive coaching controls stay on screen where available.
- Use `RecordActions` with a descriptive label. Use its `primary` snippet for immediate work and `more` for secondary buttons and links. The vertical dots only appear when an eligible secondary control is available. Pass a context that changes with the actor, scope, record and relevant revision or status. Keep access rules at the caller and the API.
- Keep the action name in the menu. Use `data-danger` and confirm removal, revocation or rejection before making the request. A confirmation must refer to the current record. For example, changing a fan post revision invalidates an open delete prompt.
- Use `ContextHint` beside the heading or field. Give it a specific label and plain text or a longer content snippet. Use a labelled form or disclosure when the user needs to enter values. Keep errors, urgent instructions and financial consequences visible.
- Both components use the browser top layer and shared visual viewport bounds. Test the trigger, keyboard focus, touch, Escape, outside clicks and a scrolled or zoomed view. The record menu supports arrows, Home and End. The hint supports a tap or keyboard activation, with hover and focus previews for short text.

## Module checklist

Checks below cover the source and retained workflows. The browser samples and their limits are recorded separately.

- [x] Super Admin and staff account administration, role changes, password resets and territory access. Cancellation returns focus to the invoking row.
- [x] Academy, groups, roster, Player 360 and coaches. Assignment editors keep a single draft open. Group and player navigation stay direct.
- [x] Player development, private profiles, attendance, goals, evaluations, family links and fees. Guidance stays next to the relevant field or heading.
- [x] Training Hub, Football School, drill library, schedules, matches and analysis. Playback, field editing, clocks and frequent coaching controls remain available during work.
- [x] Fan profiles, community posts, moderation, comments, network requests and reels. Approval stays visible. Rejection, removal and blocking require confirmation.
- [x] Marketing, sponsors, media, staff content tools, campaigns, social delivery, announcements, polls and the combined contact inbox.
- [x] Shop orders, finance, POS sites, products, operators, stock, checkout and receipts. Delivery and setup actions remain direct.
- [x] Reports, metrics, referrals, notifications, push settings, authentication and organization settings.
- [x] Member and guest navigation, invitations, messaging, family, player, coaching, management and fan views. The message-specific action sheet keeps its selection, reply and long-press behavior. Navigation and live field controls retain their own interaction patterns.

## Component inventory

Paths are relative to `frontend/src`. Counts describe source locations. A reusable row can produce several controls on screen. The **Direct only** column counts groups with no overflow snippet. A menu group may also contain primary controls.

| Component | Menus | Hints | Direct only |
| --- | ---: | ---: | ---: |
| `lib/admin/AdminAcademyTrainingPlans.svelte` | 1 | 2 | 0 |
| `lib/admin/AdminAssistant.svelte` | 0 | 1 | 0 |
| `lib/admin/AdminClubMetrics.svelte` | 0 | 1 | 0 |
| `lib/admin/AdminCoachDirectoryPanel.svelte` | 0 | 1 | 1 |
| `lib/admin/AdminFanAdvertisements.svelte` | 1 | 0 | 0 |
| `lib/admin/AdminFanContentReview.svelte` | 2 | 0 | 0 |
| `lib/admin/AdminGroupMatchDraftPanel.svelte` | 1 | 0 | 0 |
| `lib/admin/AdminGroupNameEditor.svelte` | 0 | 0 | 1 |
| `lib/admin/AdminGroupPublishedFixtures.svelte` | 0 | 0 | 1 |
| `lib/admin/AdminPlayerAttendanceHistory.svelte` | 0 | 1 | 0 |
| `lib/admin/AdminPlayerDevelopmentGoals.svelte` | 1 | 1 | 0 |
| `lib/admin/AdminPlayerPrivateProfilePanel.svelte` | 2 | 4 | 3 |
| `lib/admin/AdminPosCashierCheckoutPanel.svelte` | 0 | 0 | 1 |
| `lib/admin/AdminPosLocationsPanel.svelte` | 1 | 0 | 0 |
| `lib/admin/AdminPosSitesPanel.svelte` | 1 | 1 | 0 |
| `lib/admin/AdminRosterPlayersPanel.svelte` | 2 | 1 | 1 |
| `lib/admin/AdminSignIn.svelte` | 0 | 1 | 0 |
| `lib/admin/AdminTrainingDrillBuilder.svelte` | 0 | 1 | 0 |
| `lib/admin/AdminTrainingFees.svelte` | 1 | 1 | 0 |
| `lib/admin/AdminTrainingSchoolSettings.svelte` | 0 | 1 | 0 |
| `lib/admin/AdminTrainingSeriesPanel.svelte` | 0 | 1 | 0 |
| `lib/admin/ClubEditor.svelte` | 1 | 0 | 0 |
| `lib/admin/FootballTerritoryAccessPanel.svelte` | 1 | 0 | 0 |
| `lib/admin/PublishedMediaBrowser.svelte` | 1 | 0 | 0 |
| `lib/admin/SocialContentCalendar.svelte` | 0 | 0 | 1 |
| `lib/admin/SocialHeldDelivery.svelte` | 1 | 0 | 0 |
| `lib/admin/WebsiteContactInbox.svelte` | 1 | 0 | 0 |
| `lib/football/MatchAnalysisStudio.svelte` | 0 | 2 | 0 |
| `lib/football/MatchEventOverview.svelte` | 0 | 1 | 0 |
| `lib/football/MatchPitchMapping.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileAppNotificationInbox.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileAthleticGoals.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileCoachFeedbackTargets.svelte` | 0 | 1 | 1 |
| `lib/mobile/components/MobileFamily.svelte` | 3 | 0 | 0 |
| `lib/mobile/components/MobileFanNetwork.svelte` | 2 | 0 | 0 |
| `lib/mobile/components/MobileFanPostTimeline.svelte` | 1 | 0 | 0 |
| `lib/mobile/components/MobileFanSocial.svelte` | 1 | 0 | 0 |
| `lib/mobile/components/MobileFanSocialComments.svelte` | 1 | 0 | 0 |
| `lib/mobile/components/MobileFanSocialConnections.svelte` | 3 | 0 | 0 |
| `lib/mobile/components/MobileGroupUnreadActions.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileInvitationActions.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileLogin.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileMatchWorkspace.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileMemberActions.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobilePrivateChat.svelte` | 1 | 0 | 0 |
| `lib/mobile/components/MobileRecipientInvitations.svelte` | 0 | 1 | 0 |
| `lib/mobile/components/MobileReelComments.svelte` | 1 | 0 | 0 |
| `lib/mobile/components/MobileTrainingFees.svelte` | 0 | 1 | 1 |
| `lib/mobile/components/MobileWebPushControls.svelte` | 0 | 1 | 0 |
| `routes/admin/academy-office/+page.svelte` | 1 | 1 | 0 |
| `routes/admin/academy/methodology/+page.svelte` | 0 | 1 | 0 |
| `routes/admin/announcements/+page.svelte` | 1 | 0 | 1 |
| `routes/admin/drills/+page.svelte` | 1 | 1 | 0 |
| `routes/admin/fan-reels/+page.svelte` | 2 | 0 | 0 |
| `routes/admin/finance/+page.svelte` | 1 | 0 | 0 |
| `routes/admin/groups/+page.svelte` | 0 | 0 | 1 |
| `routes/admin/hub/+page.svelte` | 0 | 2 | 0 |
| `routes/admin/matches/+page.svelte` | 0 | 1 | 1 |
| `routes/admin/polls/+page.svelte` | 0 | 4 | 0 |
| `routes/admin/pos/+page.svelte` | 0 | 0 | 2 |
| `routes/admin/pos/receipts/[receiptId]/+page.svelte` | 1 | 0 | 0 |
| `routes/admin/pos/terminal/+page.svelte` | 0 | 1 | 0 |
| `routes/admin/referrals/+page.svelte` | 0 | 1 | 0 |
| `routes/admin/schedule/+page.svelte` | 0 | 1 | 0 |
| `routes/admin/settings/+page.svelte` | 0 | 1 | 0 |
| `routes/admin/settings/social/+page.svelte` | 1 | 0 | 0 |
| `routes/admin/social/+page.svelte` | 1 | 0 | 0 |
| `routes/admin/sponsors/+page.svelte` | 1 | 1 | 0 |
| `routes/admin/staff/+page.svelte` | 0 | 1 | 0 |
| `routes/admin/territories/+page.svelte` | 0 | 1 | 0 |
| `routes/admin/users/+page.svelte` | 1 | 1 | 0 |
| `routes/admin/website-pages/+page.svelte` | 2 | 1 | 0 |

## Verification notes

- The source inventory covered 273 Svelte files in the staff and member routes and related libraries. The table covers 72 consumers. The shared primitives live in `lib/public/RecordActions.svelte`, `lib/public/IconAction.svelte`, `lib/public/action-surface.ts` and `lib/ui/ContextHint.svelte`.
- Local production builds used synthetic accounts in Chrome. The staff sweep opened 151 combinations of role and destination at 320, 390, 1024 and 1440 CSS pixels. The app sweep opened 79 at 320, 390 and 1440 pixels. Neither sweep found horizontal page overflow. The staff and member sweeps exercised 228 and 69 visible controls respectively, including repeated sizes. Extra populated cases covered account administration, rosters, sponsors and orders.
- Eighteen app captures show fallback states for missing simulated learning, family, fan profile, subscription or ballot responses. The role and ballot checks also exercised a populated ballot separately. Local screenshots use test data and remain outside Git.
- The focused browser check in `frontend/scripts/record-actions-browser-check.mjs` covered 51 cases, including keyboard navigation, disabled controls, touch, clipping, cancellation and 200% zoom. Additional local checks exercised stale and removed fan posts, role and password editor cancellation and unsaved player assignments.
- These samples do not cover every database state, permission combination or write. Physical device behavior, hosted authentication, actual transactions and release checks remain separate. Only the club theme was exercised.
