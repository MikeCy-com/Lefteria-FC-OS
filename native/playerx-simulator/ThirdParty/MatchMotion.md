# Football motion from professional matches

The practice avatars use fifteen short movement sequences from SkillCorner Open Data. Credit goes to [SkillCorner](https://skillcorner.com) and its [Body Pose project with PySport](https://huggingface.co/datasets/SkillCorner/opendata-bodypose). These are markerless 3D estimates from broadcast footage of the Australian A-League Men in 2024–25. The provider reports a per-joint error estimate. There is no studio capture, glove tracking or ground-truth contact time in these clips.

## Rights and distribution

The [dataset card](https://huggingface.co/datasets/SkillCorner/opendata-bodypose/blob/a62e1ec1e3b82952042a7f7fa9dafd77c0e0822a/README.md) specifies MIT for Body Pose, matching the [event repository licence](https://github.com/SkillCorner/opendata/blob/4340d274572876239c154c90bc507a9b3250a656/LICENSE). Keep the [complete copyright and permission notice](../Assets/PlayerX/Resources/SkillCorner-LICENSE.txt) with the derived samples and any distribution. The notice ships as a Unity resource, is checked in development builds and accompanies the review archives.

PlayerX uses only reduced relative joint motion on its own fictional athletes. The runtime has no source video, audio, names, team identifiers, facial landmarks, identifiable likenesses, raw skeletons or match trajectories. The MIT grant covers the released data. No rights to match broadcasts, club marks, athlete identities or endorsements are assumed.

## Selection

Match 1925299 was Brisbane Roar v Perth Glory on 21 December 2024. Match 1996435 was Sydney FC v Adelaide United on 1 February 2025. All ranges are inclusive game-wide frame indices at 25 Hz. Event identifiers refer to [SkillCorner dynamic events](https://github.com/SkillCorner/opendata/tree/4340d274572876239c154c90bc507a9b3250a656/data/matches). Multiply 10 Hz event frames by 2.5 and check the period before comparing positions.

| Movement | Match | Event | Frames | Samples | Highest joint p90 (cm) |
| --- | --- | --- | --- | ---: | ---: |
| On-ball stride | 1925299 | 8_313 | 43196–43210 | 14 | 16.62 |
| Left cut | 1925299 | 8_72 | 9479–9495 | 17 | 15.93 |
| Right cut | 1925299 | 8_767 | 106016–106032 | 17 | 19.57 |
| Standing recovery | 1925299 | 9_440 | 74637–74651 | 15 | 17.09 |
| Close save preparation | 1996435 | 8_257 | 25150–25162 | 13 | 19.98 |
| Lateral push-off | 1996435 | 8_461 | 56242–56254 | 13 | 19.71 |
| Slow on-ball control | 1925299 | 8_326 | 44418–44439 | 21 | 14.55 |
| Pass, upper body | 1925299 | 8_390 | 56953–56964 | 12 | 10.32 |
| Lofted pass, upper body | 1996435 | 8_207 | 21158–21169 | 12 | 15.04 |
| Shot, upper body | 1996435 | 8_914 | 126901–126912 | 12 | 14.20 |
| Low reception, left | 1996435 | 8_305 | 31398–31410 | 13 | 14.75 |
| Low reception, right | 1996435 | 8_648 | 87401–87413 | 13 | 15.99 |
| Descending reception | 1925299 | 8_88 | 11313–11325 | 13 | 17.38 |
| Braking turn, left | 1996435 | 8_245 | 24105–24133 | 29 | 18.13 |
| Braking turn, right | 1925299 | 8_957 | 139566–139594 | 29 | 17.89 |

- **Dribble and cuts.** Possession must stay with the same ball carrier for each window. The carry includes a detected ball approximately 7 cm from the projected right toe. Each turn changes the direction of travel by more than 35° with the expected sign. The estimates support a running dribble and two changes of direction. No separate trick or step-over is claimed.
- **Braking turns.** Each window covers 1.12 s of one possession with the ball detected throughout. Measure horizontal travel over sample pairs 0–6, 11–17 and 22–28. The signed angle between the first and last displacements is +130.3° on the left and −145.5° on the right. Average speeds over those three intervals are 2.03 → 0.93 → 1.54 m/s and 1.89 → 0.61 → 1.76 m/s. Require the middle speed to fall below 65% of each outer speed. The maximum projected ball distances from the tracked player are 1.80 m and 1.02 m. Use these as whole-body cues. The simulation aligns sample 14 to an estimated transfer of weight from the carrier’s deceleration. The outside leg uses the estimated forward reach of the ankle at sample 14, −130 mm on the right foot in the left turn and −180 mm on the left foot in the right turn. The solver chooses lateral spacing, anchors one stud for 50 ms around that marker and keeps the ball procedural. The anchor represents an animation choice. The broadcast data does not establish a measured stud position.
- **Tackle.** The engagement ends in a direct regain. The possession loss in 8_525 and the opposing recovery in 8_526 agree with the tackler and timing. His left toe projects within 19 cm of the ball near the transfer. This supplies a standing challenge with a mirrored right-foot version. The proximity checks are planar sanity checks. PlayerX resolves contact using the simulation's swept boot. There is no sliding tackle.
- **Saves.** Match the opposing goalkeeper using the roster and check the approaching ball. [Sydney FC's account](https://sydneyfc.com/news/red-hot-sky-blues-beat-adelaide-4-1/) confirms the 17th-minute close save and the first attempt of the 38th-minute double save. A shot label alone cannot establish a save. Only the stance and initial drive are retained. The second keeper window has more than 65 cm of hip displacement to the keeper's right. Later joint estimates during the fall are unreliable. The game mirrors the drive, controls the flight and solves both gloves, deflection, landing and recovery.
- **Walking with the ball.** The short carry covers roughly 1.58 m/s. Its left ankle lead is aligned to the same phase as the running carry. The game blends between both cycles with speed and continues to use the original walk and run off the ball.
- **Passing and shooting.** Both passes are tagged successful. The high pass supplies an upper-body reference for the cross. The feed labels it a lofted pass, so a specific crossing technique cannot be inferred. The three release windows place a detected ball within 15 cm of the projected right toe at index 5. The gap exceeds 40 cm three samples later. This is an estimated alignment. At 25 Hz the samples span 200 ms before and 240 ms after that marker. Only the trunk and upper arms contribute, with the original calibrated CMU legs. A private action overrides the match cue for that action.
- **First touch.** Pair the three receipts above with successful deliveries 8_304, 8_647 and 8_87 respectively. Both feeds must agree on team, sender's target, receiver, period and arrival window. The ball must be detected throughout, travel less in the 160 ms after the marker than in the preceding 160 ms, and remain with the receiver for the final seven samples. The centre frames are 31404, 87407 and 11319. Their projected toe gaps are approximately 6.5 cm, 6.8 cm and 24.2 cm. The third window shows a descent from about 74 cm to 17 cm. The larger gap makes the exact contact less certain. Use the descending stance as a cue and let the simulation determine the actual contact.

The samples run from −240 to +240 ms around index six. The receiver uses the measured trunk, arms and free-leg lift with a procedural plant and a constrained toe. The game freezes the foot choice during preparation. It records that choice in the replay and marks control only when the simulation awards possession. F8 holds the camera on the receiver through the handoff. Its three review windows cover ±300 ms each. The report flags preparation and reflection separately. An immediate cut blends the two pose targets continuously. The label follows the larger contribution and the weight describes their combined influence. The right-foot high reception reflects the original left-foot reference.

## Visual review notes

The public YouTube player exposed stills in its timeline and precise seeking strip. Normal playback stalled. The observations below concern posture and framing only. The video clocks refer to the edits, independently of the event IDs and match clocks above. PlayerX contains no downloaded footage, extracted video poses or likenesses. Timing comes from the licensed movement data and the simulation.

| Official video and preview time | Visible reference and application |
| --- | --- |
| [Sydney FC v Adelaide United](https://www.youtube.com/watch?v=Yuh93KD__uQ&t=53s), 0:53 and 2:22 | The near shoulder separates the defender from the ball. The keeper has a wide base with both gloves low. Test shielding from either side and preserve a separate frontal view of the keeper. The later strip shows several players crowded around the goal. |
| [Brisbane Roar v Perth Glory](https://www.youtube.com/watch?v=CrtL6y2PSNI&t=99s), 0:43 and 1:39 | Wide penalty-area coverage and a closer contested raised boot. Keep leg clearance and possession authoritative when the upper body changes. |
| [Manchester City technique session](https://www.youtube.com/watch?v=YxKV6Y7tcBA&t=161s), 2:41 and 3:11 | Ball beside the leading boot in an approach, then a different wide view of the penalty area. Inspect arm balance and ball visibility in both camera scales. |
| [FC Barcelona training](https://www.youtube.com/watch?v=jzceJPtlDb8&t=74s), 1:14 | Forward inclination with the ball raised by the lower leg. Check head, chest and lower limb separately. |
| [Liverpool FC training](https://www.youtube.com/watch?v=v36snA3Dsg8&t=160s), 2:40 and 5:07 | Rear and side goal views. The net obscures the exact hands. Use the fixed front view in F8 to inspect the gloves. |
| [Manchester City match compilation](https://www.youtube.com/watch?v=dh4YbV8vVSM&t=4136s), 21:25 and 1:08:56 | Compare the upright rear walking silhouette with the lower stance near the box. In the latter preview the ball carrier leans over the ball with one arm back and the other bent forward. Check for independent elbows and no waistband split from behind. |

A supplementary [BR Futsal slow-motion demonstration](https://www.youtube.com/watch?v=sj8uzGCAJU4&t=358s) shows the forward heel, the flat support and the raised trailing heel around 5:58–6:03 and 6:34 in the preview strip. Use this only to check separation of the upper and outsole through changing pitch. Indoor shoes do not establish outdoor stud dimensions.

In the [Manchester City resistance drill](https://www.youtube.com/watch?v=7GB63G_PDVM&t=105s), timeline previews around 1:45 and 1:47 show a forward lean, lifted rear heel and a bent lead arm with the opposite arm back. Use the paired arm positions to check silhouette and counterbalance. The resistance belt changes the posture. Playback stayed at the opening frame, so these stills supply no contact times, angles or sprint speeds.

For the compiled samples, take the median of the absolute sum of left and right signed arm spreads in each window. The left and right braking windows give 8° and 6°, the low pass 8.5° and the lofted pass 35.5°. These describe individual sequences. PlayerX uses the signed difference in outward reach per sample and the recorded braking phase to vary shoulder rotation, elbow flexion and wrist angle. Finger opening follows the same phase. The broadcast-based responses are authored. The [CMU arm channels](CMU-Motion.md#arm-and-hand-channels) supply separate forearm and wrist motion. Individual fingers are procedural.

## Reduction and playback

[The converter](../Tools/bake_match.py) checks five source hashes and the copyright notice, streams selected frames, requires visible skeletons, and rejects a tracking to hip discrepancy over 32 cm. Each required joint must have a reported p90 error of at most 20 cm. The mean of the per-joint estimates across each clip must be below 12 cm. Those thresholds are selection criteria, not measured animation accuracy.

The horizontal hip axis defines left and right. Its perpendicular is forward. Compute trunk angles, shoulder rotation, upper arm and thigh directions in this basis. For outfield legs, measure ankle reach from the hip and lift relative to the lower ankle. Absolute source z is unreliable. Omit the final phase endpoint of each stride and align its left lead to the gait clock. Smooth three adjacent samples with weights ¼, ½, ¼ and round to whole degrees and millimetres. The [243 samples](../Assets/PlayerX/Runtime/MatchMotion.Samples.cs) are compiled into the game, with no external service or importer on the device.

[MatchMotion](../Assets/PlayerX/Runtime/MatchMotion.cs) interpolates these samples at the recorded gait or action phase. A cut blends out of the carry. A defender's challenge follows the simulation reach. The keeper starts after the existing four-tick delay and fades out by contact. Support, ball clearance and palm constraints stay authoritative. F8 records the primary applied movement and its blend weight before joint-specific adjustments. It is not an accuracy metric.

The optional wrist channel estimates elbow flexion from the shoulder, elbow and wrist. Forearm lengths outside 15–45 cm or missing wrist positions give zero weight. For valid wrist estimates the weight falls linearly from one at 12 cm p90 to zero at 20 cm. The exporter filters the weighted angle and the weight separately. The player interpolates the pair and uses a bounded residual to adapt the optical or procedural elbow. Invalid wrists leave the existing arm motion intact. The keeper retains the hand targets for the save.

## Reproduce the samples

Keep all five original files in a folder outside the project. Preserve the archive names, CSV bytes and original line endings.

1. Download [1925299.jsonl.zip](https://huggingface.co/datasets/SkillCorner/opendata-bodypose/resolve/a62e1ec1e3b82952042a7f7fa9dafd77c0e0822a/raw/1925299.jsonl.zip) and [1996435.jsonl.zip](https://huggingface.co/datasets/SkillCorner/opendata-bodypose/resolve/a62e1ec1e3b82952042a7f7fa9dafd77c0e0822a/raw/1996435.jsonl.zip).
2. Download [1925299_dynamic_events.csv](https://raw.githubusercontent.com/SkillCorner/opendata/4340d274572876239c154c90bc507a9b3250a656/data/matches/1925299/1925299_dynamic_events.csv), [1996435_dynamic_events.csv](https://raw.githubusercontent.com/SkillCorner/opendata/4340d274572876239c154c90bc507a9b3250a656/data/matches/1996435/1996435_dynamic_events.csv) and [1996435_match.json](https://raw.githubusercontent.com/SkillCorner/opendata/4340d274572876239c154c90bc507a9b3250a656/data/matches/1996435/1996435_match.json).
3. From the simulator directory, use Python 3.12 and NumPy 2.3.5. Run `python3 Tools/bake_match.py /path/to/inputs --check`. Omit `--check` to regenerate the C# table. Run `dotnet run --project Checks -c Release` to exercise the same movement code used by the game. Follow the [Play Mode review](../README.md#record-the-game-view-in-play-mode) to assess the rendered result.
