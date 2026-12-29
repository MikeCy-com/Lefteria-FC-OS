# FootVers World · Τσίρειο, Λεμεσός

The signed-in 3D map opens at Tsirion Stadium. Android uses OpenGL ES and iOS uses
SceneKit. Both load the same bundled district. Map browsing never needs device
location or a third-party tile request. The account and its overlays still need
the authorized FootVers API. There is no new web route or OS admin surface.

## Pilot boundaries

| Area | Behavior |
| --- | --- |
| 3D city | Explore the 1.4 × 1.4 km district by panning, rotating, changing pitch or zooming. Select **Θέα από το γήπεδο** for the low touchline camera. Reset to the stadium or switch to 2D. Keep the complete list available for places beyond the district. |
| Friends | Choose one eligible mutual friend. Both must opt in and send a current position for the private pair view. Focus on yourself, your friend or both. Distinct markers stay legible at close range. The view shows an approximate straight-line distance, sample age and remaining share time. Stop, block, background, stale signals and permission loss end or hide the view. When the district or screen cannot fit both positions, use the relative view. No location trail, advertising layer or public presence directory. |
| Venues | A current sponsored listing anchors the venue. When an eligible ad for that page is delivered, the pin becomes a tappable sign marked ΔΙΑΦΗΜΙΣΗ. Preview the offer, cycle through eligible signs, focus on one or close. Explicitly open the details to reach the venue page and its available Reels. A standalone ad cannot create a pin. |
| Reels | Play a current approved business post on demand. Check its revision and media eligibility before presenting it. Expired and withdrawn content fails closed. The existing feed and publication review remain authoritative. |
| Live 3D | Open **Ζωντανή σάρωση 3D**. Watch measured points and supported surface patches form in the video view. Rotate the model while the map tracks the current camera cell. Stop to clear everything. |
| Contributions | Use the rear camera for three overlapping photos with a separate precise-location opt-in, or choose three gallery photos without location. Inspect the crops and confirm submission. Only the contributor sees the private status and can withdraw. |

The pilot uses [existing page, funding and impression rules](../../../docs/implementation/footvers-business.md).
The camera-facing signs stay at public business coordinates. Their layout avoids
overlapping tap areas. The list still includes hidden venues. Selecting a board
checks that the listing, campaign, page revisions and delivery still correspond.
The preview requires the current delivery and expires with its source. Loading, moving, stepping and tapping the board add no new billing events. Only the existing
eligible ad card can meter an impression under the existing rules. A paused or
unfunded campaign loses its creative when the refreshed delivery excludes it.
No campaign text is stored in the mesh. The stadium end screens display only
the static FootVers identity. The pitch-side ribbon is also static. Neither carries a paid campaign or generates an advertising event. Physical surfaces and
full-motion advertisements on a building need surveyed placement, permission,
visibility tests and creative review. The map never sends friend coordinates to
audience selection, pricing or the venue directory.

## District data and visual fidelity

The [map data and attribution](LICENSE.md) are separate from the application.
[Provenance](provenance.json) records the source snapshot, SHA-256 values and counts.
The origin is 34.7013° N, 33.023° E. Distances use a local approximation in metres,
with 110940 per latitude degree and 91620 per longitude degree. Avoid navigation or
survey use. The district contains 634 street and path segments, 607 building parts
and 17 pitches. Five parts use recorded floor counts. The remaining 602 have
estimated heights. The 4,096 × 4,096 sRGB atlas adds surface detail
and baked lighting to the streets, façades, seats, track, playing surface and
canopies. The model includes 10,980 seat backs, 18 recessed passages, 36 aisle rails,
64 supported perimeter panels, two curved dugouts,
four light towers, open goal nets, corner flags, staggered track markings and
two jump pits. The district adds 250 shaded entrances, 570 balconies, 102 water
tanks, 190 solar arrays, 134 palms, 3,930 foliage clusters, 412 cars and road wear.
The builder reads transport and crossing nodes from the same public extract.
It illustrates 28 shelters, 24 crossings and ten signal poles. These provide
visual context only. Traffic conditions and service schedules are unavailable.

