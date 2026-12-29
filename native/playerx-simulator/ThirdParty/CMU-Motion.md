# PlayerX motion sources

The motion data comes from the [Carnegie Mellon University Graphics Lab Motion Capture Database](https://mocap.cs.cmu.edu/), funded by NSF EIA-0196217. The lab permits use for all purposes. Bruce Hahne produced the MotionBuilder BVH conversion and specifies no additional restrictions in the [conversion notes](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/READMEFIRST.txt). The motion data has its own provenance, separate from the CC0 character meshes.

| Action | BVH source pinned to the conversion mirror | Frames sampled at 120 Hz | Baked targets |
| --- | --- | --- | --- |
| Walk | [16_15](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/016/16_15.bvh) | 133–271 | 20 looping |
| Jog | [16_35](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/016/16_35.bvh) | 49–145 | 24 looping |
| Soccer kick | [10_03](https://github.com/una-dinosauria/cmu-mocap/blob/09a07f54f3bbb58797325f009282d0b2048a2871/data/010/10_03.bvh) | 117–177 | 21 at 40 Hz, impact aligned to frame 141 |

## Retargeting

Frame indices start at zero and include the reference pose at index zero. The project embeds only reduced joint targets in `CapturedMotion.Samples.cs`. No source files, images, player identities or root trajectories are required at runtime.

- Apply the hierarchy offsets and intrinsic Z, Y, X rotations, project into the horizontal direction of travel and scale the leg length to 0.85 m.
- Obtain torso pitch and roll from the hips-to-neck vector and yaw from the shoulder line. For each side, measure the ankle relative to the hips, floor clearance, toe direction, upper arm orientation relative to the chest and elbow flexion.
- Smooth the channels with a Gaussian of 1.35 source frames, sample evenly over each range, average the endpoints of the cycles and discard the duplicate endpoint. Shift the jog by half a cycle to align left foot contact. Round distances to millimetres and angles to degrees.
- Blend the cycles by speed and adapt stride length, cadence, arm clearance and toe lift to the PlayerX skeleton. Extend the jog for sprint speeds. The kick blends into the moving pose with a shorter swing for passes. The game clock and the user's release determine contact time. The keeper uses a separate procedural reach solver.
