# PlayerX training matches

On the PlayerX school origin, open **Αγώνας 3D**, select 5v5, 7v7, 9v9 or 11v11 and press **Σέντρα**. The red team attacks to the right on the map. The green marker follows the selected player. A round lasts three minutes of simulation time. The scoreboard counts possession only while someone controls the ball. A new match resets the local score.

| Action | Keyboard or mouse | Touch |
| --- | --- | --- |
| Move and sprint | WASD or arrows, hold Shift | Drag the stick to its edge |
| Pass | Space with direction, or click a teammate | Πάσα or tap a red teammate on the pitch or map |
| Cross or shoot | E or F, steer towards a corner | Σέντρα or Σουτ with the stick |
| Change defender or tackle | Q or X | Αλλαγή or Τάκλιν |
| Change camera | C or camera menu | Camera menu |
| Look around | Drag in Pro or Orbit, wheel to zoom | Drag in Pro or Orbit, pinch in Orbit |
| Pause and return | P or Escape, then Σχολή | Pause, then Σχολή |

This is a local practice game. It uses simplified restarts, a single period and automatic keeper distribution. It has no offside, fouls or online opponent. No match state is saved or submitted for assessment. The existing **Ελεύθερο παιχνίδι** has its own takes, review, first-person camera and fallback. The school verifies access before either mode mounts. Mecanim belongs to the separate Unity project.

## Match sizes

The selector uses metres for the touchline and goal line and measures goals between the posts and below the crossbar. The three smaller formats follow the [Cyprus FA Grassroots 2026–27 table](https://cfa.com.cy/images/DownloadsGr/%CE%A0%CE%91%CE%99%CE%94%CE%99%CE%9A%CE%91%20%CE%A0%CE%A1%CE%A9%CE%A4%CE%91%CE%98%CE%9B%CE%97%CE%9C%CE%91%CE%A4%CE%91%20GRASSROOTS%202026-2027.pdf). The club chose 105 × 65 m for 11v11 with [full-size goals](https://www.theifab.com/laws/latest/the-field-of-play/).

| Per side | Pitch | Goal |
| --- | --- | --- |
| 5 | 40 × 20 | 3 × 2 |
| 7 | 45 × 40 | 5 × 2 |
| 9 | 60 × 40 | 5 × 2 |
| 11 | 105 × 65 | 7.32 × 2.44 |

The separate 32 × 21 m possession exercise retains its existing measurements and replay coordinates.

## Stadium and advertising

The installed arena is a lightweight reconstruction from the supplied [Modern Stadium by Razny](https://sketchfab.com/3d-models/modern-stadium-21767e058e9e4df8a1c57352611756aa). The source is labelled Sketchfab Standard. Keep the GLB private. The offline baker measures seating, tiers and canopy and generates separate stands and roof sections with 16-bit indices. The simulation owns the grass, field markings, nets, clearances and LED boards. Sectors between the camera and play are hidden.

The web packet contains 253,082 triangles in 327,343 bytes. To rebuild with NumPy, run `python3 scripts/bake-playerx-stadium.py /private/modern_stadium.glb .` from frontend. The web build bundles the packet under `/_app/`. A failed request leaves a playable pitch. Only PlayerX uses this arena.

In **Website pages**, choose the Academy and **Πινακίδες γηπέδου PlayerX**. Choose up to eight published Academy sponsors and confirm each is suitable for all ages. Set inclusive Cyprus dates, order, colour, transition and 4–30 seconds per name. Enable, save the draft and have a publisher approve it. Disable and publish, or withdraw the page, to restore school messages. Editing a sponsor's name, logo reference or slug requires fresh approval. A public sponsor alone never opts in. Only plain names are shown.

The closed school host accepts `GET /playerx?boards=1` with `Accept: application/json`. The server uses two fixed anonymous reads and sends only the display settings and eligible names. Clients rotate locally, refresh about every 30 seconds and stop showing stale material after at most 45 seconds. Empty, offline and withdrawn playlists use the house rotation. No player data or third-party requests are needed. Reverting the release leaves a hidden, inert CMS record. Withdraw it first for a clean rollback.

## Implementation and assets

The Svelte component loads main.js on demand. The adjacent index.html is a Vite test entry outside the public directory and SvelteKit routes. No second deployment or dependency is required. The match uses the PlayerX venue, shared source athlete, foot placement, cameras' pixel budget and filtered PCF shadows. Only a match passes custom goal dimensions. Match.js advances the local state at 100 Hz independently of rendering. BallPhysics.js uses metres and seconds. Positive X is the home attack, Y is up and Z runs across the field.

The match uses the self-contained [player.glb](./assets/player.glb) with 16,679 and 4,475 triangles at its two levels of detail. HumanoidLoader.js checks the skeleton, materials and animation tracks before kick-off. A failed download or invalid model opens a retry screen. No placeholder player is created. Each athlete has independent bones and morph weights. Shirt panels, sleeves and shorts take team colours. Socks, eye and hair maps, skin and boot surfaces are independent of team. Both boots, laces and studs use one shared material in the skinned mesh. The lower sock edge turns inside the boot opening and moves with the foot. The rest of the sock transitions to the shin. The match, practice and replay use the same fitting and boot texture.

PlayerAnimator.js blends the six in-place locomotion clips by local velocity. The distance phase drives both legs and the mixed pose. The school’s two-link boot placement solver keeps control over planted ankles and the moment of ball contact. The four action envelopes fade over 150 milliseconds. The separate neck and head share a limited gaze and turning adds torso bank without moving the collision shape.

To regenerate the GLB with the locked Three.js dependency, run `node scripts/build-playerx-glb.mjs` from frontend. The exporter uses the existing clothed CC0 MakeHuman mesh, individual fingers, two skin textures, hair, the fitted PlayerX boots and local motion samples. See [asset provenance](../../../../static/football/players/README.md). No new body scan or motion-capture session was used. The existing material layout, metre scale, bone names and in-place clips are required. Compare close and broadcast cameras and check both teams before accepting replacement art.

## Verification

Run the following from frontend with the locked dependencies.

```sh
npm run check
npm test
npm run build
node --test tests/playerx-stadium.test.mjs tests/playerx-match*.test.mjs tests/playerx-free-play.test.mjs tests/playerx-retry.test.mjs tests/football-stadium-shell.test.mjs
```

Check signed-out, expired, unpaid and eligible users on an isolated school origin. For each size, play a pass, sprint, change camera, pause and resume. Check one active field, current score, player marker and clock. Switch formats before kick-off. Simulate a lost WebGL context, retry and return to school. Reopen the earlier drill and check its controls and replay. Measure frame pacing and memory on physical devices before release. Reverting the match commit restores the previous navigation and pitch options without changing stored data.