The build projects a single sun direction through the stadium and street geometry
onto the ground, track and pitch in their respective texture frames. Practice
fields use separate turf so shadows from Tsirion only fall on Tsirion.
An offline height buffer tests the light at building, canopy and terrace vertices
from the same sun direction and four sky directions. The baked shading adds no
dynamic shadow passes. The two renderers fade distant geometry towards the
horizon. The optional 2,048 × 1,024 equirectangular sky follows camera rotation.
Android fills the uncovered background at the far plane. SceneKit uses the
panorama as the scene background. Both keep a solid haze fallback. The sky and
lighting are illustrative and fixed throughout the day.

These counts describe the illustration. They do not establish the stadium's
capacity or an inventory of actual buildings and fixtures. The model contains
no photographic façades, private traces or identities.

The little-endian FVW1 header consists of the four-byte magic, unsigned 32-bit
vertex count and five 64-bit floats for latitude, longitude, north scale, east
scale and half extent. Every three consecutive vertices form one triangle.
A vertex contains three 32-bit floats for east, north and elevation, then four
unsigned bytes of sRGB and opacity. Readers reject invalid counts, dimensions,
coordinates and truncation. The current mesh contains 198,336 triangles
(595,008 of the 600,000 supported vertices).

The matching FVU1 sidecar begins with four ASCII magic bytes and the same
little-endian unsigned vertex count. Each vertex has two little-endian uint16
values. Divide by 65,535 for normalized U and V, starting at the JPEG's top
left. Load the complete matched set from the app bundle. Both renderers use
mipmaps. Devices unable to load the atlas can still draw the vertex colours.
Keep the four file hashes and counts together when updating the package.
For recovery, restore the generator, mesh, UVs, atlas, panorama and provenance from
the same earlier revision, then verify both native readers.

### Rebuild and inspect

