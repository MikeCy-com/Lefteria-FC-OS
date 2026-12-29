# PlayerX Football Simulator

One local attacking possession with four attackers, three defenders and a goalkeeper for Windows x64, Android ARM64 and iOS. Start at number 9 on a 32 × 21 metre pitch. Find a teammate, beat the press and finish at the right goal. The formation and 50 ms simulation step follow PlayerX free play in [#1057](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1057).

## Play in the editor

1. Open this directory as a project in Unity 6.3 LTS `6000.3.31f1`. Allow Package Manager to resolve the pinned Input System and built-in modules.
2. Open `Assets/PlayerX/Scenes/Practice.unity`. Use **PlayerX → Validate practice** to check the scene, shaders, model data, textures, first pass, central save and a second-chance goal.
3. Enter Play mode in a landscape Game view. The practice component builds the pitch, articulated players, ball, camera and overlay at runtime.
4. Tap **Σουτ** or F with no direction. The keeper should stop the central shot. Watch the save at half speed and restart.
5. In TV view, tap number 11 on the map in the lower right. As number 11 receives the pass, aim down with the left pad or S and release a short shot toward the far corner. Try the same shot with a longer hold to see it go over the bar.

### Try a second chance

In TV view, restart at number 9. Press F or **Σουτ** while stationary. Aim diagonally up and right (W+D or the left pad) just as you release a short shot. Let go of the direction. At the edge of the gloves the ball can rebound towards number 11. Wait for **Δεύτερη ευκαιρία**, then tap a fresh shot aimed down (S) to finish across the goal. The angle and the timing of the first step matter.

For a defensive recovery, restart, pass to number 11 and tap a central shot immediately after reception. The keeper can parry towards a defender instead. Replay while the ball is loose and return. The scramble must continue from the same point without a buffered pass or shot.

### Controls

| Action | Touch or mouse | Windows keyboard |
| --- | --- | --- |
| Move | Drag the lower-left pad | WASD or arrows |
| Sprint | Drag to the edge of the pad | Hold Shift |
| Pass | Πάσα, a teammate number in TV view, or a teammate on the map | Space |
| Cross | Σέντρα | X |
| Shoot on release | Tap Σουτ or hold to raise the shot | Tap or hold F |
| Switch TV and first-person camera | Πρώτο πρόσωπο or Τηλεοπτική | C |
| Look around in first person | Drag sideways beyond the controls, including while moving with the other thumb | Q and E |
| Face the centre of goal | Προς το τέρμα | G |
| Replay or return | Επανάληψη or Επιστροφή | Tab |
| Toggle close-up during replay | Camera button | C |
| Restart | Από αρχή | R |

TV view uses the pitch axes. In first person, movement follows the camera. Aim a shot using the camera or steer up and down in TV view. Pass and cross toward the movement direction. Without a direction the game looks for a forward teammate. A goal, ball out of play, clean catch or defensive interception ends the possession. A parry leaves the ball live. Both teams chase automatically until someone reaches it. Kick controls are unavailable during that brief contest. The height indicator turns orange when a high strike risks clearing the bar.

The replay holds up to eight seconds in memory and starts in a close view of the ball. It records player positions, heading, stride phase, backswing, keeper movement, loose-ball motion and ball spin. First-person play briefly follows the ball when nobody has possession. The close camera rises when another player obstructs the line of sight. Watching freezes the live simulation, even during ball flight. Return restores the live state and aim, even after turning or facing goal in a first-person replay. Release held keys and touches after replay, restart, camera switches or returning from the background. The next press starts a new command.

## Developer checks

From the repository root with .NET 10 installed, run the game logic without the editor.

```sh
dotnet run --project native/playerx-simulator/Checks -c Release
```

The check project compiles the very same C# files as the Unity simulation assembly. It exercises movement at different frame rates, directed passes at the instant of reception, first touch, shot height, goalkeeper reaction and contact, pressure, input cancellation and replay. It decodes both meshes, checks the joint hierarchy and captured cycles, and compares live and replayed dives. A 1,911-shot sweep checks that parries resolve and that either team can win the ball. These cases are deterministic exercises, not a match probability model. Scene import and GPU rendering require Unity.

For Unity checks, run the following from this directory. Set `UNITY` to the editor executable. Install the matching target module first. Use a licensed editor, an Android SDK, NDK and JDK from Unity Hub for Android, and a Mac with Xcode for the iOS export and device run. The build methods produce development artifacts in `Builds/` only.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD" -executeMethod PlayerX.Editor.PracticeBuild.Validate -logFile -
"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget Win64 -executeMethod PlayerX.Editor.PracticeBuild.Windows -logFile -
"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget Android -executeMethod PlayerX.Editor.PracticeBuild.Android -logFile -
"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget iOS -executeMethod PlayerX.Editor.PracticeBuild.IOS -logFile -
```

| Target | Expected local output | Check on hardware |
| --- | --- | --- |
| Windows x64 | `Builds/Windows/PlayerXPractice.exe` and data directory | Resize the window, pass by number, turn, sprint, shoot and switch away with a key held. |
| Android ARM64 | `Builds/Android/PlayerXPractice.apk` | Steer and look with two fingers. Check both landscape rotations, background and resume. |
| iOS | Xcode project in `Builds/iOS` | Build and run on a device. Check safe areas, interruption during a cross and replay exit. |

Record the commit, device, aspect ratio, input result, frame time, memory, console output and a capture of actual play. Check Greek glyphs, jersey labels, both goals, radar hit targets, transitions between mesh detail levels, glove contact and the visibility of the ball in close-up replay. No stale pass or movement should fire on resume. Stay in draft until scene import and these checks have evidence.

## Architecture decision

Use a standalone Unity client for the first local exercise. The existing web practice, Java and Swift school apps, current .NET 10 API, PostgreSQL and assessed Football IQ rules keep their existing responsibilities. The development identifier is `cy.lefteria.playerx.practice`. The client has no account flow, analytics integration, student records, score submission, payment path or club session. A result here cannot complete a school assessment.

- `PlayerX.Simulation` has no Unity dependencies. It owns possession, bounded history and the fixed clock.
- `PlayerX.Practice` reads the snapshots, interpolates the scene and maps pointer and keyboard input to commands. The scene uses an original practice ground, skinned characters and a 32-panel ball.
- `PlayerX.Practice.Editor` contains the scene check and development builds. No changes to the main release pipeline are required for local checks.

## Animation and ball model

The two PlayerX player meshes share a 14-joint skeleton. The detailed mesh has 17,751 triangles and the distance mesh has 5,002. First-person and close replay cameras select the detailed mesh within 12 metres. The TV camera uses the distance mesh. The C# pose solver blends [recorded walking, jogging and football kick targets](ThirdParty/CMU-Motion.md) with procedural foot placement, reception and steering. The sprint adapts the captured jog. Holding shoot prepares the kicking leg, then release blends through the contact frame. Keeper shoulders and elbows track the catch point procedurally. Individual likenesses and detailed finger articulation are outside this exercise.

The client bundles unchanged copies of the repository's [CC0](ThirdParty/LICENSE-CC0.txt) exports from commit `e279e8b3d03ead6d622afbe723af5eda7cb71a25`. The two JSON files come from `frontend/src/lib/football/` and the hair and skin maps from `frontend/static/football/players/`. Both levels and the textures are packaged under `Assets/PlayerX/Resources/Footballer/` so local practice has no web dependency.

A fixed step drives ground passes, crosses and shots. The ball rolls around the axis perpendicular to its travel. Crosses and shots use a gravity arc with a selected target height for shots. The keeper tracks the ball before the kick, waits four ticks (200 ms) and estimates the intercept from observed flight. Each step checks the swept ball against defenders and a bounded body and glove region in front of goal. The earliest contact wins. A secure catch stops play. A glove-edge contact redirects the ball with reduced speed, a gravity arc, damped bounces and rolling drag. Players accelerate to intercept it while the keeper recovers. A defender can block at waist height and an attacker can collect below the knee. The first valid contact wins, with a stable slot order for exact ties. A deforming net and a second active goal are outside this exercise.

Future integration into the school app needs its own native lifecycle, permissions and device validation. Full matches, multiplayer and school handoff are outside this first PR. Roll back by reverting the isolated simulator changes. No service or data migration is involved.
