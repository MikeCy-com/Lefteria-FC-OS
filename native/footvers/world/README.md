# FootVers World · Τσίρειο, Λεμεσός

The signed-in 3D map opens at Tsirion Stadium. Android uses OpenGL ES and iOS uses
SceneKit. Both load the same bundled district. Map browsing never needs device
location or a third-party tile request. The account and its overlays still need
the authorized FootVers API. There is no new web route or OS admin surface.

## Pilot boundaries

| Area | Behavior |
| --- | --- |
| 3D city | Explore the 1.4 × 1.4 km district by panning, rotating, changing pitch or zooming. Reset to the stadium or switch to 2D. Keep the complete list available for places beyond the district. |
| Friends | Choose one eligible mutual friend. Both must opt in and send a current position for the private pair view. Stop, block, background, stale signals and permission loss end or hide the view. Outside the district, use the existing relative view. No location trail, advertising layer or public presence directory. |
| Venues | The pin represents a current, eligible sponsored listing. Tap for its page, attached Reels and any separately delivered eligible ad. A standalone ad cannot create a pin. Moving the map or drawing a pin does not record a paid impression. |
| Reels | Play a current approved business post on demand. Check its revision and media eligibility before presenting it. Expired and withdrawn content fails closed. The existing feed and publication review remain authoritative. |
| Contributions | Choose exactly three overlapping photos of the approved site, inspect the crops and explicitly consent. The contributor can list pending submission IDs and withdraw them. No raw image download, public scan gallery or automatic reconstruction. |

The pilot uses [existing page, funding and impression rules](../../../docs/implementation/footvers-business.md).
The label is anchored to the public business location. Physical surfaces and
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
estimated heights. Terrace rows, goals, pitch lines, shadows, window bands and road
widths are illustrative. No photographic façades, private traces or identities are
embedded in the geometry.

The little-endian FVW1 header consists of the four-byte magic, unsigned 32-bit
vertex count and five 64-bit floats for latitude, longitude, north scale, east
scale and half extent. Every three consecutive vertices form one triangle.
A vertex contains three 32-bit floats for east, north and elevation, then four
unsigned bytes of sRGB and opacity. Readers reject invalid counts, dimensions,
coordinates and truncation. The current mesh contains 47,506 triangles.

### Rebuild and inspect

Use Python 3.12 and the [Cyprus extract](https://download.geofabrik.de/europe/cyprus.html).
Run these commands from this directory. The rotating latest extract changes over
time. Match the input hash in the provenance file to reproduce the pinned snapshot.
Review geometry and counts for a new snapshot before accepting it.

```sh
python3 -m pip install -r tools/requirements.txt
python3 tools/city.py /path/to/cyprus.osm.pbf
python3 tools/inspect_scene.py
```

The optional offscreen inspection requires EGL, ModernGL, FFmpeg with drawtext
and DejaVu Sans. It renders the actual triangles with four-sample antialiasing
directly to 3840 × 2160. It is a geometry check. Measure actual resolution, memory,
frame time and heat on supported phones separately.

```sh
python3 -m pip install moderngl==5.13.0
python3 tools/inspect_scene.py --png /tmp/FootVers-Limassol-4K.png
```

## Private scan intake

The API requires a current FootVers fan session. The database rechecks the
issuing session, club, reviewed adult eligibility, current listing and absence
of a current guardian phone grant. The API checks admission before buffering
the body and again at submission. Use approved public exteriors only. Exclude
people, plates, private entrances, interiors and school or residential activity.
Metadata removal does not anonymize what is visible in pixels.

| Mobile route under `/api/mobile/footvers/world` | Request and result |
| --- | --- |
| `GET /scans` | Own pending IDs, timestamps, state, pilot and submission eligibility only. |
| `POST /scans` | UUID `id`, site `limassol-tsirion`, explicit `consent` and three base64 JPEG `frames`. Reuse the same ID and frames for retries. |
| `POST /scans/withdraw` | Own `id` only. Remove the pixels and digests immediately, including when the site is disabled or adult eligibility lapses. |

Both apps use system photo selection and crop without enlarging. Each rendered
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
bind values, image digests, friend positions or access tokens.

### Isolated validation and recovery

1. Follow the [FootVers operations guide](../../../docs/implementation/footvers-operations.md)
   for the baseline and role grants. Apply `20261228175500_FootVersWorldUhd` and
   `20261228180000_FootVersWorldScans` in order. Apply the updated
   `footvers-profile-grants.sql` after World grants. Neither app nor staff runtime
   has direct scan table access.
2. Keep intake disabled outside an approved disposable test. In that test only,
   set `FootVers__WorldScans__Site=limassol-tsirion` and have the migration owner
   enable the matching row in `footvers.world_scan_pilot`. Missing or mismatched
   gates deny new submissions. Stop new intake by switching off either gate.
   Keep the expiry job and owner withdrawal available.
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
(cd native/footvers/ios && swiftc -swift-version 5 FootVers/WorldCityData.swift \
  FootVers/WorldScanData.swift checks/WorldCityChecks.swift -o /tmp/fv-world-city && \
  /tmp/fv-world-city ../world/assets/limassol.fvw)
dotnet run --project backend/tests/LefteriaFc.Identity.IntegrationTests -c Release -- --footvers-scan-policy
(cd ops/fan-video && python3 -m unittest test_processor test_orchestrator)
(cd ops/fan-moderation && python3 -m unittest test_extractor)
```

Before field use, test stop and block from both phones, stale signals, revocation
while a Reel loads, camera rotation, VoiceOver and TalkBack, no-network recovery,
ad pause and remaining balance during an open venue, bounded 4K decoding and
fallback behavior. Real street reconstruction requires a rights-cleared capture
set, location calibration, visual redaction, geometry and texture review, removal
handling and a separately versioned publication workflow.
