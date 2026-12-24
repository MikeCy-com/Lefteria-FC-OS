# Match Analysis Studio — native coaching and administration

Owner scope, 24 December 2026: take inspiration from Once Sport Analyser and build an integrated native workflow rather than embed, scrape, copy its code or assume an external vendor API/license. Preserve the existing match workspace, approved statistics, coaching reports, 3D drill engine and Training Hub.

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

## Stage A0c — existing drill-viewer integration
- Explicitly convert a valid per-event normalized origin and target into the existing `DrillAnimation` v1 contract, using its current validator. Staff choose a ball or illustrative player and a 1–10 second illustrative transition; no detected identity, real movement timing, physical velocity or actual match reconstruction is inferred.
- Reuse the existing `AdminDrillAnimation` and `DrillPerspectivePitch` components and shared football models, cameras, graphics settings and 2D fallback. Read-only, temporary preview with no new simulator, save endpoint, database, lesson, score, notification or publication. Clear preview on event/coordinate changes, playback and component teardown.
- Added canonical-format unit coverage and desktop/mobile browser assertions for both mapped frames, existing camera controls, 3D/fallback behavior and teardown. Dependent on A0/A0b (#1019/#1020); verify and merge sequentially, not as a separate product. Actual current-head results still required.

## Subsequent slices (not implemented by A0/A0b/A0c)
1. Private server-authorized match/training media linked to canonical match/team scope; roles and audit, secure quarantine/FFmpeg processing, range playback, device resource limits, deletion/retention, qualified safeguarding and explicit consent/legal review. Reuse existing private media infrastructure only after its scope is assessed.
2. Versioned team event taxonomy, shortcuts, live capture/halftime review, analyst drafts, timestamp ranges, clip playlists and role-scoped persistence. Match clock and video clock separate; no inferred official statistics.
3. Reviewed animated telestration and validated real-camera/field calibration beyond A0b, validated tracking with explicit uncertainty and manual correction, no identification or external model provider by default.
4. Extend the A0c local preview into explicit staff-reviewed, versioned drill drafts and reviewed alternative scenarios in the existing Football IQ engine; maintain distinct presentation and assessment authority.
5. Coach-approved private reports and authorized individual development observations in Player 360; link only reviewed age-appropriate learning objectives to current curriculum. No public ranking or automatic publication.
6. Controlled team video sharing and clip reports after explicit consent, permissions and safeguarding review; operational integration separate from source merge.

No third-party activation, production deployment, data migration or new learner engine. Use original/licensed assets. Coordinate with issue #1018 and the separate held #988 candidate. Do not equate green CI with qualified safety or coaching approval.
