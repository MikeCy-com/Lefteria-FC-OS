# Catreen: the visible companion for ZEV

Catreen uses the existing ZEV conversation, permissions, memory and work engine. The Unity scene is a client-side visual. It does not contain another language model, microphone, speech service, tool executor or network client. One instance belongs to the authenticated workspace and moves between sidebar slots as the user navigates.

## Current asset and build status

The two supplied source assets have been recovered and inspected: `realistic_female.glb` (132,067,592 bytes; 28 meshes, two skins including a 102-joint body skin, one animation, 28 materials and multiple facial morph-target sets) and `sculpt_girl.glb` (62,277,860 bytes; 17 meshes, no skin and no animation). They are source assets, not a finished combined avatar. The exact user-provided appearance reference is the attached black sleeveless collared sports mini-dress with a short fitted silhouette and centre-front zip. This reference defines the garment and styling; it does not replace either supplied mesh. No approved combined character or Unity render is bundled yet. The sidebar must keep the working conversation available and show the visual-unavailable state until a reviewed build exists.

This repository contains the presentation protocol, animation controller builder, reviewed-asset checks and isolated export tooling. The Unity Editor is not available in the implementation workspace. Passing the ordinary C# protocol checks or Python export checks does **not** prove Unity compilation, a Web player build, visual quality, believable movement or lip synchronisation.

## Prepare the requested model

Inspection identifies `realistic_female.glb` as the body source and `sculpt_girl.glb` as the exact requested sculpted head source. The body has a 102-joint skin and one animation; its mesh primitives include facial morph targets, but those targets belong to the body's original face and cannot simply be transferred to the separate static sculpt. The sculpt has no skin, facial shapes or animation. Preserve both originals and their embedded attributions. The supplied appearance reference is a black, sleeveless, collared, centre-zip, fitted sports mini-dress with a short mid-thigh hem; match its silhouette, collar, zipper, fabric finish and minimal styling, while retaining the exact supplied body and sculpted face. Do not substitute generic head/body assets. Complete and review the separate combined model through these steps:

1. Align the selected head to the body in metres. Remove the unwanted head, bridge and retopologise the neck, correct normals and material transitions, and check the seam from the front, back and sides. Joining two objects alone does not produce a finished character.
2. Model the reference garment as a separate opaque, fitted black sports mini-dress: sleeveless shoulder openings, structured polo-style collar, centre-front short zipper, close-fitting torso/waist, and short skirt hem at mid-thigh. Match the reference proportions and finish rather than inventing trousers, a jacket, a white dress or extra decorative club branding. Build actual garment geometry with suitable thickness, seams and skinning/cloth deformation. Check shoulders, chest, waist, hips and skirt hem through idle, walking and gestures. Clothing must be a separate weighted mesh; changing skin material is not clothing.
3. Use one valid Humanoid skeleton, one root Animator and a neutral forward-facing bind pose. Fit the sculpted head to the body's neck using measured transforms, retopology/neck bridging and reviewed skin weights. Do not distort the sculpt's facial proportions to force a fit. The root sits at the soles, has unit scale and faces +Z.
4. Because the sculpt has no facial rig, author facial deformation on the sculpt itself: jaw open, left/right blink, brows and a compact viseme set for Greek and English. Do not claim that the body's original face blendshapes drive the replacement sculpt. Bind the new shapes to the speech bridge. Playback-energy mouth motion is only a fallback approximation; natural lip sync requires timed phoneme/viseme events.
5. Supply distinct, looping, in-place Humanoid clips for idle, walking and conversational gestures. Remove animation events. Check contact, balance, hands and the clothing in Unity before marking the definition reviewed. A Humanoid mapping does not create these animations or facial shapes automatically.
6. Export a reviewed game-ready FBX prefab with its materials and textures. The existing project has no glTF import package; the build tool does not silently install one or pretend that a GLB filename is a Unity prefab. Keep the final avatar within 120,000 triangles, eight skinned renderers and sixteen material slots. Use non-readable textures at most 2,048 × 2,048. These are asset ceilings, not measured memory or performance results.

Use the existing pinned Unity **6000.3.31f1** with Web Build Support. Leave the reviewed prefab's Animator Controller unassigned; the isolated build supplies its own three-state controller. Create a **Catreen → Reviewed avatar definition** asset under `Assets/Catreen/Reviewed/`. Assign the combined visual prefab, the three clips and exact renderer paths/blend-shape names. Record what was reviewed and then enable **Appearance Reviewed**. Select the definition and run **Catreen → Validate selected avatar definition**. The validator rejects absent assets, invalid Humanoid mapping, unbound facial shapes, external scripts/components, missing review and oversized dependencies.

## Build without the football simulator assets

