# PlayerX football motion session

The shipped kicks use the [CMU lab recordings](ThirdParty/CMU-Motion.md). Their performers' professional status is unverified. The Editor can evaluate separate private takes for a pass, a cross and a shot. The recordings never replace the packaged assets.

## Proposed first session

Use an adult professional footballer with permission for the planned capture, retargeting and review. Confirm the permitted audience, retention and any game distribution rights before recording. Keep permissions, performer details, raw data and reference video outside the repository. Use a random take code in the technical log.

Plan three clean repetitions per foot for each action. This gives 18 takes with a still ball, plus one neutral calibration pose. Save misses separately. Retain the same pitch reference, ball size, footwear, run-up marks and target for repetitions.

| Action | Direction to the player | Compare across takes |
| --- | --- | --- |
| Ground pass | Approach from two steps and pass with the inside of the foot to a target 10 m away. | Support ankle, opening hip, low follow-through |
| Cross | Approach at an angle and lift a stationary ball towards a far target. | Approach angle, supporting knee, ankle height after contact |
| Shot | Take a short run-up and drive through the ball with the instep. | Backswing, plant, hip rotation, trunk recovery |

- For this first import choose a Y-up skeleton solved at a constant 120 Hz or 240 Hz. Keep the pelvis, both feet, toes, shoulders, elbows and wrists visible to the capture system. Record a neutral calibration pose before each setup change.
- Use synchronized side and front-oblique reference cameras that see the full body, boots, ball and ground. Record a common visual sync event and the camera-to-skeleton time offset. Track the ball separately for review. The game retains its own ball physics.
- Mark the **first visible boot–ball contact** on the reference video. Convert that timestamp to the nearest skeleton frame relative to the exported BVH start. Frame zero is the first exported motion row. Recalculate after any trim. Flag an ambiguous contact for review instead of selecting the peak leg speed.
- Keep at least 0.2 s before and 0.3 s after contact, preferably 1 s on each side. Check foot identity, floor alignment, gaps, spikes and swaps. Review the support ankle for sliding and the toe for ground penetration.
- Suggested log columns are `take_code,action,foot,hz,start_seconds,contact_seconds,contact_frame,review_status,notes`. Keep the video and the log locally with the recording.

## Test one take

1. Capture the built-in baseline using [the Play Mode check](README.md#record-the-game-view-in-play-mode). Exit Play Mode. Keep the baseline ZIP.
2. Use **PlayerX → Football motion**. Choose the action. Enter the zero-based contact frame and select left-footed if applicable. Confirm you have permission and choose the BVH outside the Unity project. Failed validation leaves the previous selection in place.
3. Confirm the private take code, source rate and foot in the window. Repeat for other actions if needed. Press Play, focus the Game view and press **F8**. Extract the new ZIP separately. Check the source below the frame and compare at the same offset from **Επαφή** with the baseline.
4. Inspect the movement from behind and from the side in the reference videos. In the review, look for a planted support foot, a continuous backswing, a plausible strike and no knee snap or abrupt shoulder twist. Repeat with real controls. Use **Clear** in Edit mode to revert a single action. Quitting the Editor discards all reduced takes.

## Import contract

- One UTF-8 BVH, up to 16 MiB, 4800 frames, 200 joints and 40 hierarchy levels. One frame per line. Constant 60–240 Hz. Use a single `Hips` root, XYZ position channels, then three distinct intrinsic Euler rotation channels per joint in the declared order. Only the root translates. An optional namespace ending in a colon is stripped.
- Required joints are `Hips`, `Neck` and both `Left` and `Right` versions of `Arm`, `ForeArm`, `Hand`, `UpLeg`, `Leg`, `Foot` and `ToeBase`. Export Y up. Extra spine, shoulder and twist joints are allowed. Use unique names.
- The importer evaluates the hierarchy and scales the average thigh plus shin to 0.85 m. It checks for a low boot and a comparatively stationary support foot near contact. Before reducing the take, it compares every native support-ankle position within 50 ms either side of contact to the first position in that interval. Both that excursion and the displacement between the resampled endpoints must stay below 16 cm and 45% of the striking foot’s horizontal travel. These are PlayerX import limits. A slip can be visible even when the take passes. The measured swing supplies the horizontal direction. Left-footed takes are reflected and side-swapped to the existing right-footed solver. This does not add left-foot gameplay.
- A session holds 21 reduced samples per selected action from −200 to +300 ms around contact, at 40 Hz. Each sample has chest, hip, ankle, toe and arm targets. Joint deltas are limited against the calibrated skeleton. Pelvis height and leg targets preserve the existing contact track for 50 ms either side of impact. A clip cannot move the ball, change possession or extend the animation beyond the game's release window.
- Only reduced poses and take metadata enter Unity SessionState. No raw skeleton, path, video, performer name or permission document is embedded in the review. Private clips do not enter Edit-mode camera checks or player builds. The visible movement is still derived from the take.
- Keep separate capture plans for dribbles, changes of direction, tackles and goalkeeper dives. This importer currently accepts planted low-ball deliveries only.

## Reproduce the import checks

From the Unity project folder, run the following with the three original CMU BVHs from the attribution file in one local directory.

```sh
dotnet run --project Checks -c Release -- --bvh-check /path/to/recordings
```

The check uses right-footed contact frames 305 for `10_05.bvh`, 410 for `11_01.bvh` and 141 for `10_03.bvh`. These are the project's existing adaptation markers. The normal .NET suite also covers a synthetic test skeleton, malformed input, mirroring, calibrated contact and replay timing without external files.
