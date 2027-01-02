# Catreen presence and ZEV team integration

## Source and authorization

- User priority: Catreen is the visible, speaking assistant for the existing ZEV engine in Lefteria FC OS. Reserve sidebar-bottom space across authenticated workspaces and remove the top-bar brain shortcut. Prepare a female human character from the user's body/head models, fitted clothing, walk-in, gestures and speech motion in the existing Unity technology. Extend actual agent work toward named departments, managers and meeting outcomes.
- Baseline: `e479c10521fc09d8b5545d1fb21de613e05e63b1` on `main`; branch `feat/catreen-sidebar-unity-20270102`.
- Existing assignments remain separate: PR #1090 `a66a1dee17ca2c126275c7f6a5f0a2c523da918f` has failed browser/aggregate checks and a merge conflict; PR #1092 `5bce042fea113a7e86bbb013c04f27b5831fe662` is under its owner's review. This slice does not claim either change as merged or deployed.
- User authorizes implementation. No production deployment, hardware purchase, model download or subscription change follows from this work.

## Manager decision before implementation

Engineering Manager and Delivery & Quality Manager independently inspected the current Unity project, sidebar, persisted assistant session and private voice path, then exchanged challenges directly.

- Delivery challenged memory cost and route remounts. Engineering responded with one Unity host per authenticated session, reparented into sidebar slots, paused when invisible, plus an isolated character build that excludes football Resources.
- Engineering challenged microphone/autoplay and navigation behavior. Delivery retained explicit voice opt-in and browser permission, with no route-triggered recording or model calls. A visual entrance is distinct from permission to play audio.
- Engineering: **GO** for the source integration and bounded bridge. Delivery: **GO** for the sidebar, lifecycle, access and voice integration.
- Both: the supplied mesh combination, clothing fit, rig, walk and facial-quality acceptance are blocked until `realistic_female.glb` and `sculpt_girl.glb` are available and a real Unity Editor build can be run. Missing files must never be represented as a rendered character.
- Named team and meeting changes were separately discussed before their implementation, as recorded below.

## Team v1 scope gate

Both managers returned **GO** for a bounded, executable first team workflow: PostgreSQL stores at most eight departments and twenty-four named profiles; each presentation can be female or male while capability stays one of manager, researcher, developer or reviewer. One explicitly requested documentation meeting selects four real role assignments from a department and one shipped official topic. The existing private research model performs sequential research, drafting and an independent fresh-context check. Results are proposals and observed step receipts, not an installed code change or a fictional conversation.

Delivery challenged ambiguous completion and identity reuse. Engineering required a durable request reservation before dispatch, one meeting at a time, no automatic replay of an uncertain request, participant snapshots, and explicit unavailable/unconfirmed states. Engineering challenged private roster data entering search or changing authority; Delivery accepted fixed server-selected topics and exclusion of names, profile data and descriptions from worker requests. Both retained the existing human-reviewed implementation/publication controls. Background autonomous research continues to use its existing idle policy; this new meeting is explicit foreground work and must interrupt discretionary work through the existing activity signal.

The first release does not claim general autonomous business execution or photorealistic avatars for newly named profiles. It supplies real configurable assignments and documentation-meeting results that can feed the existing review workflow.

## Ownership

- Engineering specialist: `native/playerx-simulator/Assets/Catreen/**`, `native/playerx-simulator/Tools/build_catreen.py`, `native/playerx-simulator/CatreenREADME.md`, and isolated Catreen protocol checks. Preserve PlayerX game behavior and project settings.
- Frontend specialist: `frontend/src/lib/admin/Catreen*.svelte`, `frontend/src/lib/admin/catreen-*.ts`, `ZevMini.svelte`, `ZevWorkspace.svelte`, `AdminFrame.svelte`, `PlayerXPanel.svelte`, relevant shell CSS, the existing private-voice envelope path, and matching tests/browser checks. Agree bridge fields with Engineering before changing both ends.
- Backend specialist (initial read-only researcher, now a writer): new `ZevTeamPolicy.cs`, `ZevTeamStore.cs`, `ZevTeamEndpoints.cs`, `ZevTeamProvider.cs`, a new versioned migration, API registration, three affected provisioning/grant files, matching backend checks, generated OpenAPI/client and exact edge routes. This specialist cannot independently accept their own code.
- Director: this decision and integration/release evidence; `ops/zev/local-agent/agent/meeting.py`, its bridge/Docker hook and matching Python tests; team integration documentation and source inventory.
- Frontend specialist additionally owns `AdminAssistant.svelte` identity presentation, `zev-voice.ts` Catreen wake alias/profile greeting and a new bounded team panel after the DTO contract is agreed. Existing ZEV wake aliases remain valid. Authorized internal navigation retains an already opted-in visible session; leaving authorized surfaces, hiding the page, closing, logout or denial stops it.
- A separate Release Reviewer will independently inspect the exact candidate and evidence after implementation.

