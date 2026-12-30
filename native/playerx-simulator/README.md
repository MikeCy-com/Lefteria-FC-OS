# PlayerX Football Simulator

One local attacking possession with four attackers, three defenders and a goalkeeper for Windows x64, Android ARM64 and iOS. Start at number 9 on a 32 × 21 metre pitch. Find a teammate, beat the press and finish at the right goal. The formation and 50 ms simulation step follow PlayerX free play in [#1057](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1057).

## Play in the editor

1. Open this directory as a project in Unity 6.3 LTS `6000.3.31f1`. Allow Package Manager to resolve the pinned Input System and built-in modules.
2. Open `Assets/PlayerX/Scenes/Practice.unity`. Use **PlayerX → Validate practice** to check the scene, shaders, model data, textures, first pass, central save and a second-chance goal.
3. Enter Play mode in a landscape Game view. The practice component builds the pitch, articulated players, ball, camera and overlay at runtime.
4. Tap **Σουτ** or F with no direction. The keeper should stop the central shot. Watch the save at half speed and restart.
5. In TV view, tap number 11 on the map in the lower right. As number 11 receives the pass, aim down with the left pad or S and release a short shot toward the far corner. Try the same shot with a longer hold to see it go over the bar.

### Record the Game view in Play Mode

1. Open only `Assets/PlayerX/Scenes/Practice.unity` in the licensed Unity 6000.3.31f1 Editor. Use the built-in renderer. Set the Game view to **1280 × 720** or **1920 × 1080**.
2. Press Play, click inside Game and press **F8** once. Leave the Game tab active at the same size until the folder opens. Esc, switching away, pausing, recompiling or resizing cancels the recording. Finish any live input first. The check clears held inputs and restores your live session, camera and lighting.
3. Extract the entire `Builds/PlayChecks/PlayerX-Play-*.zip` locally. Open **review.html** in the extracted folder. Choose **Περπάτημα με μπάλα**, **Ντρίπλα**, either **Στροφή**, **Όρθιο τάκλιν**, **Πλάγια απόκρουση** or **Κεντρική απόκρουση**. For a close look at the receiver choose **Υποδοχή με αριστερό**, **Υποδοχή με δεξί** or **Υποδοχή ψηλής πάσας**. Select **Πρώτη επαφή** and step back through the plant and forward into the exit. For a reversal, choose **Φρενάρισμα και στροφή αριστερά** or **Φρενάρισμα και στροφή δεξιά**. Jump to **Μεταφορά βάρους** and compare the outside foot, knees and head before and after the marker. Select **Πάσα στη στροφή · 7 → 9** for the return after a long touch. Jump to **Επαφή με την μπάλα**. Check the outside boot through the approach, then advance one frame at a time as the ball passes behind the leg. The camera stays with number 7 until the defender intercepts the pass. Pass, cross and shot are also available. Use **−1** and **+1** or loop at quarter, half or normal speed. The two live views are stills.
4. Jump to the marked stride, change of direction, recovery or ball contact. Inspect the planted boot, free ankle, arm balance and return to stride. At each save step back from contact to see the measured stance and drive. Inspect both palms, the ball and the landing in the fixed keeper view. The primary source underneath each frame follows the pose being sampled. At keeper contact the procedural solver takes over completely.

F8 drives separate scripted possessions through the normal simulation and replay path. It checks the current camera, HUD repaint, visible HUD pixels, pitch, shaders, changing frames and use of fifteen match sequences, allowing for private kick overrides. A successful export contains 603 Game-view JPEGs across 18 scenes, a local viewer, the SkillCorner MIT notice and `report.json`. Replay images are spaced by 1/60 s of simulation time. Image encoding can slow down the Editor while recording. The report measures 60 real Editor intervals during the TV sprint, after 18 warmup frames and before any image readback. This is a short Editor sample. Test physical controls, sustained performance and temperature separately on each target device. No desktop recording or upload takes place.

Use the [football capture guide](FootballCapture.md) for private recordings. F8 works with the bundled movement when no recording is available. Keep raw recordings outside this repository. Only share the review ZIP if its images are cleared for review.

### Capture a visual check in Edit mode

1. Open `native/playerx-simulator` from the PR branch as the project in Unity Hub. Use the licensed Editor with a graphics device. Wait for import and script compilation to finish. Stay outside Play mode.
2. Select **PlayerX → Capture visual check**. The command renders the saved practice scene in a private preview using the game camera. It leaves edits in open scenes alone.
3. The Editor reveals a new `PlayerX-*.zip` under `Builds/VisualChecks/`. It contains 20 PNGs and a JSON report. Review the files locally. The command does not upload them or collect credentials.

The TV, cut, tackle, goal and portrait views are 1600 × 900. First person uses a 1560 × 720 landscape target. Compare the pitch edges, chalk stability, kit prints, contact shadows, boot reach and ball clearance at the net and after recoil. Frames 07–09 show the resting striker, wing and keeper. Compare frame 10 with 07 for eye direction, brow tension, breathing and the hairline in motion. The portrait camera uses the same detailed match player, head joint and shader as play. Frames 11–13 show glove contact, a landing with the ball and a live parry. Look for an uninterrupted grip during the catch, grass clearance on landing and separation from the gloves after the parry. Compare the same right hand at rest and under load in frames 14–15. Check finger separation, thumb opposition, a continuous wrist and highlights on the moving knuckles. Frame 16 shows a full-body running pose from the side so the knee, elbows and ground clearance can be inspected.

Compare the height of the boot in frames 17 and 18, 150 ms after the pass and cross. In frame 19, check the nose, eyelids and jaw in three-quarter view under low sunlight. Frame 20 repeats the first-person view of 02 under floodlights. Check the lit pitch against the darker stands.

The report records time, Unity version, graphics backend, colour space, frame identifiers and contrast. Field views check the pitch colour. Portrait and hand views use a separate central contrast and warm-pixel check calibrated for these three materials. All 20 views check for missing contrast, duplicates and conspicuous magenta errors. This is a camera readback check. Inspect HUD, controls, animation continuity, frame time and memory separately in Play mode and on target hardware.

For a graphics-enabled batch run, launch the matching licensed Editor from the project directory. Keep graphics enabled. A failed run leaves no new completed archive.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD" -executeMethod PlayerX.Editor.PracticeCapture.Run -logFile -
```

### Try a second chance

In TV view, restart at number 9. Press F or **Σουτ** while stationary. Aim diagonally up and right (W+D or the left pad) just as you release a short shot. Let go of the direction. At the edge of the gloves the ball can rebound towards number 11. Wait for **Δεύτερη ευκαιρία**, then tap a fresh shot aimed down (S) to finish across the goal. The angle and the timing of the first step matter.

For a defensive recovery, restart, pass to number 11 and tap a central shot immediately after reception. The keeper can parry towards a defender instead. Replay while the ball is loose and return. The scramble must continue from the same point without a buffered pass or shot.

### Try the same run with and without a feint

Start in TV view. Sprint diagonally up and right for about 0.6 seconds with Shift+W+D, then release D and keep sprinting straight up. Number 2 can poke the ball away from number 9. Restart, repeat that run and tap Z as you release D. On mobile, drag to the edge of the pad diagonally, turn up and tap **Τρίπλα** with your other thumb. A well-timed transfer gets the ball out of reach, even when shoulders meet. Use replay to see the plant and the defender's recovery. The defender controls the standing tackle automatically in this attacking exercise.

From a fresh start, release a short shot while aiming down to stretch the rear panel. Repeat after a pass to number 11 for an angled finish into the side panel. Watch the pocket settle and check that restart removes it.

### Controls

| Action | Touch or mouse | Windows keyboard |
| --- | --- | --- |
| Move | Drag the lower-left pad | WASD or arrows |
| Sprint | Drag to the edge of the pad | Hold Shift |
| Feint and cut | Steer and tap Τρίπλα | Steer and tap Z |
| Pass | Πάσα, a teammate number in TV view, or a teammate on the map | Space |
| Cross | Σέντρα | X |
| Shoot on release | Tap Σουτ or hold to raise the shot | Tap or hold F |
| Switch TV and first-person camera | Πρώτο πρόσωπο or Τηλεοπτική | C |
| Look around in first person | Drag sideways beyond the controls, including while moving with the other thumb | Q and E |
| Face the centre of goal | Προς το τέρμα | G |
| Replay or return | Επανάληψη or Επιστροφή | Tab |
| Toggle close-up during replay | Camera button | C |
| Cycle day, sunset and floodlights | Φως ημέρας, Ηλιοβασίλεμα or Προβολείς | L |
| Restart | Από αρχή | R |

TV view uses the pitch axes. In first person, movement follows the camera. Aim a shot using the camera or steer up and down in TV view. Pass and cross toward the movement direction. Without a direction the game looks for a forward teammate. A goal, ball out of play, clean catch or defensive interception ends the possession. A parry leaves the ball live. Both teams chase automatically until someone reaches it. Kick controls are unavailable during that brief contest. The height indicator turns orange when a high strike risks clearing the bar.

The replay holds up to eight seconds of play and opens with a close view of the ball. It records positions, headings, strides, feints, shoulder responses, tackles, backswing, keeper movement, loose-ball motion and spin. A successful standing tackle adds 0.8 seconds of follow-through. A secure save adds 1.1 seconds and a goal adds 1.6 seconds. Each preserves the single final result. First-person play briefly follows the ball when nobody has possession. The close camera rises when another player obstructs the line of sight. Watching freezes the live simulation, even during ball flight. Return restores the live state and aim, even after turning or facing goal in a first-person replay. Release held keys and touches after replay, restart, camera switches or returning from the background. The next press starts a new command.

## Developer checks

From the repository root with .NET 10 installed, run the game logic without the editor.

```sh
dotnet run --project native/playerx-simulator/Checks -c Release
```

The check project compiles the very same C# files as the Unity simulation assembly. It exercises movement at different frame rates, directed passes at the instant of reception, first touch, shot height, goalkeeper reaction and contact, pressure, input cancellation and replay. It compares the same escape and interception at 30, 60, 90, 120 and 240 Hz, exercises shielding and edge separation, and checks impacts on the rear, side and roof of the net through replay and reset. It decodes both meshes, checks all four builds, joint weights, shirt numbers, the captured run seam, signed changes of direction, fingertip travel, wrist continuity and thumb timing, and compares live and replayed dives. It checks signed landings, palm positions at contact and recovery, central high catches, the eight hairstyles, pinned kit seams, expression weights, spring bounds and replay after sampling a later frame. A 1,911-shot sweep checks that parries resolve and that either team can win the ball. These cases are deterministic exercises, not a match probability model. The boot tests sample 366 passes and crosses at 240 Hz, including three receivers, three running directions, 20 release ticks and six standing deliveries. They exercise an interrupted charge, an early reception, facial topology, articulated skinning and replayed light direction. Scene import and GPU rendering require Unity.

The receiver test replays the same 366 deliveries with 362 completed first touches and four interceptions. It inspects the detailed boot vertices on both legs at 240 Hz from 250 ms before to 250 ms after each completed transfer, checks the receiving foot at contact and bounds the largest ankle movement between samples. Another 240 Hz sweep follows up to 350 ms after 130 successful deliveries from standing starts and runs of 4, 6, 8, 12, 16, 18 and 20 ticks in three directions. Each arrival has 17 continuations. These cover a shot, passes and crosses to all three teammates, both cuts and eight sprint directions. This gives 102 standing cases and 2,108 after a run. The sweep checks sampled clearance and outgoing contact. On all 390 immediate crosses, the first 150 ms are sampled at 1,200 Hz to catch the ball passing close to a boot between frames. It does not impose a speed bound on the follow-through. Separate tests compare the shared pose for 18 instant releases and sample both sides of the motion handoff for each cut. A separate check measures the plan-view clearance of both sightlines to the ball and receiver across 111 first-touch frames and 31 return-pass frames. On the final approach to the interception, a defender within 1 m must be beyond the target along the viewing ray.

Seven additional cases check both ankle paths at 1,200 subdivisions of each 50 ms tick for the first 250 ms, including both poses at shared tick boundaries. The six passes, crosses and cuts have a 3 mm limit per subdivision. The near reversal has a 7 mm limit. These catch sudden changes in the solver and do not certify natural speed. In Play mode, sprint straight for 20 ticks, pass to 11 and immediately cross back to 9. Inspect the instep before launch and the boot as the rising ball crosses it. Also review a diagonal sprint out of a reception and a pass from 7 to 11. Fast changes of direction can still produce rapid ankle corrections. Check for excessive foot lift and sliding at normal speed and in slow motion.

In TV view, sprint straight for about 0.6 seconds and pull the stick back diagonally without the cut button. Run this in both directions. A slowing carrier who asks for a turn of at least 120° loads the outside leg and looks into the new run. The pose follows the recorded loss of speed. At the weight transfer marker, the outside ankle uses the fore-aft reach of sample 14 from the corresponding match. The solver turns the boot around a point under the sole in pitch coordinates for 25 ms on either side of the marker, subject to leg reach and ball clearance. This leaves steering and possession unchanged. For an exit straight out of first touch, the body can keep turning after the 250 ms control window. The first running stride shortens until it faces the direction of travel.

Six reception exits check the largest change of heading and the displacement of a stud within 1 cm of the surface at 30, 60 and 120 Hz. These are sample intervals, independent of hardware performance. A stud can be near the turf during swing. Review the support foot for sliding in the Game view. Six additional running reversals sample both detailed boots at 240 Hz. They check the central stud against a 2 mm drift and 1 mm height limit through the 50 ms plant, and compare the weight transfer pose with replay. The measurement applies to one point during support. Review the heel and toe before and after the plant for sliding or a snap.

A kick can interrupt the turn even after the first-touch pose has finished. The launch keeps the remaining rotation on the kicker through a quick interception or save. The contact depends on the distance to the ball and whether it has gone behind the hips. Inspect the nearest foot on a late cut and the studs on a rising return cross. The replay records the original touch in the player's release frame. The boot keeps its swing direction as the ball crosses the stance. For a rising cross the first 50 ms determine whether the toe stays behind the ball or the heel passes in front. A trailing outside touch has more time to recover. The checks include 36 fixed delayed kicks and 4,781 additional releases. Two seeded runs cover 683 approaches with an active turn. Each tests a shot and both a pass and a cross to each of the three eligible teammates. Both sets measure yaw at 120 Hz, sample rigid boot vertices and ankle displacement at 1,200 Hz for up to 350 ms including launch, and replay the pose 25 ms after contact. Both sets compare the ankle on each side of a shared tick. For all 816 interceptions without a standing tackle, replay must stop on the exact live pose, including the hips and all fifteen joint rotations. The fixed cases also compare every post-contact interval of 1/30, 1/60 and 1/120 s on that grid. The distance check allows 2 mm inside the 110 mm radius. Displacement limits guard against regression. They cannot establish natural acceleration, continuous collision clearance or device frame rates.

To reproduce the delayed shot in TV view, sprint diagonally with both movement axes positive for 18 ticks, pass to 11, then move along the positive second axis for five ticks (250 ms) after receiving. Shoot or return to 9. Inspect the end of the turn at full speed and in replay.

The player checks use forward kinematics to measure a point under each boot through walking, running, a cut and a standing finish. They repeat the cut from an earlier replay position and sample both sets of rigid boot vertices at 240 Hz on two recorded scenarios. These are geometric samples of specific poses. They do not measure display rate, guarantee continuous triangle contact or replace gameplay checks.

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

Record the commit, device, aspect ratio, input result, frame time, memory, console output and a capture of actual play. Check Greek glyphs, jersey labels, both goals, radar hit targets, transitions between mesh detail levels, glove contact, shoulder separation, tackle timing and ball visibility against moving cords in close replay. No stale pass or movement should fire on resume. Stay in draft until scene import and these checks have evidence.

## Architecture decision

Use a standalone Unity client for the first local exercise. The existing web practice, Java and Swift school apps, current .NET 10 API, PostgreSQL and assessed Football IQ rules keep their existing responsibilities. The development identifier is `cy.lefteria.playerx.practice`. The client has no account flow, analytics integration, student records, score submission, payment path or club session. A result here cannot complete a school assessment.

- `PlayerX.Simulation` has no Unity dependencies. It owns possession, bounded history and the fixed clock.
- `PlayerX.Practice` reads the snapshots, interpolates the scene and maps pointer and keyboard input to commands. The scene uses an original practice ground, skinned characters and a 32-panel ball.
- `PlayerX.Practice.Editor` contains the scene check and development builds. No changes to the main release pipeline are required for local checks.

## Rendering

A single generated 512 × 512 texture supplies grass strokes and larger colour variations. Mipmaps filter it at distance. The pitch shader paints worn markings in metres. The projected silhouette samples the same grass and chalk. Separate contact patches follow both boot soles, the keeper and the airborne ball. The shirt shader uses rest-space seams, woven shading, skin highlights and reflected pitch colour. The fold pattern perturbs the lighting normal on the moving kit. Its contrast and weave fade as the camera moves away. Compare both shoulders and the shirt hem during turns under daylight, low sun and the floodlights. The curved 32-panel ball uses a static mesh with recessed seams. Motion only updates its transform.

Each camera selects its own lighting in live play and replay. Recorded time drives the sun, cloud cover and moving shade across the pitch and players. A low sun extends the projected shadows. The four corner banks use analytic light pools, illuminated panels, halos, rim light and a shared shadow direction. This keeps the stadium in the existing passes and avoids four additional shadow maps. Check shadow alignment, sky and exposure during camera changes. Measure the shader cost on mobile.

The shaded stands, stepped gangways, lights, pavilion glazing and original advertising boards use static mesh layers. The sideline stand nearest the TV camera is hidden in that view to protect the playing area. The active net uses a 42 × 17 rear grid, ten intervals in depth and a local correction around the ball so sampled cords clear the pocket. Each mesh stays within the 16-bit index budget. Device profiling is still required.

## Animation and ball model

Fifteen [SkillCorner match sequences](ThirdParty/MatchMotion.md) supply slow and fast carries, left and right cuts, two braking turns, a standing tackle, preparation for close and lateral saves, three first touches and upper-body cues for the pass, cross and shot. A nearby opponent draws the carrier's near shoulder and arm out to shield the ball. A private kick replaces that action's stock upper-body cues. They use 25 Hz markerless pose estimates from professional matches. The clips are reduced to 243 pose samples on the fictional PlayerX rig. The match layer adapts to recorded speed, phase, challenge foot and observed keeper movement. It leaves scoring, contact timing, possession and steering with the simulation. The [MIT notice](Assets/PlayerX/Resources/SkillCorner-LICENSE.txt) travels with the motion data.

The intended receiver starts slowing the stride during the approach. The observed flight and planned direction of play select a foot once per pass. The player opens towards the passer, makes room for a ball arriving under the hips and turns out with the controlled ball. A direct approach favours the right foot. A high delivery uses the descending-ball reference, mirrored when necessary. Only an actual possession change on a completed pass confirms the first touch. An interception cancels the preparation and a rebound uses its own recovery.

The two PlayerX mesh exports share 14 joints. At load time a fifteenth joint splits motion between the chest and pelvis. The weighted geometry adjusts shoulder width, torso taper, upper arms, thighs and calves around their joint axes. Four builds share cached mesh pairs. Their shoulder spans and mass also drive contact. The eight shirt numbers move with the skin. The detailed body has 12,061 vertices and 20,425 triangles. The distance body retains 3,509 vertices and 5,002 triangles. First-person and close replay cameras select the detailed mesh within 12 metres. The TV camera uses the distance mesh. The C# pose solver blends [recorded walking, jogging, running, left and right sidesteps and three different football kicks](ThirdParty/CMU-Motion.md) with procedural foot placement, reception and steering. Above 3.4 m/s, the jog blends into a separate running take. At 6.7 m/s the run fully drives the stride. The recorded lateral transfers drive the chest, arm counterbalance and free foot during a cut. Holding shoot prepares the kicking leg. Release blends through the contact frame. Two additional soccer takes supply a lower pass and a higher crossing follow-through, with the ankle aligned to the recorded ball at launch. Keeper shoulders and elbows track the catch point procedurally.

Close meshes have shaped jaws, cheekbones, hair, collars, forearms, hands and calves. During mesh creation, long edges in the front rigid skin split at shared midpoints. The 1,359 additional vertices support curved nose, cheek, eyelid, lip and chin contours. The slope of the displacement changes the normals. Eyes follow the same deformation. The distance body and source exports stay unchanged. A single shared 4 × 2 atlas supplies eight original, fictional adult faces. Eye spacing and mouth position are registered on the bind geometry before deformation. Side and neck shading transition to the original skin. Recorded ball direction guides the head and a small iris offset within each eye socket. Jaw, brow and cheek blend shapes respond to effort, challenges, shooting, a goal and securing a save. The shader adds eyelid closure, lip separation and brow shading. The skin shader varies the daylight response across the forehead, nose, cheeks and eyes. A wider red transition into shade, a cool sky and a turf bounce approximate light scattering. In close view a curved corneal reflection follows the gaze under the upper lid. The eye socket shades the iris and the lower lip catches a softer highlight. Blink closure suppresses the eye reflection. The shaded grain and the horizontal cornea axis follow the face registration as the head tilts. Skin relief and corneal highlights fade as the face recedes. Inspect changes of direction for shimmer and the neck for tone continuity.

Close models also shape the shoulder cap, shoulder blades, collarbones, forearm, kneecap, shin and inner and outer thigh. Each outfielder creates 28 finger joints once, with three per finger and two per thumb. The detailed skin uses 43 bones with up to four influences per vertex. Stride, effort and balance set the bend and spread of each digit procedurally. Four small blend shapes adjust the palm and knuckles. The distant body uses only the first 15 bones, skips finger animation and has no blend shapes. The keeper retains a 15-bone rig and the existing glove targets. Inspect wrist seams and switches at the 12 m boundary.

Each close head adds a cached mesh of 352 tapered locks (6,336 vertices and 10,560 triangles). Roots are sampled from the mesh's hair surface, with finer locks near the forehead. Length, curl, sweep, temple taper and pigment vary by player. The hair shares the kit material and follows the head joint. It disappears with the first-person subject and outside close detail. Profile the extra two passes per visible close hairstyle and blend-shape memory on a mobile device.

Two damped masses per player model the chest panel and hem. Five 10 ms substeps per simulation tick respond to acceleration, direction changes, stride, strikes and keeper movement. The travel limits are 12 mm and 34 mm respectively. Five additional blend shapes drive lateral lag, drag and ripples on the shirt, sleeves and shorts. The neckline and waistband are pinned. The number follows the deformed jersey. The replay stores spring state and interpolates weights without advancing the solver. This lightweight approximation omits cloth collisions and individual hair dynamics.

The foot solver uses recorded travel and lean to compensate for the short arc during support. Heel and toe heights use the boot profile. Two rounded offsets limit forward reach in a carry, and the striking foot approaches the inside edge of the ball. These visual constraints do not alter the simulation's ball path, tackle decision, score or replay clock.

The client bundles unchanged copies of the repository's [CC0](ThirdParty/LICENSE-CC0.txt) exports from commit `e279e8b3d03ead6d622afbe723af5eda7cb71a25`. The two JSON files come from `frontend/src/lib/football/` and the hair and skin maps from `frontend/static/football/players/`. The separate `portraits.jpg` atlas was generated for this PlayerX iteration using OpenAI image generation. It is independent of those CC0 exports. The two levels and their textures are packaged under `Assets/PlayerX/Resources/Footballer/` so local practice has no web dependency.

A fixed step drives ground passes, crosses and shots. The ball rolls around the axis perpendicular to its travel. Crosses and shots use a gravity arc with a selected target height for shots. The keeper tracks the ball before the kick, waits four ticks (200 ms) and estimates the intercept from observed flight. On a quick second shot, an observed lateral error over 0.51 m takes priority over the previous dive direction. Reversing still respects the same per-tick movement limit. Each step checks the swept ball against defenders and a bounded body and glove region in front of goal. The earliest contact wins. A secure catch stops play. A glove-edge contact redirects the ball with reduced speed, a gravity arc, damped bounces and rolling drag. Players accelerate to intercept it while the keeper recovers. A defender can block at waist height and an attacker can collect below the knee. The first valid contact wins, with a stable slot order for exact ties. Only the attacking goal is active.

The keeper plants, pushes off and rolls around the pelvis. Upper arms and elbows solve toward two palm targets. On a secure save, the camera and hands use one carried-ball position as the keeper lands, tucks and rises. A high central catch settles upright. During a parry only the release pose and dive direction persist. The free ball continues under the existing rebound rules. The recorded contact and score remain authoritative. Inspect hand overlap and turf clearance at replay speed, especially for oblique shots. These procedural poses approximate contact without a full-body collision solver.

The ball carrier brakes before reversing, shifts weight onto the supporting foot and moves the ball around it with a limited angular sweep. A lateral direction selects the exit. A straight input favours open space. Defenders commit to a bearing and have a recovery interval after missing. A grounded dribble ends on a swept boot contact that can reach the ball around the carrier. Body separation projects overlapping circles apart by inverse mass while preserving tangential travel. This approximates shoulder contact. It does not model limb-by-limb collisions, manual slide tackles or fouls.

After the ball crosses the line, the observed flight determines the first panel struck. The goal mesh responds with a local damped wave, fixed supports and a returning pocket. A bounded visual continuation handles recoil, falling and bouncing without advancing gameplay. The inactive goal stays static. The cords use an analytical response instead of a full cloth solver.

Future integration into the school app needs its own native lifecycle, permissions and device validation. Full matches, multiplayer and school handoff are outside this first PR. Roll back by reverting the isolated simulator changes. No service or data migration is involved.
