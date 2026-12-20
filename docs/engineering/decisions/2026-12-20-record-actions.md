# Consistent record actions across workspaces

## Owner direction and baseline

On 20 December 2026 the owner requested the attached row-action convention throughout the system, after separating Marketing, Football School and App communication. Existing access rights, workflows and data remain authoritative. The source baseline is the menu-separation candidate `acc1a418090a8374a29f05ff9f95c98e347d7c4f`. Fan feature work remains on hold while these interface priorities are completed.

## Decision

Use the existing public icon renderer, extended with eye, pencil and ellipsis geometry, through `IconAction.svelte` and `RecordActions.svelte`. Existing view, edit and actual delete operations appear directly as named icons. Other record operations remain labelled controls inside a shared overflow disclosure. A record without a delete operation does not gain one. Archive, revoke, withdraw, reject and deactivate retain their actual semantics.

The caller supplies the authorized controls and owns every callback, API request, expected revision, confirmation and error/recovery state. The components arrange controls; they do not infer actions from text or implement a second authorization layer. Native links retain href, target, rel, download and SvelteKit behavior. Button type defaults to `button`. Disabled icons stay focusable for their explanation but block activation and expose `aria-disabled`.

Tooltips are rendered Greek text available on pointer hover and keyboard focus. They are hoverable, dismissible with Escape, and independent from action activation. All icon targets are at least 44 pixels. Tooltips and overflow use the browser top layer to escape scrolling table and dialog clipping, with dimensions bounded to the visual viewport. The disclosure uses ordinary labelled controls, native Tab and optional arrow navigation. It closes on Escape, outside focus/pointer interaction, route/context changes and changing action eligibility. Return focus never overrides a newly opened confirmation dialog.

## Coverage and intentional workflow boundaries

The shared convention applies to existing record actions in Marketing/editorial/media; School drills and training entry; app announcements and polls; account, player, group, coach and match management; documents, POS and finance; family/guardian/invitation controls; coach feedback entry; community record/connection controls and chat overflow triggers. Context keys include the available actor, organization, record and eligibility/version state.

Primary form Save/Cancel and final confirmation controls remain visible beside their fields and attestations. Attendance/RSVP/voting are direct operational inputs. Media playback, game controls, navigation, whole-record selection and unsaved editor builders keep their established interaction. These are not management action strips. Existing chat action dialogs and long-press behavior remain; their visible overflow trigger gains the shared icon and tooltip.

## Acceptance

Run the existing frontend unit/SSR suite, Svelte checks, production build/smoke and hosted security/browser gates. Extend the existing real-route browser audit with synthetic API identities for tooltip hover/focus/Escape, disabled no-op, disclosure keyboard/focus behavior, confirmation cancellation without a write, permission/context cleanup, native link behavior, narrow screens and visual-viewport containment. Save actual tooltip screenshots. Independent source review and exact-head hosted CI remain mandatory before source merge; this change does not authorize or claim a deployment.
