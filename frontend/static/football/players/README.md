# Shared academy footballer

The Training Hub game and coaching drill editor use the same local mesh, rig,
kit materials and motion functions in `src/lib/football/players.ts`. This asset
is a generic game character, not a photograph, scan or identity of an academy
member. Home, away and goalkeeper kits are presentation variants of one model.

## Sources and license

The anatomical mesh, male-young and moderate muscle targets, skin weights,
short04 hair and the two skin surfaces derive from MakeHuman **graphical data**.
Those assets are CC0-1.0; the upstream application code has a different license
and is neither imported nor distributed by this implementation.

- Core graphical-data revision: `a8bc2d54ff0ac92e78ff71431b1023eda42bf482`.
- [Upstream split-license statement](https://github.com/makehumancommunity/makehuman/blob/a8bc2d54ff0ac92e78ff71431b1023eda42bf482/LICENSE.md).
- [Official system-asset listing and CC0 status](https://static.makehumancommunity.org/assets/assetpacks/makehuman_system_assets.html).
- Official `makehuman_system_assets_cc0.zip`, last modified 14 April 2024.
- Skin and hair material headers explicitly record their September 2020 CC0
  release by Data Collection AB, Joel Palmius and Jonas Hauquier.
- `LICENSE-CC0.txt` contains the complete upstream graphical-asset dedication.
- `manifest.json` pins every consumed graphical source by URL and SHA256 and
  records the generated files, sizes and hashes.

The football shirt, shorts adaptation, socks, original coaching boots, studs, laces, kit atlas,
numbering and small presentation skeleton were created for this project.
The approved Lefteria crest is loaded from the existing `/mobile/club-logo.png`.
No FIFA/EA model, animation, texture, trademark or other competitor asset is used.

## PlayerX footwear

The PlayerX simulator uses [Football 3 Colors by f3c](https://sketchfab.com/3d-models/football-3-colors-991c204df0734daf8da4f4f9ebf74825)
under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The supplied
boot was scaled and aligned to the ankle. We mirrored the right boot for the
left foot, simplified the surfaces at two distances, resized the texture and
fitted the sock cuffs. The boot credit travels with the PlayerX mesh data and
the self-contained match model. Preserve this attribution when redistributing.

Both teams and keepers share one boot texture. The footwear replaces the old
uppers, laces, soles and studs before morph targets are built. The PlayerX
athlete has 10,476 vertices and 16,679 triangles up close, and 3,472 vertices
and 4,475 triangles at distance. The drill editor retains its original model.

The generated mesh and texture are committed. To rebuild both from the supplied
pair, use Node 24, the locked frontend dependencies and ImageMagick from
`frontend`. The first step checks the source digest and both feet. Only the
second step is required to rebuild the match from the committed assets.

```sh
node scripts/build-playerx-boots.mjs /path/to/PlayerX-Boots.glb
node scripts/build-playerx-glb.mjs
node --test tests/playerx-boots.test.mjs tests/playerx-match-rig.test.mjs tests/football-practice-anatomy.test.mjs
```

## Runtime shape

The compact quantized mesh is bundled at two detail levels:

| File in `src/lib/football/` | Vertices | Triangles |
| --- | ---: | ---: |
| `player-mesh.json` | 10,702 | 17,751 |
| `player-mesh-low.json` | 3,509 | 5,002 |

Geometry initialization is synchronous and never depends on a remote service.
The two masked photo-based skin textures and short-hair alpha surface load from
this same-origin folder. A valid local procedural material remains visible if
an image fails; scene-owned resources cancel late image callbacks and dispose
the textures, materials, geometry and per-player bone textures together.

The rig contains 14 bones. Both detail levels share one skeleton and material
array per player. Near geometry switches to the distant mesh beyond 13 metres;
the near mesh returns below 11 metres. This hysteresis prevents repeated switches
at the boundary. Mesh geometry and surface textures are shared within each scene;
only the skeleton and numbered shirt differ by player. The existing
canonical game actors, roots, command stream, collisions, receipt and scoring
logic are not changed by this asset. The torso pivots at the hips and the skin
weights deform the elbow, shoulder, neck and knee areas continuously.

Only the head/neck, exposed arms/hands and knees remain in the skin geometry.
The body beneath the shirt, shorts, socks and boots is removed. Unused areas of
the source skin atlases are masked before the JPEGs are emitted. The source
unclothed body, helper meshes and original full-body textures are not shipped.

## Rebuild

Requires Blender 4.3 or later; there is no Blender or MakeHuman dependency in the
app or CI runtime. From the repository root:

```bash
blender --background --factory-startup --python-exit-code 1 \
  --python frontend/scripts/build-football-player.py -- \
  --cache /tmp/lefteria-player-assets
```

The compiler downloads only the individually pinned graphical files when the
cache is empty. It uses bounded HTTP byte ranges for the large system-asset ZIP
and refuses a server that ignores them. Every file must match its expected hash
before use. It parses graphical data with project-owned code, removes hidden
surfaces, reposes the anatomy to the existing contact rig, reduces topology,
quantizes attributes and writes the local runtime assets and manifest.

Use `--output <temporary-directory>` and `--mesh-output <temporary-file.json>`
for an isolated regeneration. Blender patch versions can alter decimation or
JPEG encoding; compare the manifest and inspect the resulting model before
accepting regenerated files.

Visual acceptance covers the actual app's Follow camera and the shared model's
front, side, back and passing pose. An isolated model-inspection image verifies
asset anatomy/UVs only; it is not evidence that a complete coaching workflow or
production account has been exercised.
