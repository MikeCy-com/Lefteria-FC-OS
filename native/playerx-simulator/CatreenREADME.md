# Catreen: the visible companion for ZEV

Catreen uses the existing ZEV conversation, permissions, memory and work engine. The Unity scene is a client-side visual. It does not contain another language model, microphone, speech service, tool executor or network client. One instance belongs to the authenticated workspace and moves between sidebar slots as the user navigates.

## Current asset and build status

The requested `realistic_female.glb` and `sculpt_girl.glb` were unavailable when the source integration began. Both original files have since been recovered from the authorized Library for inspection and Blender preparation. Their combination, clothing, rig and render are a separate asset acceptance step; no approved character build is bundled by this source integration. The sidebar must keep the working conversation available and show the missing visual state until a reviewed build exists.

This repository contains the presentation protocol, animation controller builder, reviewed-asset checks and isolated export tooling. The Unity Editor is not available in the implementation workspace. Passing the ordinary C# protocol checks or Python export checks does **not** prove Unity compilation, a Web player build, visual quality, believable movement or lip synchronisation.

## Prepare the requested model

Inspection identifies `realistic_female.glb` as the rigged full-body source and `sculpt_girl.glb` as the static sculpted head/hair/bust source. The latter has no skin, facial shapes or animation; the full-body file's original face shapes cannot simply be reassigned to it. Preserve both originals and their embedded attributions. Complete and review the separate combined model through these steps:

1. Align the selected head to the body in metres. Remove the unwanted head, bridge and retopologise the neck, correct normals and material transitions, and check the seam from the front, back and sides. Joining two objects alone does not produce a finished character.
2. Fit an opaque outfit to the adult body. The proposed appearance is a fitted black blouse or jacket and tailored trousers with subtle gold details. Check shoulders, elbows, waist, hips and knees throughout motion. Clothing must be a weighted mesh that follows the body; a colour change on the skin is not clothing.
3. Use one valid Humanoid skeleton, one root Animator and a neutral forward-facing bind pose. Transfer and review skin weights after combining the head. The root sits at the soles, has unit scale and faces +Z. Avoid changing facial proportions merely to fit an incompatible neck.
4. Author and test a jaw-open blend shape and separate left/right blink shapes. The current speech bridge supplies actual playback energy, so the mouth movement is an amplitude-driven approximation. It is not phoneme or viseme alignment. Accurate lip articulation requires authored mouth shapes and timed speech phonemes in a later compatible speech path.
5. Supply distinct, looping, in-place Humanoid clips for idle, walking and conversational gestures. Remove animation events. Check contact, balance, hands and the clothing in Unity before marking the definition reviewed. A Humanoid mapping does not create these animations or facial shapes automatically.
6. Export a reviewed game-ready FBX prefab with its materials and textures. The existing project has no glTF import package; the build tool does not silently install one or pretend that a GLB filename is a Unity prefab. Keep the final avatar within 120,000 triangles, eight skinned renderers and sixteen material slots. Use non-readable textures at most 2,048 × 2,048. These are asset ceilings, not measured memory or performance results.

Use the existing pinned Unity **6000.3.31f1** with Web Build Support. Leave the reviewed prefab's Animator Controller unassigned; the isolated build supplies its own three-state controller. Create a **Catreen → Reviewed avatar definition** asset under `Assets/Catreen/Reviewed/`. Assign the combined visual prefab, the three clips and exact renderer paths/blend-shape names. Record what was reviewed and then enable **Appearance Reviewed**. Select the definition and run **Catreen → Validate selected avatar definition**. The validator rejects absent assets, invalid Humanoid mapping, unbound facial shapes, external scripts/components, missing review and oversized dependencies.

## Build without the football simulator assets

Unity includes every `Resources` asset in a normal project build. Building a Catreen-only scene directly from the PlayerX project would still include unrelated football data. This tooling first creates a temporary separate project containing only the reviewed definition's approved asset dependencies, the six Catreen source/assembly files and its linker preservation file. It does not change the PlayerX scene or its build commands.

From the repository root, with the original project closed in Unity:

```bash
python3 native/playerx-simulator/Tools/build_catreen.py \
  --unity "/path/to/6000.3.31f1/Editor/Unity" \
  --definition "Assets/Catreen/Reviewed/Catreen.asset" \
  --output "frontend/static/catreen"
```

Use the appropriate Unity executable path on Windows or macOS. The tool launches the existing project only to validate and stage asset dependencies, then builds WebGL in the isolated temporary project. Logs remain in `native/playerx-simulator/Builds/CatreenLogs/`, which is ignored by Git. It never uploads or deploys anything.

The export uses uncompressed Unity files, avoiding a new compressed-response header requirement in the existing server. A successful export contains four immutable files under `/catreen/Build/<buildId>/` and a small `/catreen/manifest.json`. Its fields are `version`, `buildId`, `loaderUrl`, `dataUrl`, `frameworkUrl`, `codeUrl`, `loaderIntegrity` and `totalBytes`. The ID is a SHA-256 content identity of all four named files; the loader also gets SHA-384 browser subresource integrity. These hashes are integrity identifiers, not a claim that the model or build was independently reviewed.

The complete uncompressed export must be at most **100 MiB**. A failed build, missing file or oversized result never replaces the current manifest. Existing immutable versions are retained for rollback. Remove old versions only through a separately reviewed deployment cleanup. Preserve the previous manifest to roll back a visual release.

## Runtime contract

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
dotnet run --project native/playerx-simulator/CatreenChecks/Catreen.Checks.csproj --configuration Release
python3 -B -m unittest discover -s native/playerx-simulator/CatreenChecks -p 'test_*.py'
```

`CatreenChecks` intentionally sits beside the existing `Checks` directory. The PlayerX simulator project recursively compiles C# files below its own directory, so nesting another executable there would change the simulator build.

Before a visual release, run the real Unity export and inspect the combined character in desktop and phone browsers. Check the head/neck seam, opaque outfit under every supplied clip, entrance foot contact, facial shapes, speaking/cancellation timing, quiet mouth during listening, reduced motion, route continuity, background behaviour, logout disposal and return after a failed load. Measure first usable frame, total browser memory, GPU use and long-conversation stability on the same target devices. The source checks do not replace these observations.

Official references used for this integration:

- [Unity 6.3 browser scripting integration](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/interactingwithbrowserscripting/web-interacting-browser-js-to-unity)
- [Unity 6.3 Web performance considerations](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/performance)
- [Unity 6.3 Web memory](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/memory)
- [Unity 6.3 Web Player settings](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/class-player-settings-web-gl)
