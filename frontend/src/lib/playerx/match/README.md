# PlayerX training matches

On the PlayerX school origin, open **Αγώνας 3D**, select 5v5, 7v7 or 11v11 and press **Σέντρα**. The yellow team attacks to the right on the map. The green marker follows the selected player. A round lasts three minutes of simulation time. The scoreboard counts possession only while someone controls the ball. A new match resets the local score.

| Action | Keyboard or mouse | Touch |
| --- | --- | --- |
| Move and sprint | WASD or arrows, hold Shift | Drag the stick to its edge |
| Pass | Space with direction, or click a teammate | Πάσα or tap a yellow teammate on the pitch or map |
| Cross or shoot | E or F, steer towards a corner | Σέντρα or Σουτ with the stick |
| Change defender or tackle | Q or X | Αλλαγή or Τάκλιν |
| Change camera | C or camera menu | Camera menu |
| Look around | Drag in Pro or Orbit, wheel to zoom | Drag in Pro or Orbit, pinch in Orbit |
| Pause and return | P or Escape, then Σχολή | Pause, then Σχολή |

This is a local practice game. It uses simplified restarts, a single period and automatic keeper distribution. It has no offside, fouls or online opponent. No match state is saved or submitted for assessment. The existing **Ελεύθερο παιχνίδι** has its own takes, review, first-person camera and fallback. The school verifies access before either mode mounts. The separate Unity project is unchanged.

## Implementation and assets

The Svelte component loads main.js on demand. The adjacent index.html is a Vite test entry outside the public directory and SvelteKit routes. No second deployment or dependency is required. The match uses the shared stadium, concourse, kit, skinned players, foot placement, cameras' pixel budget and filtered PCF shadows. Only a match passes custom goal dimensions. 11v11 uses 105 × 68 m with a 7.32 × 2.44 m goal. Match.js advances the local state at 100 Hz independently of rendering. BallPhysics.js uses metres and seconds. Positive X is the home attack, Y is up and Z runs across the field.

The default rigs are the existing CC0 PlayerX meshes with authored near and distant topology. Their procedural stride, gaze and contact poses are layered with individually mixed actions. No external model or animation is downloaded at runtime. Optional reviewed, self-contained files under models/ must be named home.glb, away.glb and keeper.glb. Supply all three, in metres with +Z forward and in-place clips named Idle, Jog, Run, Sprint, StrafeLeft, StrafeRight, Kick, Pass, Tackle and GoalkeeperDive. A missing or unreadable set leaves the shared players active. Inspect rights, kit, scale, contact timing and device performance before adding art. The test GLB is a generated skinning fixture.

## Verification

Run the following from frontend with the locked dependencies.

```sh
npm run check
npm test
npm run build
node --test tests/playerx-match.test.mjs tests/playerx-free-play.test.mjs tests/playerx-retry.test.mjs tests/football-stadium-shell.test.mjs
```

Check signed-out, expired, unpaid and eligible users on an isolated school origin. For each size, play a pass, sprint, change camera, pause and resume. Check one active field, current score, player marker and clock. Switch formats before kick-off. Simulate a lost WebGL context, retry and return to school. Reopen the earlier drill and check its controls and replay. Measure frame pacing and memory on physical devices before release. Reverting the match commit restores the previous navigation and pitch options without changing stored data.