## Asset preparation gate after file recovery

The Engineering asset specialist and Delivery Manager independently inspected the recovered GLB structures and exchanged concerns directly. The full-body file has a skeletal rig, existing clothing, facial shapes and an animation. The other file is a high-density, untextured head/hair/bust sculpt without a skeleton, facial shapes or animation. Replacing the first head with the second does not preserve the first head's facial deformation automatically.

Delivery challenged facial deformation, neck weights and resource budgets. Engineering accepted a static preparation fallback unless the real combined deformation can be verified, and agreed to inspect neutral front/side and neck close-ups. Engineering challenged whether an unfinished model should block the independently working source integration; Delivery agreed that source can ship with its truthful unavailable-renderer state while visual release stays held.

Both returned **GO** for a separate, reversible asset preparation package: use the actual donor head and full-body source, preserve the originals and embedded attributions, fit opaque black/gold clothing as a real mesh with body weights, and measure against the existing 120,000-triangle/eight-skinned-renderer/sixteen-material/2,048-texture ceilings. These are targets, not a predeclared pass. **HOLD** remains for final facial rig, natural speech/walk quality and Unity visual release until observed evidence exists. No automatic Appearance Reviewed flag, generated runtime manifest or deployment follows from this gate. The asset specialist owns only temporary `/tmp/catreen-assets/**`; resulting deliverables must be retained in Library before handoff.

## Acceptance

One assistant session and at most one character runtime; no top-bar brain; sidebar-bottom slot with reachable mobile controls; existing authorized ZEV tools remain available. No character instance on unauthenticated/denied views. Missing or invalid manifests leave conversation usable and state the character is unavailable. Suspend offscreen rendering and clean up on session end. Honor reduced motion, explicit voice opt-in, cancellation and visibility. Send only bounded presentation state and actual playback levels to Unity, never credentials, private prompts or claimed hidden thoughts. A measured audio envelope is not phoneme-accurate lip sync. Code changes and deployment continue through the existing review controls.

## Evidence and delivery

The initial source integration was prepared while both GLBs were unavailable. Both exact original files have since been recovered from the authorized Library into the current conversation workspace, with their Library identity/version attributes verified: `realistic_female.glb` (132,067,592 bytes) and `sculpt_girl.glb` (62,277,860 bytes). Blender 4.3.2 inspection confirmed the full-body source at 82,137 triangles and the static sculpt at 1,636,424 triangles. The subsequent Engineering/Delivery preparation decision is recorded above. The original source files remain unchanged; preparation outputs belong to a separate asset package and are not an approved runtime manifest.

The source checks completed before publication include:

- Clean .NET Release build with zero warnings/errors; provider checks and real TestServer authorization/HTTP checks passed.
- Full migrations on a fresh disposable PostgreSQL 16.2 cluster, team authority/CAS/snapshots/retention/budgets/revoked completion/expiry/recovery checks, and actual two-connection replay/single-flight races passed. PostgreSQL 18 CI remains required.
- Generated OpenAPI and TypeScript client changed only by the two team paths and ten new schemas. Exact edge routing checks passed 59/59. The source inventory regenerated and checked with 560 operations, 98 pages, 500 tables and 871 relationships.
- The Python worker suite passed 434 checks before the final deferral-reason repair; the current meeting and source-map slice then passed 40/40, including the added unavailable-inference regression.
- Pure Catreen C# protocol checks passed 24 cases and immutable Python exporter checks passed six. These do not compile UnityEngine or Editor scripts.
- Svelte check completed with zero errors and 63 existing warnings, and the production frontend build passed. Eight real desktop/phone browser cases passed with disposable API/audio/Unity providers: missing-model and singleton runtime states, initial-hidden recovery, profile greeting, role disposal, roster save, durable receipts and collapse/uncertainty without replay.

The independent reviewer found and had the owners repair cross-session runtime overlap, unconfirmed Quit handling, UTC wire timestamps, no-op roster revisions, accurate inference-unavailable receipts, team state on collapse, and first-load visibility recovery. The reviewer reran the relevant runtime/team client, meeting and exporter checks and inspected browser screenshots. The final voice regression/full frontend unit result, exact candidate SHA and required CI remain release gates.

The Unity Editor remains unavailable. Source checks and synthetic browser fixtures do not establish Unity compilation, a finished combined character, believable motion, or production performance. Source release and the separate visual release must be described independently; no production deployment occurred.
