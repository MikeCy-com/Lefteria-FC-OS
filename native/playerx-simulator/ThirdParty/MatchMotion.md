# Football motion from professional matches

The practice avatars use six short movement sequences from SkillCorner Open Data. Credit goes to [SkillCorner](https://skillcorner.com) and its [Body Pose project with PySport](https://huggingface.co/datasets/SkillCorner/opendata-bodypose). These are markerless 3D estimates from broadcast footage of the Australian A-League Men in 2024–25. The provider reports a per-joint error estimate. There is no studio capture, glove tracking or ground-truth contact time in these clips.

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

- **Dribble and cuts.** Possession must stay with the same ball carrier for each window. The carry includes a detected ball approximately 7 cm from the projected right toe. Each turn changes the direction of travel by more than 35° with the expected sign. The estimates support a running dribble and two changes of direction. No separate trick or step-over is claimed.
- **Tackle.** The engagement ends in a direct regain. The possession loss in 8_525 and the opposing recovery in 8_526 agree with the tackler and timing. His left toe projects within 19 cm of the ball near the transfer. This supplies a standing challenge with a mirrored right-foot version. The proximity checks are planar sanity checks. PlayerX resolves contact using the simulation's swept boot. There is no sliding tackle.
- **Saves.** Match the opposing goalkeeper using the roster and check the approaching ball. [Sydney FC's account](https://sydneyfc.com/news/red-hot-sky-blues-beat-adelaide-4-1/) confirms the 17th-minute close save and the first attempt of the 38th-minute double save. A shot label alone cannot establish a save. Only the stance and initial drive are retained. The second keeper window has more than 65 cm of hip displacement to the keeper's right. Later joint estimates during the fall are unreliable. The game mirrors the drive, controls the flight and solves both gloves, deflection, landing and recovery.

## Reduction and playback

[The converter](../Tools/bake_match.py) checks five source hashes and the copyright notice, streams selected frames, requires visible skeletons, and rejects a tracking to hip discrepancy over 32 cm. Each included joint must have a reported p90 error of at most 20 cm. The mean of the per-joint estimates across each clip must be below 12 cm. Those thresholds are selection criteria, not measured animation accuracy.

The horizontal hip axis defines left and right. Its perpendicular is forward. Compute trunk angles, shoulder rotation, upper arm and thigh directions in this basis. For outfield legs, measure ankle reach from the hip and lift relative to the lower ankle. Absolute source z is unreliable. Remove the duplicate phase endpoint of the stride and align its left lead to the gait clock. Smooth three adjacent samples with weights ¼, ½, ¼ and round to whole degrees and millimetres. The [89 samples](../Assets/PlayerX/Runtime/MatchMotion.Samples.cs) are compiled into the game, with no external service or importer on the device.

[MatchMotion](../Assets/PlayerX/Runtime/MatchMotion.cs) interpolates these samples at the recorded gait or action phase. A cut blends out of the carry. A defender's challenge follows the simulation reach. The keeper starts after the existing four-tick delay and fades out by contact. Support, ball clearance and palm constraints stay authoritative. F8 records the primary applied source and the weight of the entire match layer before individual joint limits. The weight describes blending, not accuracy.

## Reproduce the samples

Keep all five original files in a folder outside the project. Preserve the archive names, CSV bytes and original line endings.

1. Download [1925299.jsonl.zip](https://huggingface.co/datasets/SkillCorner/opendata-bodypose/resolve/a62e1ec1e3b82952042a7f7fa9dafd77c0e0822a/raw/1925299.jsonl.zip) and [1996435.jsonl.zip](https://huggingface.co/datasets/SkillCorner/opendata-bodypose/resolve/a62e1ec1e3b82952042a7f7fa9dafd77c0e0822a/raw/1996435.jsonl.zip).
2. Download [1925299_dynamic_events.csv](https://raw.githubusercontent.com/SkillCorner/opendata/4340d274572876239c154c90bc507a9b3250a656/data/matches/1925299/1925299_dynamic_events.csv), [1996435_dynamic_events.csv](https://raw.githubusercontent.com/SkillCorner/opendata/4340d274572876239c154c90bc507a9b3250a656/data/matches/1996435/1996435_dynamic_events.csv) and [1996435_match.json](https://raw.githubusercontent.com/SkillCorner/opendata/4340d274572876239c154c90bc507a9b3250a656/data/matches/1996435/1996435_match.json).
3. From the simulator directory, use Python 3.12 and NumPy 2.3.5. Run `python3 Tools/bake_match.py /path/to/inputs --check`. Omit `--check` to regenerate the C# table. Run `dotnet run --project Checks -c Release` to exercise the same movement code used by the game. Follow the [Play Mode review](../README.md#record-the-game-view-in-play-mode) to assess the rendered result.
