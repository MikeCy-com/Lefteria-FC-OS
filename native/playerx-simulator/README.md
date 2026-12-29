# PlayerX Football Simulator

One local 4v3 attacking possession for Windows x64, Android ARM64 and iOS. Start at number 9 on a 32 × 21 metre pitch. Find a teammate, beat the press and finish at the right goal. The formation and 50 ms simulation step follow PlayerX free play in [#1057](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1057).

## Play in the editor

1. Open this directory as a project in Unity 6.3 LTS `6000.3.31f1`. Allow Package Manager to resolve the pinned Input System and built-in modules.
2. Open `Assets/PlayerX/Scenes/Practice.unity`. Use **PlayerX → Validate practice** to check the scene, shader and first pass.
3. Enter Play mode in a landscape Game view. The practice component builds the pitch, articulated players, ball, camera and overlay at runtime.
4. Tap number 11 on the map in the lower right. After the reception, shoot. Watch the goal at half speed, then restart with number 9.

| Action | Touch or mouse | Windows keyboard |
| --- | --- | --- |
| Move | Drag the lower-left pad | WASD or arrows |
| Sprint | Drag to the edge of the pad | Hold Shift |
| Pass | Πάσα, a teammate number in TV view, or a teammate on the map | Space |
| Cross | Σέντρα | X |
| Shoot | Σουτ | F |
| Switch TV and first-person camera | Πρώτο πρόσωπο or Τηλεοπτική | C |
| Look around in first person | Drag sideways beyond the controls, including while moving with the other thumb | Q and E |
| Face the centre of goal | Προς το τέρμα | G |
| Replay or return | Επανάληψη or Επιστροφή | Tab |
| Restart | Από αρχή | R |

TV view uses the pitch axes. In first person, movement follows the camera. Aim a shot using the camera or steer up and down in TV view. Pass and cross toward the movement direction. Without a direction the game looks for a forward teammate. A goal, wide shot or interception ends the possession.

The replay holds up to eight seconds in memory. Watching freezes the live simulation, even during ball flight. Return resumes the same state. Release held keys and touches after replay, restart, camera switches or returning from the background. The next press starts a new command.

## Developer checks

From the repository root with .NET 10 installed, run the game logic without the editor.

```sh
dotnet run --project native/playerx-simulator/Checks -c Release
```

The check project compiles the very same C# files as the Unity simulation assembly. It exercises movement at different frame rates, shot geometry, receivers, pressure, input cancellation, replay wraparound and resuming a cross. It does not import scenes or run the graphics driver.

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

Record the commit, device, aspect ratio, input result, frame time, memory, console output and a capture of actual play. Check Greek glyphs, jersey labels, both goals and radar hit targets. No stale pass or movement should fire on resume. Stay in draft until scene import and these checks have evidence.

## Architecture decision

Use a standalone Unity client for the first local exercise. The existing web practice, Java and Swift school apps, current .NET 10 API, PostgreSQL and assessed Football IQ rules keep their existing responsibilities. The development identifier is `cy.lefteria.playerx.practice`. The client has no account flow, analytics integration, student records, score submission, payment path or club session. A result here cannot complete a school assessment.

- `PlayerX.Simulation` has no Unity dependencies. It owns possession, bounded history and the fixed clock.
- `PlayerX.Practice` reads the snapshots, interpolates the scene and maps pointer and keyboard input to commands. The scene uses an original procedural practice ground and simplified articulated player models.
- `PlayerX.Practice.Editor` contains the scene check and development builds. No changes to the main release pipeline are required for local checks.

Future integration into the school app needs its own native lifecycle, permissions and device validation. The current slice covers one local possession. Full matches, goalkeeper logic, production character art, multiplayer and school handoff are outside this first PR. Roll back by reverting the isolated simulator changes. No service or data migration is involved.
