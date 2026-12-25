# Match Analysis Studio — native coaching and administration

Owner scope, 24 December 2026: take inspiration from Once Sport Analyser and build an integrated native workflow rather than embed, scrape, copy its code or assume an external vendor API/license. Preserve the existing match workspace, approved statistics and coaching reports. Owner correction: Video Analysis is an extension of existing Match and Training workflows; it is not part of Drill Library or the educational simulator. PR #1021 was closed unmerged and must not be revived.

## Stage A0 — local analyst preview (current candidate)
- One shared video workspace at the verified coach/management match workspace and authorized admin matches screen.
- Select an adult-approved or synthetic local clip, playback speed, seek, timestamped football event buttons and keyboard shortcuts, filtered chronological list, favorites, review notes and bounded around-event playback.
- Static image-normalized arrows, lines, circles/ellipses and zones, with pointer and keyboard entry. These are image coordinates, not calibrated field coordinates. No player tracking, exported clips or physical distance claims.
- Draft observations exist only in component memory. No upload, remote API, browser storage, media export, roster identification, official statistics, publication, or child assessment. Reset and revoke local object URLs on close, unmount or visibility/page exit. Consent checkbox is a local reminder, not a server authorization or evidence of lawful processing.
- Staff only, synthetic/consenting adult footage only until reviewed youth safeguards, retention and deletion policies and server enforcement exist. No operational youth rollout is authorized.
- Required acceptance: actual browser video decode, timestamp seek/tag, playback speed, keyboard and pointer marks, filters, clear on role/workspace/visibility change, and zero network upload or score changes. Test supported desktop and phone, denied role, and unsupported media. Existing full CI and independent release review required.