Unity includes every `Resources` asset in a normal project build. Building a Catreen-only scene directly from the PlayerX project would still include unrelated football data. This tooling first creates a temporary separate project containing only the reviewed definition's approved asset dependencies, the fixed Catreen source/assembly files and its linker preservation file. It does not change the PlayerX scene or its build commands.

From the repository root, with the dedicated Catreen project closed in Unity:

```bash
python3 native/catreen/tools/build_catreen.py \
  --unity "/path/to/6000.3.31f1/Editor/Unity" \
  --definition "Assets/Catreen/Reviewed/Catreen.asset" \
  --output "frontend/static/catreen"
```

Use the appropriate Unity executable path on Windows or macOS. The tool launches the dedicated Catreen project only to validate and stage asset dependencies, then builds WebGL in the isolated temporary project. Logs remain in `native/catreen/Builds/CatreenLogs/`, which is ignored by Git. It never uploads or deploys anything.

The export uses uncompressed Unity files, avoiding a new compressed-response header requirement in the existing server. A successful export contains four immutable files under `/catreen/Build/<buildId>/` and a small `/catreen/manifest.json`. Its fields are `version`, `buildId`, `loaderUrl`, `dataUrl`, `frameworkUrl`, `codeUrl`, `loaderIntegrity` and `totalBytes`. The ID is a SHA-256 content identity of all four named files; the loader also gets SHA-384 browser subresource integrity. These hashes are integrity identifiers, not a claim that the model or build was independently reviewed.

The complete uncompressed export must be at most **100 MiB**. A failed build, missing file or oversized result never replaces the current manifest. Existing immutable versions are retained for rollback. Remove old versions only through a separately reviewed deployment cleanup. Preserve the previous manifest to roll back a visual release.

## Runtime contract

### Timed facial visemes

The host may add five normalized, time-aligned display weights to the existing bounded v1 state: `visemeA`, `visemeE`, `visemeI`, `visemeO` and `visemeU`. Each value must be finite and between 0 and 1. The host remains responsible for deriving these values from the actual outgoing speech timeline; the Unity renderer does not infer phonemes from microphone input, text, timers or raw speaking state. All five weights and the jaw envelope are forced to zero when speech ends, the stage is hidden, the envelope becomes stale, or the state is rejected. The reviewed avatar must provide five distinct blend shapes on the configured mouth renderer, separate from `jawOpen`; the build validator refuses missing or aliased shapes. This is a presentation contract only: no speech provider or text is added to the Unity project, and the current host must not claim phoneme-accurate lip sync until it supplies real timed viseme events.


The host calls `SendMessage('CatreenBridge', 'ApplyState', json)` with at most 512 characters:

```json
{"version":1,"sequence":1,"phase":"speaking","visible":true,"reducedMotion":false,"speaking":true,"jaw":0.4}
```

`phase` is one of `idle`, `listening`, `processing`, `speaking`, `review` or `error`. `sequence` is a monotonically increasing non-negative integer. `jaw` is finite from 0 to 1 and comes only from actual outgoing audio playback; microphone input, processing activity and timer-generated motion do not drive it. The scene closes the mouth after a stale envelope, cancellation or loss of visibility. Browser/native synthesis without decoded audio can retain the speaking/body state with `jaw: 0`; it must not claim audio-driven facial motion.

After the first visible state, the host may call `SendMessage('CatreenBridge', 'Enter', '1')` once per authenticated session. The renderer makes a short forward entrance using the supplied walk clip, then switches to idle or conversational motion. Reduced motion skips the entrance and freezes optional body/blink animation. The host retains its entrance flag across renderer retries, so a failed load or navigation cannot repeat the greeting or walk. Visual entry does not authorize or start a microphone, generate a greeting or execute an AI command.

When hidden, the scene disables the camera and Animator and asks for a one-frame-per-second update rate. Visible idle requests 15 fps; speech/entry requests 30 fps. A hidden scene stops rendering the avatar, but the WebAssembly runtime still exists. These settings are requests to the browser and must not be reported as measured frame rates or zero CPU usage. Logout, an explicit unload or an unrecoverable load error calls the Unity instance's `Quit()` through the host.

The build starts with a **32 MiB WebAssembly heap**, allowed to grow to **256 MiB**. Browser JavaScript, downloaded assets, GPU textures and the rest of the application are additional. A realistic Unity character cannot honestly be described as a complete runtime below 1 MB. This work preserves the existing small voice-buffer goal separately and avoids loading another inference model on the VPS.

## Checks and acceptance

The protocol and exporter can be checked without Unity:

```bash
dotnet run --project native/catreen/Checks/Catreen.Checks.csproj --configuration Release
python3 -B -m unittest discover -s native/catreen/Checks -p 'test_*.py'
```

`Checks` belongs to the dedicated Catreen project and compiles only the presentation protocol and staging policy. It neither imports nor changes the PlayerX simulator checks.

