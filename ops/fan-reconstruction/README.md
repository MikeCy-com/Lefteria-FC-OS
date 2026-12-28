# Private 3D scan pilot

This worker builds sparse coloured 3D points from three overlapping photographs of the same public exterior. It runs only for a new eligible upload with separate processing consent. See the [operating guide](worker.md) for the private worker role, migration, three activation gates, retention and rollback. See the [mobile map](../../native/footvers/world/README.md) for the supported capture and API contract. Keep intake, reconstruction and precise positioning off during normal operation.

## Taking a useful sequence

Use the same phone, rear lens, zoom and orientation for all three images. From a safe, permitted public position, capture three stationary views on a shallow arc with most details in common. A straight line may recover depth but leaves the map orientation ambiguous. Include details at a few different distances, such as a corner and a supporting column. Rotating in place, three copies of a photo, a single plain wall or a moving foreground provide poor depth information. Keep people, plates, private entrances and residential or school activity out of every frame. Skip the capture if the site cannot be photographed safely.

## What the result means

1. The private worker supplies three sanitized JPEGs using a four-byte big-endian size before each image. Each image is limited to 3 MiB and exactly 3840 × 2160 or 2160 × 3840. All three must share the same orientation.
2. OpenCV finds up to 3,200 SIFT features per view with a 1,600-pixel long edge to bound CPU and memory. Each initial track needs mutual RootSIFT matches across all three pairs. Colour comes from the median of corresponding original UHD samples.
3. The solver rejects planar and duplicate views. It estimates a relative pose from the least planar pair, triangulates and fits the remaining camera with RANSAC and pose refinement. One quarter of the tracks are withheld from this fit and checked separately. It checks parallax of at least 1.5 degrees, depth in front of every camera, distribution across each image and reprojection error of at most two working pixels per view.
4. Only a passing reconstruction qualifies for refinement. A second camera estimate using MAGSAC must pass the same checks, retain at least 90% of the original accepted tracks and reduce median total reprojection error on the common tracks. Otherwise the worker keeps the original estimate.
5. The worker searches for additional corners near accepted tracks. It checks optical flow both ways across all three image pairs, image contrast at the centre, agreement around the three views and positive depth. It triangulates each new point and checks it against all three cameras within one working pixel. A textureless or occluded patch can contribute no extra detail. If tracking finds nothing usable, the verified sparse result remains available.
6. Short Delaunay triangles between verified points guide another search inside textured surfaces. Reject triangles spanning large depth changes, thin slivers, reversals or long gaps in any view. Interpolated inverse depth only seeds the search. Recover a new measured match in all three images and enforce the same geometric, contrast, reprojection and distinct-cell checks as above. The measured depth must also agree with the prior within 4.5%. No triangle or interpolated point is stored.
7. A successful result contains 32 to 4,096 relative `[x,y,z,r,g,b]` samples within the existing database limit. The first camera in the selected pair defines the origin and the distance between that pair is one unit. The fixed focal-length approximation assumes a roughly 60° field of view along the long edge. Different lenses, digital cropping and distortion affect both shape and scale.
8. The solver restores the optical centres to the input order using the camera rotations and translations. These three centres are relative to the model. The isolated decoder and worker receive no device location. After the existing lease and consent checks, the database fits the centres to the three eligible camera locations, if provided.
9. The member sees processing status and point count. Located contributions may also show the private capture cell and whether a placement was found. `insufficient` requests a new capture. `failed` covers terminal worker or eligibility failures. The result shares the original submission's 24-hour lifetime. Withdrawal removes the photos, lease, points, observations, placement and coverage. Prior contributions remain outside this queue.

### Interpreting a private placement

The fit assumes level ground and similar camera heights. The camera triangle must be wide relative to the worst reported accuracy. Its plane normal must agree with the camera's vertical axis and the measured triangle must have the same orientation. The fit minimises the horizontal residual over all three views with a single scale and rotation. It rejects weak baselines, reflections, near-collinearity and disagreement beyond the error bounds.

A registered fragment stores a row-major 3 × 4 transform. Multiply a homogeneous model point by it to get east, north and height in metres relative to the camera plane. Height is not elevation above sea level. The database indexes only district cells containing at least three distinct transformed horizontal points. Fragments can share a cell even when their cameras were in different cells. A cell overlap alone does not establish a common wall or authorise a merge. Uncertain fragments keep their relative coordinates and no surface coverage.

These are private, temporary estimates. A surveyed reference, calibration, outlier review, dense surface reconstruction, rights clearance, redaction and a removable versioned map layer are still needed to replace any part of the public district. Never publish points or source images from this worker.

## Reproduce the checks

Use a fresh Python 3.12 virtual environment on Linux. No personal data, camera, storage account or live service is required for these tests.

```sh
python3 -m venv /tmp/footvers-reconstruction
/tmp/footvers-reconstruction/bin/python -m pip install --only-binary=:all: -r requirements.txt
/tmp/footvers-reconstruction/bin/python -B -m unittest -v test_geometry test_worker
```

The synthetic cameras observe four known depths. The test assigns the expected depth of each added sample by the mark it sees in the first image. It also masks half of the third image and checks the projection into that camera. Other tests reject inconsistent views, exercise malformed input and verify bounded processing and error handling. The [street check](../../native/footvers/world/README.md#check-reconstruction-on-a-modelled-street) compares the result to the renderer's depth buffer. The isolated database checks in [worker.md](worker.md) cover consent, expiry, recovery and withdrawal.

The worker and database contracts are unchanged. To revert this refinement, stop the worker and restore its previous geometry module and matching tests. Keep the existing withdrawal, expiry and purge jobs running. Do not requeue previous submissions.