Use Python 3.12 and the [Cyprus extract](https://download.geofabrik.de/europe/cyprus.html).
Run these commands from this directory. The rotating latest extract changes over
time. Match the input hash in the provenance file to reproduce the pinned snapshot.
Review geometry and counts for a new snapshot before accepting it.

```sh
python3 -m pip install -r tools/requirements.txt
python3 tools/check_daylight.py
python3 tools/city.py /path/to/cyprus.osm.pbf
python3 tools/inspect_scene.py
```

The optional offscreen inspection requires EGL, ModernGL, FFmpeg with drawtext
and DejaVu Sans. It renders the actual triangles with four-sample antialiasing
directly to 3840 × 2160. It is a geometry check. Measure actual resolution, memory,
frame time and heat on supported phones separately.

```sh
python3 -m pip install moderngl==5.13.0
python3 tools/inspect_scene.py --png /tmp/FootVers-Tsirion-4K.png
python3 tools/inspect_scene.py --view terrace --width 1024 --png /tmp/Tsirion-terrace.png
python3 tools/inspect_scene.py --view street --png /tmp/FootVers-Streets-4K.png
python3 tools/inspect_scene.py --view grandstand --png /tmp/FootVers-Grandstand-4K.png
python3 tools/inspect_scene.py --view avenue --png /tmp/FootVers-Avenue-4K.png
python3 tools/inspect_scene.py --view sideline --png /tmp/FootVers-Sideline-4K.png
python3 tools/inspect_scene.py --view boulevard --png /tmp/FootVers-Boulevard-4K.png
python3 tools/inspect_scene.py --view touchline --png /tmp/FootVers-Touchline-4K.png
python3 tools/inspect_scene.py --view turnstile --png /tmp/FootVers-Tsirion-East-4K.png
python3 tools/inspect_scene.py --view crossing --png /tmp/FootVers-Limassol-Crossing-4K.png
```

### Check reconstruction on a modelled street

Use the [worker environment](../../../ops/fan-reconstruction/README.md) with the
EGL renderer above. This optional check renders three different lateral views
of the same modelled street at 3840 × 2160, compresses them as JPEGs and runs
the private geometry program with a 4,096-point budget. It keeps images and points in memory and prints
only aggregate metrics. The test compares reconstructed depth with the visible
surface at each projected point. It chooses one of the three known camera
baselines for the whole result. It rejects fewer than 1,000 points, median
relative depth error above 5%, or fewer than 90% of points within 10% of the
visible surface depth. These checks apply only to this synthetic camera path.
On-site accuracy requires permitted photographs and measured references.

```sh
python3 tools/check_reconstruction.py --worker-python /tmp/footvers-reconstruction/bin/python
```

## Live 3D video

In the Tsirion scan screen choose **Ζωντανή σάρωση 3D**, grant camera and precise
foreground location access, review the consent and tap **Έναρξη βίντεο 3D**.
The app rechecks the signed-in adult's existing `GET /scans` eligibility. The
site, submission, reconstruction and precise-location gates must all be open.
The first fresh in-district location starts the rear camera automatically.
Stay in a safe public place and move the phone slightly sideways while keeping
a textured, stationary subject in view. Avoid people, plates and private spaces.

The live camera shows the current 3D measurements. Drag the second view to
inspect them from another angle. A valid fix has horizontal uncertainty above
zero and at most 10 m, with its uncertainty radius inside the district. Each
integrated exposure needs a preceding or simultaneous fix no older than three
seconds. The current cell is 50 m square. It locates the phone only. Moving
the phone updates the cell and measured geometry independently. An accurate
horizontal fix alone cannot determine a wall's true orientation or position.

Both clients sample the most recent frame up to ten times per second while
the video preview runs independently. They merge points in five-centimetre
voxels. Depth-capable devices can also join neighboring reliable depth samples
from the same frame into small surface patches, skipping gaps and large depth
steps. Dim lighting or plain surfaces may give few reliable points.

- Android requires a supported rear camera with a REALTIME sensor clock and
  installed Google Play Services for AR. The optional ARCore library is pinned
  in Gradle. Check the [ARCore privacy notice](https://developers.google.com/ar/develop/privacy-requirements)
  and the in-app Google policy link before distribution. The renderer colors
  measurements from the current camera image when available and uses gold
  otherwise. It caps the anchored cloud at 16,384 points and the orbit view
  at 2,400. It ignores repeated raw depth and feature timestamps.
- iOS requires ARKit world tracking. The camera overlay follows the same
  tracking session as the 4,096-point orbit model. Devices exposing scene
  depth can use confidence-filtered depth in addition to visual features.
- The video stream follows the device's AR configuration. The 4K requirement
  applies to the separate photo contribution. Unsupported devices keep that
  route and the gallery route where eligible. Neither starts automatically.

**Διακοπή και εκκαθάριση** ends the scan. Losing permission, location, tracking
after acquisition, the foreground or the time-limited access grant also ends
it. A camera watchdog and a three-minute session cap apply even if the user
does nothing. FootVers keeps no recording, audio, gallery copy or location
trail. The live scan never submits frames, positions or geometry. It cannot
change a friend's map, a public building or a stored contribution. See
[the design decision](../../../docs/architecture/architecture-decisions/0009-footvers-live-scanning.md).

### Device acceptance before activation

1. Use authorized adult test accounts and a controlled, empty scene in the
   pilot. Check denial, approximate-only permission, outside location, expired
   grants, unsupported hardware and unavailable AR services. Check that the
   camera stays closed until a valid fix arrives.
2. On supported phones with and without depth, observe parallax, cell changes
   and the orbit view before any shutter or confirmation. Test orientation,
   accessible controls, occlusion edges, low light, slow frames and heat.
   Compare surfaces against measured stationary objects. Record accuracy,
   frame pacing and memory without retaining images or locations.
3. Interrupt the camera, drop the GPS signal, revoke a grant, leave the app,
   switch accounts and reach the time limit. Verify the camera and location
   indicators turn off and a new session starts empty. Inspect test traffic
   and device storage for unintended footage, coordinates and geometry.
4. Repeat the photo submission and withdrawal checks below. Disable the
   precise pilot and verify the live option closes on both clients.

## Private scan intake

The API requires a current FootVers fan session. The database rechecks the
issuing session, club, reviewed adult eligibility, current listing and absence
of a current guardian phone grant. The API checks admission before buffering
the body and again at submission. Use approved public exteriors only. Exclude
people, plates, private entrances, interiors and school or residential activity.
Metadata removal does not anonymize what is visible in pixels.

| Mobile route under `/api/mobile/footvers/world` | Request and result |
| --- | --- |
| `GET /scans` | Own IDs, times, state, pilot eligibility, `can_reconstruct` and `can_locate`. Items can include `reconstruction`, `point_count`, a private capture `tile` and `registered` on success. |
| `POST /scans` | UUID `id`, site `limassol-tsirion`, explicit `consent` and three base64 JPEG `frames`. Add `reconstruct: true` only with separate consent. For a located photo submission include the location fields below. Retry only the same ID, choices, frames and fixes while fresh. |
| `POST /scans/withdraw` | Own `id` only. Remove the pixels, digests, processing lease, location, cell coverage and private 3D result immediately, including when the site is disabled or adult eligibility lapses. |

The [private reconstruction pilot](../../../ops/fan-reconstruction/README.md)
computes a sparse point cloud in relative camera coordinates. No private point
coordinates, camera pose or source image are returned by the mobile API.
New processing requires an eligible site, explicit opt-in and separate API,
database and worker settings. Older uploads are never queued automatically.

### Three photographs with precise location

The located photo option requires `can_submit`, `can_reconstruct` and `can_locate`. A missing
flag hides that option. Start from the scan screen, allow camera and precise
foreground location, and agree to private reconstruction and location use.
No permission starts a friend-sharing session. The scanner never uses a shared
position, saved photo metadata or a previous visit as a new camera location.

Use the same rear lens, zoom and orientation. Stop at three safe, public
viewpoints on a shallow arc. Keep more than half of the same subject in view.
Never watch the screen while walking. The guide reports horizontal uncertainty.
The Android path requires a REALTIME sensor clock and matching Camera2 exposure,
result and JPEG timestamps. The iOS path converts the AVFoundation photo time
to the host clock. A camera without a usable clock or 4K capture size cannot
create located frames. Cancel, permission loss and backgrounding end capture.
Unlocated gallery submissions remain a separate choice.

Only a located photo upload with `consent`, `reconstruct` and `location_consent` all true
may send `fixes`. Each of three entries in JPEG order contains numeric
`latitude`, `longitude`, `accuracy_m`, `observed_ms` and `captured_ms`.
The last two are integer Unix milliseconds. Each new observation precedes or
coincides with its exposure by at most 3 seconds. Both sequences increase.
The accuracy radius must be positive, at most 10 metres and wholly inside the
1.4 km square. The three positions must be within 100 metres of each other.
Finish shooting within three minutes and submit within ten minutes of the
first reading. Server clock tolerance is 30 seconds into the future.

The service converts the three observations to the map's east/north metres.
These remain sensitive location data. Keep only the three positions, accuracy
radii and a replay digest in the private job. The median east and north
identify a 50 m capture cell, numbered west to east from the southwest corner,
starting at zero in the API and one in the app. A successful fit also groups
surface observations by the cells they cover. A member can see the capture
cell and whether placement succeeded. The API never serves the measurements,
surface cells, fitted coordinates or other contributors' locations.
A phone's uncertainty estimate and client timestamps cannot prove a location.
Treat every fit as a candidate for review.

### Image limits and expiry

Both apps crop without enlarging. Each rendered
JPEG must be exactly 3840 × 2160 or 2160 × 3840 and at most 3 MiB. The server
checks segment lengths, metadata and dimensions, fully decodes, re-encodes and
rejects identical outputs. The exact upload POST has a 13 MiB cap. Ordinary
FootVers JSON, including withdrawal, retains its 16 KiB limit.

The site admits at most two submissions per member and 64 total during 24 hours,
including withdrawal records. Six preparation attempts per member per hour and two
concurrent uploads per API instance bound work. Pending records disappear from
reads at 24 hours. An hourly job purges expired data even with the site disabled.
A withdrawal retains an ID and owner against quota abuse until original expiry.
Monitor purge success and retention in backups. Do not log request bodies, SQL
bind values, scan fixes, image digests, friend positions or access tokens.

### Isolated validation and recovery

1. Follow the [FootVers operations guide](../../../docs/implementation/footvers-operations.md)
   for the baseline and role grants. Apply `20261228175500_FootVersWorldUhd`,
   `20261228180000_FootVersWorldScans`, `20261228190000_FootVersWorldReconstruction`
   and `20261228213000_FootVersScanAnchors` in order. Apply the updated
   `footvers-profile-grants.sql` after World grants. Neither app nor staff runtime
   has direct scan table access.
2. Keep intake disabled outside an approved disposable test. In that test only,
   set `FootVers__WorldScans__Site=limassol-tsirion` and have the migration owner
   enable the matching row in `footvers.world_scan_pilot`. Missing or mismatched
   gates deny new submissions. Stop new intake by switching off either gate.
   Keep the expiry job and owner withdrawal available. For opt-in processing,
   follow the [private worker guide](../../../ops/fan-reconstruction/worker.md).
   The additional precise pilot requires both `FootVers__WorldScans__PreciseLocation=true`
   and `location_enabled=true` on the same database site. Both default off.
   Close location and reconstruction before rollback, stop new workers and
   allow located scans to be withdrawn or purged. The anchor migration refuses
   reversal while location is enabled or any anchor remains. Restore prior
   grant scripts and a compatible worker with the prior deployment.
3. Validate with synthetic images and two separate eligible fixture accounts.
   Exercise denial, duplicate retry, changed retry, cross-account withdrawal,
   consent loss, metadata rejection, caps and expiry. Close the site and let every
   record expire and purge before reversing the scan migration. The UHD migration
   refuses downgrade while oversized masters remain. Preserve existing media and
   repair forward.
4. The [video worker](../../../docs/implementation/fan-video-worker.md) keeps the
   default HD limit until a separate worker opt-in. The UHD setting applies to
   the shared video queue. No media publication, live ad payment, production
   switch, app distribution or provider activation is part of this source change.

### Repeatable checks

From the repository root, with the respective SDKs installed and the projects built,
run the following checks. Use only a verified disposable database configuration with
the optional `--footvers-scan-fixture` integration command.

```sh
python3 native/footvers/world/tools/inspect_scene.py
(cd native/footvers/android && javac --release 17 -d build/limassol-checks \
  src/main/java/cy/lefteria/footvers/LimassolGeometry.java \
  src/main/java/cy/lefteria/footvers/ScanFrame.java checks/LimassolChecks.java && \
  java -cp build/limassol-checks cy.lefteria.footvers.LimassolChecks)
(cd native/footvers/android && javac --release 17 -d build/limassol-checks \
  src/main/java/cy/lefteria/footvers/ReelDownload.java checks/ReelDownloadChecks.java && \
  java -cp build/limassol-checks cy.lefteria.footvers.ReelDownloadChecks)
(cd native/footvers/android && javac --release 17 -d build/limassol-checks \
  src/main/java/cy/lefteria/footvers/BoardLayout.java \
  src/main/java/cy/lefteria/footvers/LimassolGeometry.java \
  src/main/java/cy/lefteria/footvers/ScanLocation.java \
  src/main/java/cy/lefteria/footvers/ScanProcessing.java checks/WorldPolicyChecks.java && \
  java -cp build/limassol-checks cy.lefteria.footvers.WorldPolicyChecks)
(cd native/footvers/android && javac --release 17 -d build/limassol-checks \
  src/main/java/cy/lefteria/footvers/LimassolGeometry.java \
  src/main/java/cy/lefteria/footvers/FriendMapPolicy.java checks/FriendMapChecks.java && \
  java -cp build/limassol-checks cy.lefteria.footvers.FriendMapChecks)
(cd native/footvers/android && javac --release 17 -d build/limassol-checks \
  src/main/java/cy/lefteria/footvers/LimassolGeometry.java \
  src/main/java/cy/lefteria/footvers/LiveScanAccess.java \
  src/main/java/cy/lefteria/footvers/LiveDepthSurface.java \
  src/main/java/cy/lefteria/footvers/LivePointMap.java \
  checks/LiveScanAccessChecks.java checks/LivePointMapChecks.java && \
  java -cp build/limassol-checks cy.lefteria.footvers.LiveScanAccessChecks && \
  java -cp build/limassol-checks cy.lefteria.footvers.LivePointMapChecks)
(cd native/footvers/ios && swiftc -swift-version 5 FootVers/WorldCityData.swift \
  FootVers/WorldScanData.swift checks/WorldCityChecks.swift -o /tmp/fv-world-city && \
  /tmp/fv-world-city ../world/assets/limassol.fvw)
dotnet run --project backend/tests/LefteriaFc.Identity.IntegrationTests -c Release -- --footvers-scan-policy
(cd ops/fan-reconstruction && python3 -B -m unittest test_geometry test_worker)
(cd ops/fan-video && python3 -m unittest test_processor test_orchestrator)
(cd ops/fan-moderation && python3 -m unittest test_extractor)
```

Before field use, check that **Μαζί** keeps both positions visible in portrait and
landscape after resizing or changing perspective. Test stop and block from both
phones, stale signals, revocation
while a Reel loads, camera rotation, VoiceOver and TalkBack, no-network recovery,
ad pause and remaining balance during an open venue, bounded 4K decoding and
fallback behavior. Real street reconstruction requires a rights-cleared capture
set, location calibration, visual redaction, geometry and texture review, removal
handling and a separately versioned publication workflow.