Before a visual release, compare the actual Unity render side-by-side with the user-provided black zip-front dress reference and inspect the exact supplied body and sculpted face. Reject the asset if the head identity/shape is substituted, the body proportions change, or the garment differs materially from the reference. Inspect the head/neck seam from front, side and rear; dress opacity and fit under every clip; skirt deformation; entrance foot contact; facial shapes; Greek/English speaking and cancellation timing; quiet mouth while listening; reduced motion; route continuity; background behaviour; logout disposal and recovery after failed load. Measure first usable frame, total browser memory, GPU use and long-conversation stability on the same target devices. The source checks do not replace these observations.

Official references used for this integration:

- [Unity 6.3 browser scripting integration](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/interactingwithbrowserscripting/web-interacting-browser-js-to-unity)
- [Unity 6.3 Web performance considerations](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/performance)
- [Unity 6.3 Web memory](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/memory)
- [Unity 6.3 Web Player settings](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/class-player-settings-web-gl)


## Verified source and reference fingerprints (2027-01-02)

The actual uploaded files were re-read from their original bytes for this implementation pass. The following SHA-256 values identify the exact inputs used for structural inspection; preserve the originals and verify these hashes before any DCC import:

| Input | Bytes | SHA-256 | Verified structure |
|---|---:|---|---|
| `realistic_female.glb` | 132,067,592 | `a8179e2c23d579c718ef49e220a4be29ae3e9062f2328a1d1e79d2fc6358822b` | GLB 2; 173 nodes; 28 meshes; 2 skins (4 and 102 joints); 1 animation; 28 materials; 17 primitive groups with morph targets |
| `sculpt_girl.glb` | 62,277,860 | `83c31aaa7929e73e95a0d8851ef3c0f07d7458eccf65a688d63ec519ae13a308` | GLB 2; 21 nodes; 17 meshes; no skin; no animation; no morph targets |
| User's exact dress reference | 60,038 | `cb6049c221517be778046661fe8fe9fb788d7e972ae597208bf604a3e016e365` | 2000×2000 RGB image supplied in this conversation |

The dress reference is **black**, not white: fitted sleeveless sports mini-dress, structured polo-style collar, short centre-front zipper, short mid-thigh hem and minimal matte/stretch athletic finish. The reference image hash is a provenance fingerprint only; it is not embedded as a model texture or a garment mesh.

The body GLB's accessor bounds use a centimetre-like scale (the full body extends to approximately 176 source units on its vertical axis), while the sculpt's accessor bounds use a different orientation and scale (approximately 6.8 units vertically). Do not apply a guessed scale/rotation or simply parent the head. Determine transforms from anatomical landmarks in the DCC viewport, inspect front/side/rear, then bridge and weight the neck. The sculpt contains 1,636,424 source triangles according to the asset inspection; it must be retopologised/decimated with silhouette and facial identity preserved before meeting the 120,000-triangle runtime ceiling.

That initial structural audit did not produce a combined asset. A subsequent reversible static study now supplies preliminary donor alignment, optimization, actual garment geometry and Blender review renders through the commands in [README.md](README.md). These outputs remain unapproved: there is no verified facial rig, neck/clothing deformation, Unity prefab, rendered Unity acceptance or runtime manifest.


## Product boundary: Catreen is the ZEV executive companion, not a PlayerX athlete

Catreen is the persistent human presentation of the ZEV assistant inside **Lefteria FC OS**. She is not a PlayerX learner, footballer, athlete profile, simulator character, or part of PlayerX gameplay. The Unity code lives under the dedicated `native/catreen/Assets/Catreen` project, which uses the repository's pinned Unity 6000.3.31f1 toolchain independently. The build staging code deliberately copies only the Catreen presentation assembly and explicitly reviewed Catreen dependencies into a separate temporary Unity project; it rejects `Assets/PlayerX` and every `Resources` directory. The resulting WebGL character is hosted by the Lefteria FC OS admin sidebar and talks to the existing ZEV session. It contains no PlayerX gameplay, player data, football controls, AI model, microphone or task executor.

The source relocation is complete: `native/catreen` owns its minimal Unity package manifest, version pin, ignore rules, checks and export command. PlayerX scenes, gameplay, assets and project settings remain unchanged. The shared Unity version is a toolchain choice, not a product dependency. The CI commands now target the independent Catreen checks.

The two original GLBs remain user-provided Library inputs, not committed runtime assets. Their fingerprints above identify the inspected originals. Preserve their embedded source attributions and license terms in derived asset packages. A reviewed optimized FBX/prefab and source textures must be generated from those exact files, then included in the dedicated Catreen asset package under the agreed size ceilings. Do not copy the 126 MB and 60 MB source files into ordinary Git blobs or silently substitute another model. The exact attached black zip-front dress image is the garment reference. Until the DCC asset package, facial rig, clothing deformation, Unity build and visual comparison are complete, the character remains unavailable while the ZEV conversation works normally.
