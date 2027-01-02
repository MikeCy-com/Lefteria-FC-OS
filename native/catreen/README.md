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

The current branch's `native/playerx-simulator/Assets/Catreen` code is a temporary reuse of the pinned Unity 6000.3.31f1 toolchain. The build staging step creates a separate temporary Unity project and rejects PlayerX assets and Resources folders. A full source relocation into this dedicated product directory is the next source-organization step; do not make a partial move that breaks CI.

## First asset-production operation

Install Blender 4.x with the glTF 2.0 importer, then run:

```bash
blender --background --python native/catreen/tools/prepare_assets.py -- \
  --body /path/to/realistic_female.glb \
  --head /path/to/sculpt_girl.glb \
  --output /tmp/catreen-source-review.blend \
  --report /tmp/catreen-source-review.json
```

This first operation is intentionally non-destructive. It imports the exact originals into separate collections, measures geometry and world-space bounds, fingerprints the inputs and creates a neutral review scene. It does not guess anatomical alignment, join meshes, retopologise, transfer weights, fabricate the dress or claim a finished character.

## Required asset-production gates

1. Inspect anatomical landmarks and establish measured head rotation/scale/translation. Do not infer the transform from bounding boxes alone.
2. Fit the exact sculpt to the body, bridge the neck, correct normals/material transitions and preserve face identity.
3. Retopologise the 1.6M-triangle donor sculpt to a game-ready target while preserving its facial silhouette and details through appropriate normal maps.
4. Create the actual black sports mini-dress mesh: sleeveless, structured collar, centre zipper, fitted torso and short mid-thigh hem. Skin it to the body and validate deformation during idle, walk and gesture clips.
5. Author new jaw, left/right blink, brow and Greek/English viseme shapes on the donor sculpt. The donor has no rig; the body's original face blendshapes cannot be reused as though they belonged to it.
6. Build/review idle, walk and talk clips, then export a Unity Humanoid prefab and definition.
7. Run the existing isolated Unity 6000.3.31f1 WebGL pipeline. Compare front/side/rear renders against the supplied source and dress reference; test lip sync, motion, browser memory and performance.

No stage is complete merely because the source GLBs import. The Unity Editor and Web Build Support are required for the final build. Until a reviewed manifest exists, the OS must keep ZEV conversation working and display a truthful character-unavailable state.
