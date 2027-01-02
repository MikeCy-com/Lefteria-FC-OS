# Catreen — ZEV's human interface

Catreen is the visible human executive assistant for ZEV inside Lefteria FC OS. She is **not** a PlayerX athlete, learner, footballer or gameplay character.

- The existing ZEV service owns intelligence, conversation, memory, voice, tools and permissions.
- This product owns only Catreen's human presentation, asset preparation and Unity renderer.
- The renderer must never load another language model, microphone, speech service or task executor.
- PlayerX scenes, gameplay, assets, player data and builds must remain unchanged.

## Source assets

The two user-supplied GLBs are retained in the user's Library and are not copied into ordinary Git blobs:

- `realistic_female.glb`: required original body.
- `sculpt_girl.glb`: required original face/head donor.
- The supplied 2000×2000 reference is a black sleeveless collared fitted sports mini-dress with a short mid-thigh hem and centre-front zipper.

The Unity source is now an independent project in `native/catreen`, pinned to Unity **6000.3.31f1**. Open this directory in Unity Hub. Its own minimal package manifest contains only the animation, image-conversion and JSON modules. The build stage admits only reviewed `Assets/Catreen` dependencies and the fixed presentation scripts; PlayerX and all Resources folders are rejected before copying. The character build and checks are described in [BUILD.md](BUILD.md).

## First asset-production operation

Install Blender 4.x with the glTF 2.0 importer, then run:

```bash
blender --background --python-exit-code 1 --python native/catreen/tools/prepare_assets.py -- \
  --body /path/to/realistic_female.glb \
  --head /path/to/sculpt_girl.glb \
  --output /tmp/catreen-source-review.blend \
  --report /tmp/catreen-source-review.json \
  --render-directory /tmp/catreen-source-renders
```

This first operation is intentionally non-destructive. It imports the exact originals into separate collections, measures geometry and world-space bounds, fingerprints the inputs and creates a neutral review scene. It does not guess anatomical alignment, join meshes, retopologise, transfer weights, fabricate the dress or claim a finished character.

## Reversible static fitting study

Source preparation has been executed with Blender 4.3.2 against the two verified originals. The following separate operation produces an editable static study, a compact GLB, measured JSON report and actual Blender review renders:

```bash
blender --background --python-exit-code 1 --python native/catreen/tools/prepare_static_fit.py -- \
  --source-review /tmp/catreen-source-review.blend \
  --source-report /tmp/catreen-source-review.json \
  --output-directory /tmp/catreen-static-study \
  --render
```

The study uses a snapshot of the source body's first animation frame, a measured uniform transform of the actual donor head, and separate black dress, polo collar and zipper geometry. It preserves the original GLBs and source-review file. Its visible body proportions are retained; hidden surfaces beneath opaque clothing are removed only on the review copy. The optimized donor, preliminary materials, garment and neck junction remain subject to visual review.

The exported study has no skinning or animation. It is not a Unity prefab and cannot be placed in the runtime manifest. The JSON report records `static_fitting_study_only`, `not_reviewed`, input fingerprints, source attributions, measured geometry and omitted production work. Keep both source licenses/attributions with derived files. Final facial rigging, weighted clothing, neck deformation, natural motion and Unity acceptance still require the gates below.

## Required asset-production gates

1. Inspect anatomical landmarks and establish measured head rotation/scale/translation. Do not infer the transform from bounding boxes alone.
2. Fit the exact sculpt to the body, bridge the neck, correct normals/material transitions and preserve face identity.
3. Retopologise the 1.6M-triangle donor sculpt to a game-ready target while preserving its facial silhouette and details through appropriate normal maps.
4. Create the actual black sports mini-dress mesh: sleeveless, structured collar, centre zipper, fitted torso and short mid-thigh hem. Skin it to the body and validate deformation during idle, walk and gesture clips.
5. Author new jaw, left/right blink, brow and Greek/English viseme shapes on the donor sculpt. The donor has no rig; the body's original face blendshapes cannot be reused as though they belonged to it.
6. Build/review idle, walk and talk clips, then export a Unity Humanoid prefab and definition.
7. Run the existing isolated Unity 6000.3.31f1 WebGL pipeline. Compare front/side/rear renders against the supplied source and dress reference; test lip sync, motion, browser memory and performance.

No stage is complete merely because the source GLBs import. The Unity Editor and Web Build Support are required for the final build. Until a reviewed manifest exists, the OS must keep ZEV conversation working and display a truthful character-unavailable state.
