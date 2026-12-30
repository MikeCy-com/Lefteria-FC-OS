# PlayerX motion sources

The motion data comes from the [Carnegie Mellon University Graphics Lab Motion Capture Database](https://mocap.cs.cmu.edu/), funded by NSF EIA-0196217. The lab permits use for all purposes. Bruce Hahne produced the MotionBuilder BVH conversion and specifies no additional restrictions in the [conversion notes](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/READMEFIRST.txt). The motion data has its own provenance, separate from the CC0 character meshes.

| Action | BVH source pinned to the conversion mirror | Frames sampled at 120 Hz | Baked targets |
| --- | --- | --- | --- |
| Walk | [16_15](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/016/16_15.bvh) | 133–271 | 20 looping |
| Jog | [16_35](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/016/16_35.bvh) | 49–145 | 24 looping |
| Shot adaptation | [10_03](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/010/10_03.bvh) | 117–177 | 21 at 40 Hz, impact aligned to frame 141 |
| Ground pass adaptation | [10_05](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/010/10_05.bvh) | 281–341 | 21 at 40 Hz, impact aligned to frame 305 |
| Lofted cross adaptation | [11_01](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/011/11_01.bvh) | 386–446 | 21 at 40 Hz, impact aligned to frame 410 |
| Run | [127_07](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/127/127_07.bvh) | 33–112 | 32 looping |
| Run side step left | [127_13](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/127/127_13.bvh) | 39–111 | 25 clamped |
| Run side step right | [127_14](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/127/127_14.bvh) | 48–120 | 25 clamped |
| Pass balance | [10_01](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/010/10_01.bvh) | 576–672 | 33 at 40 Hz, strike proxy at 600 |
| Shot balance | [10_02](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/010/10_02.bvh) | 329–425 | 33 at 40 Hz, strike proxy at 353 |
| Cross balance | [10_06](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/010/10_06.bvh) | 388–484 | 33 at 40 Hz, strike proxy at 412 |

## Retargeting

Frame indices start at zero and include the reference pose at index zero. The project embeds only reduced joint targets in `CapturedMotion.Samples.cs`, `CapturedMotion.Runs.cs` and `CapturedMotion.Hands.cs`. No source files, images, player identities or root trajectories are required at runtime.

- Apply the hierarchy offsets and intrinsic Z, Y, X rotations, project into the horizontal direction of travel and scale the leg length to 0.85 m.
- Obtain torso pitch and roll from the hips-to-neck vector and yaw from the shoulder line. For each side, measure the ankle relative to the hips, floor clearance, toe direction, upper arm orientation relative to the chest and elbow flexion.
- Smooth the channels with a Gaussian of 1.35 source frames, sample evenly over each range, average the endpoints of the cycles and discard the duplicate endpoint. Shift the jog and run by half a cycle to align left foot contact. Round distances to millimetres and angles to degrees.
- Blend the cycles by speed and adapt stride length, cadence, arm clearance and toe lift to the PlayerX skeleton. The added run has a 2.882 m reference stride. It fades in from 3.4 to 6.7 m/s, sharing the contact clock with the jog. Catmull-Rom interpolation matches sample velocities at loop boundaries. Ankle support, toe clearance and ball contact take precedence over the measured swing.
- Use the signed cut direction to select an independent lateral recording. The right recording loads the lead foot later, so its sampling clock advances faster at the start. Map the transfers to the first ten 50 ms ticks, blending over the entry and exit. Only the free foot takes the additional lateral displacement. The arms and chest follow the weight transfer.
- The three primary football recordings are soccer kicks. The lower follow-through of 10_05 and higher follow-through of 11_01 informed the PlayerX pass and cross assignments. These labels and impact frames are retargeting decisions. Anchor the striking foot to the last touch, subtract part of the running travel from its forward reach and allow the recorded swing to resume after impact. A pass or cross can replace a held shot from the existing pose. The outgoing player fades out of the action on an early reception. The keeper uses a separate procedural reach solver.

## Arm and hand channels

The first eight [lab recordings](https://mocap.cs.cmu.edu/faqs.php) use the existing action windows. For both sides, transform the elbow-to-wrist vector into the chest frame and undo the upper arm pitch and spread. Measure the lateral component as an angle without dividing by the bend of a nearly straight elbow. Keep the local X rotation from the BVH Hand joint. Transform the ray from Hand to HandIndex1 into the ForeArm frame and measure its elevation. The latter is a palm direction cue from the converted skeleton. It does not resolve separate finger joints.

Use the same smoothing, sample count, phase and contact clocks as the body. Map local twist from the source arm axis to the signed Y axis of the hanging bind arm. Limit inward movement near the hip and soften large combined turns of the wrist. The lab data is distinct from the broadcast pose estimates and the authored finger controls. Custom Editor takes remain separate and do not inherit the built-in delivery's hand channels.

## Upper body after release

The shot reuses 10_03 frames 153–213, the pass reuses 10_05 frames 317–377 and the cross reuses 11_01 frames 422–482. Each starts 12 source frames after impact and ends 72 frames after impact. The exporter makes 21 samples at 40 Hz per delivery, overlapping the original end by 200 ms. The forearm crosses the chest beyond the useful range of the practice rig. A smooth limit above 46 degrees approaches 62 degrees. The body orientation, elbow, palm and wrist continue past the foot strike, with a fade to the running pose before 600 ms. The simulation owns the feet, contact, possession and ball trajectory. A reception or private delivery disables the overlay.

## Second set of kick recordings

The three balance recordings contribute 99 samples from 200 ms before the strike proxy to 600 ms after it. The converter checks that each selected frame falls within four frames of peak right ankle speed, above 7 m/s and below 145 mm. This estimates contact without a tracked ball. The assignment to pass, shot and cross is a retargeting choice. The torso, upper arm, elbow, forearm and palm follow bounded differences from the existing motion before and after the strike. A private take retains precedence over both stock layers. Feet and gameplay stay on the original contact clock.

## Reproducing the arm channels and body tracks

Keep the original bytes of all eleven linked BVH files in one local directory. From the project root run `python3 Tools/bake_runs.py /path/to/recordings --check` with Python 3.9 or newer, NumPy and SciPy installed. The tool verifies each Git blob ID and sample rate, evaluates the joint hierarchy and compares both generated C# files byte for byte. Omit `--check` to regenerate the run, two cuts, pass and cross body samples plus 189 paired arm targets and the 63 recovery samples and 99 balance samples with their arm targets. The original walk, jog and shot body tables stay in `CapturedMotion.Samples.cs`. Neither Unity nor the player builds require Python or the BVH files.

Timing, lean and stride are adapted for the exercise. Finger articulation, face, keeper and ball interactions use procedural animation. There was no new capture session. The performers’ professional status is unverified.
