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

## Continuation: immersive page, independent project and main integration

The owner's latest instruction makes `/admin/zev` the Catreen-only stage with one upper-right keyboard fallback. This continuation stays within the approved presentation, voice-lifecycle and reversible static-preparation scopes. Operational panels now live at `/admin/zev/settings`; existing `#zev-*` and `#catreen-team*` links redirect there. The stage mounts neither the control center nor its health/activity observers. The keyboard fallback holds the existing conversation, voice opt-in, renderer recovery and navigation controls. Closing it preserves an opted-in conversation; explicit stop, hidden state, revoked authority and logout still dispose capture.

The earlier temporary PlayerX paths in the ownership section are superseded by `native/catreen/Assets/Catreen/**`, `native/catreen/Checks/**`, `native/catreen/tools/**`, and `native/catreen/BUILD.md`. Catreen now owns a separate pinned Unity project, minimal packages, build stage and CI check paths. PlayerX scenes, gameplay, assets, packages and project settings remain unchanged. The staging validator uses a tested dependency policy that admits only reviewed Catreen assets and the fixed presentation scripts; it rejects other asset roots, path traversal and every `Resources` directory.

The frontend specialist owns the route/session/fallback and activity integration. The Director owns native Android route consent, observed TTS-start callbacks, project relocation and integration evidence. The asset specialist owns `prepare_assets.py`, `prepare_static_fit.py` and temporary DCC outputs under `/tmp/catreen-work/character-prep`; final review files are retained in Library. A separate read-only reviewer inspects the combined source and evidence. This updates paths and assignments without approving a finished avatar or deployment.

Android voice accepts the pinned-origin top-level `/admin` and `/admin/zev` surfaces (including a trailing slash), while settings and unrelated paths remain denied. Native TTS presentation starts from the actual utterance-start callback and rejects stale turn IDs. Neither the browser nor the native synthesized-voice path invents PCM mouth movement when no decoded outgoing audio exists.

Main commit `bb27db2ce8c5028c977cbd9f1c5d3f717367cbe2` adds observed activity and voice-memory retention. The integration keeps both team and activity endpoints/checks, retains upstream audio-memory handling, and exposes the activity view in the settings disclosure. The legacy full conversation can display activity without a second decorative brain. Compact and immersive presentations do not mount another activity observer.

Observed checks after this integration: Svelte check reports zero errors and 63 existing warnings; the focused activity/audio/local/private/native voice suite passes 65 checks; exact edge-route checks pass 60. The prior full frontend run passed 3,174 tests with one skip. Ten real Chromium desktop/phone Catreen cases pass using disposable API/audio/Unity lifecycle providers, including closed-fallback speech, focus restoration, settings access, zero stage probes, one runtime, revoked-role cleanup and durable team receipts. These providers do not prove a real Unity render or native Android device behavior. The pure Catreen protocol/staging-policy checks pass 47 cases and exporter checks pass six; phone Java compiles against Android API 36 and WebKit 1.12.1, and its route/consent/start-callback policy checks pass.

Blender 4.3.2 is now available and has executed source preparation against both exact uploaded GLBs and the attached dress reference. Static fitting is a separate, unapproved DCC study. It does not supply a facial rig, verified clothing deformation, finished walking/talking clips, a reviewed Unity definition or a runtime manifest. Unity Editor compilation and actual appearance/motion/device acceptance remain visual-release gates.

## Verified continuation result

Independent review found a remaining native mounted-panel issue: entering the allowed stage from settings retained the old blocked route state. The frontend now reconciles native eligibility on pathname changes, preserves the existing opted-in host across the two allowed routes, disposes it on settings, rejects stale callbacks and reconnects when returning. Native pages cannot fall back to browser recognition. New pinned-origin desktop/phone fixtures prove these transitions with all traffic served by the disposable local app. Ordinary immersive checks were rerun after this fix; they also pass.

The final frontend check reports zero errors and the same 63 existing warnings; its production build passes. After the native fix, 51 focused voice tests pass. The merged activity/audio/voice suite previously passed 65 checks. Ten affected session-browser cases also pass: desktop/phone activity, batch renewal, identical polling and late 401/403 responses. Session renewal explicitly closes the fallback, clears prior context, and requires the keyboard control to reopen it. The operational inventory now points the ZEV research workflow to settings while retaining an empty operation set for the stage; the affected worker suite passes 79 checks and the source map validates with 561 operations, 99 pages, 503 tables, 873 relationships, 44 modules and 15 findings.

Locked .NET restore and Release API/integration builds pass with zero warnings/errors. The backend no-provider suite passes, including real in-process authorization and cancellation checks for team/activity endpoints. The separate policy suite passes 95 checks. OpenAPI smoke export and TypeScript regeneration reproduce the committed generated files exactly. The Catreen 47-case protocol/policy suite, six exporter checks and Android route/consent/speech-start checks were rerun successfully. Actual phone Java compiles against Android API 36 and WebKit 1.12.1 with three missing AndroidX annotation enum warnings and an existing deprecated-API note; this is not physical-device acceptance.

`Catreen-Static-Study.zip` and its actual front/three-quarter Blender renders are retained in the owner's Library. The archive SHA-256 is `67f441ebf706e50b2d37c9880a2ce7f80e147b7e6215b5429eca265fcdba8265`. It includes an editable scene and static GLB, both preparation scripts, reproduction instructions, input/script fingerprints, source attribution and observed limitations. Blender measures 115,697 triangles, six mesh objects and 14 material slots; the GLB has zero skins and zero animations. The source inputs remain unchanged. Four real Blender CLI collision checks preserve inputs, and swapped input fingerprints are rejected before output.

The study improves the continuous neckline, shoulder join and waist/skirt transition, but shoulder/armhole finish, neck/material blending and overall fidelity still need production work. Appearance approval remains withheld. The Unity bridge currently supplies only an entrance walk followed by talk/idle; natural ongoing walking while speaking, facial/cloth deformation, an actual Unity build and target-device performance remain unfinished. No runtime manifest or production deployment is part of this continuation.

## Reconciliation after the owner's PR #1092 merge request

The owner subsequently requested inspection and merge of PR #1092. Its exact head `5bce042fea113a7e86bbb013c04f27b5831fe662` had 18 successful CI checks, no unresolved review threads, and separate read-only database/recovery and inference/Astra source approvals. GitHub merged it into main as `8552ec38995c4ecbfa9b7467a041ef27b19c54a7`. This supplied explicit source-merge authorization; it did not authorize a production migration, provider activation or deployment.

That main revision merged into the Catreen branch without conflicts. The additive worker packaging/bridge reconciliation preserves Catreen meetings and live activity while adding only the optional static Astra catalog and blank-default local review setting. No Catreen native or frontend runtime file changes in this reconciliation. A bounded independent review confirms that Astra provider code and secrets remain outside the worker, KVM1 cannot dispatch meetings/model calls, and model/GPU profiles remain separate opt-in files.

On the combined tree, the full local-worker suite passes 445 tests, the Astra operator suite passes 13, and the affected twin-host suite passes nine. The source inventory remains current with the counts recorded above. Required CI on the newly published Catreen head remains a separate release gate; #1092's green checks must not be reported as CI for #1093.