## Stage A0b — stacked manual pitch-mapping candidate
- Four ordered, visible pitch corners and manual ground-plane origin/target from one settled video frame. Perspective homography rejects crossing, tiny/degenerate geometry and extrapolation outside the selected quadrilateral. Positions are normalized percentages, not distances in metres.
- Pointer and keyboard entry; separate per-event draft maps and top-down visual reconstruction. No map reuse across moving cameras, no automatic tracking or player identification, no official statistics or learner state changes. File replacement, close and unmount discard all draft mappings.
- Synthetic fixture unit and browser tests cover perspective projection, invalid corners, out-of-bounds rejection, per-event separation and clearing. Actual physical camera calibration and accuracy are not established. Depends on A0 (#1019); keep its exact candidate unchanged while CI is active. No youth footage, external processing, storage or rollout authorized.

## Stage A0c — clip review and coach presentation
- Per-event clip start/end within the source video, including the tagged moment, up to 120 seconds. Default ±5 seconds remains. Playback references the original video and stops at the selected boundary with browser media timing; no rendered/exported clip or frame-accuracy claim.
- Explicit local presentation list, manual reordering, remove, previous/next playback, and counts of manually tagged observations. Deleting a tag or clearing the source clears related local state. No persisted video, official statistics, drill conversion, educational simulator, or learning authority.
- Unit and native browser acceptance tests added for boundaries, order, deletion, manual observation summaries and local resource lifecycle. Dependent on #1019/#1020; fresh exact-head results and review required.

## Stage A0d — combined manually tagged event maps
- Staff explicitly confirm each valid per-event map against the same physical goal/touchline reference or mark a 180-degree rotation; uncertain maps are excluded. Changing coordinates or deleting/resetting a tag clears confirmation. This is operator-confirmed, not automatic camera orientation.
- Shared video workspace shows filtered origin points, a 6×4 grid of counted event origins, and manually marked pass/shot vectors when both endpoints exist. Clearly show unmapped and unconfirmed counts. No tracking-derived heatmap, player identity, pass completion, physical metrics, official statistics, or drill/simulator transfer. Jump from map event list to original video.
- Synthetic unit and browser tests cover orientation, bounds, event/filters isolation, counts and cleanup. Dependent on #1019/#1020/#1022; exact-head verification and independent review remain required. Local synthetic/adult-approved source only.

## Stage A0e — existing training-session entry points
- Reuse the same local-only video component for the coach/management authenticated training detail route and the authorized admin Academy schedule's validated training-session list. Only current noncancelled sessions, not archived admin records, may open it. Staff permissions are the existing calendar and schedule permissions; there is no new media permission or persisted association.
- Session title/date are display context only. Source-file choice remains the analyst's responsibility and cannot be claimed as verified footage of that session. No upload, video library, or official session/attendance mutation. Switching session, identity, scope, refresh, visibility or closing the analysis discards temporary state.
- Added real-route browser checks using synthetic video for coach training and admin schedule, including cancellation/archival, denied admin role and no new writes. Exact-head test execution and independent acceptance pending. Dependent on #1019/#1020/#1022/#1023; no link to Drill Library or educational simulator.

## Stage A0f — manually authored animated annotations
- A coach selects two settled frames inside an existing event clip and draws the same arrow, line, circle or zone at both positions, with pointer or numeric coordinates. Interpolate image-space positions between these manually authored keyframes only, maximum 10 seconds and eight annotations per event; never extrapolate or claim tracked identity, movement accuracy or physical measurements.
- Playback and slow motion use the original media clock. Animation is local, cleared on event/source deletion, and does not modify official statistics. A clip-boundary change that would exclude an existing animated annotation is rejected until the annotation is removed.
- Unit and native browser tests cover shape interpolation, invalid intervals, actual video playback, event isolation and cleanup. Exact-head CI and genuine independent acceptance remain required. No uploads, storage, automatic tracking, or link to drills or educational simulation.

## Private-media infrastructure boundary
- Existing isolated MP4 processing (ops/drill-video/processor.py) verifies source and sanitized output and currently caps input at 50 MiB and duration at 60 seconds. Its bounded PostgreSQL quarantine, exact drill-version authorization, and API-memory playback are not suitable for full match recordings and must not be used as staff-analysis authorization.
- Reuse proven codec isolation and metadata-removal principles, not the drill ownership or storage workflow. A long-video policy needs separate reviewed event-scoped admission, private bounded streaming/segmented storage, actual range delivery, immutable source/derived revisions, retention/deletion, revocation on every access and audit. Do not silently widen existing codec limits or run it with production footage. Validate full-length resource budgets with synthetic media first.
- A0 remains a synthetic or approved adult local-only preview. Private library, worker and upload authorization remain unimplemented; no youth footage or operational activation.

## Subsequent slices (not implemented by A0/A0b/A0c/A0d/A0e/A0f)
1. Private server-authorized match/training media linked to canonical match/team scope; roles and audit, secure quarantine/FFmpeg processing, range playback, device resource limits, deletion/retention, qualified safeguarding and explicit consent/legal review. Reuse existing private media infrastructure only after its scope is assessed.
2. Versioned team event taxonomy, shortcuts, live capture/halftime review, analyst drafts, timestamp ranges, clip playlists and role-scoped persistence. Match clock and video clock separate; no inferred official statistics.
3. Extend the manual A0f telestration with reviewed keyframe editing, validated real-camera/field calibration beyond A0b, validated tracking with explicit uncertainty and manual correction, no identification or external model provider by default.
4. Expand the video workspace with synchronized tactical overlays, tagged-event maps, validated tracking evidence, presentation playlists and analyst review. Do not transfer analysis to Drill Library or Football IQ.
5. Coach-approved private reports and authorized individual performance observations in existing Player 360; no automatic curriculum assignment, public ranking or automatic publication.
6. Controlled team video sharing and clip reports after explicit consent, permissions and safeguarding review; operational integration separate from source merge.

No third-party activation, production deployment, data migration or new learner engine. Use original/licensed assets. Coordinate with issue #1018 and the separate held #988 candidate. Do not equate green CI with qualified safety or coaching approval.
