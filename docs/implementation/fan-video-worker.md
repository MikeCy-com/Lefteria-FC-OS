# Fan video processing and deployment

This worker implements the fan community media contract. It extends the existing
isolated media architecture; the web API never starts a decoder or receives a
container-engine socket. Source and prepared service files are included here.
Installing or enabling the service is a separate deployment action.

Video admission is explicitly disabled until that service is validated.
`FanCommunity:VideoProcessingEnabled` defaults to false. In Compose, set
`FAN_COMMUNITY_VIDEO_PROCESSING_ENABLED=true` only after the staging lifecycle
below succeeds. The authenticated capability response combines this configured
admission with current user eligibility. It is not a worker heartbeat. While
disabled, the API rejects video uploads before reading the body and the app
explains that video upload is unavailable; text, images and existing ready-video
playback keep their own authorization. If processing is unhealthy, disable new
admissions while restoring the worker and recovering queued leases.

The isolated `deploy/preview/compose.yaml` uses the separate
`PREVIEW_FAN_COMMUNITY_VIDEO_PROCESSING_ENABLED` input for this same API setting.
It defaults to false when unset or empty; the preview example also sets false.
The root stack's unprefixed input does not enable preview uploads. Set the
preview input to true only after the installed-worker lifecycle and device
acceptance below pass. This mapping does not install or start a worker.

## Accepted media and output

The API quarantines MP4, WebM or QuickTime/MOV sources up to 50 MiB. The processor
checks the actual container and streams with FFprobe and decodes with FFmpeg.
It accepts one video stream, optionally one audio stream, no attached cover art,
up to 60 seconds and bounded source dimensions. A declared average frame rate
must be at most 60 fps. For browser WebM with an unknown average, the same
15-second probe also reads packet timestamps, with a 1 MiB output cap. The
validated video stream must have 2–3,660 strictly increasing timestamps spanning
at most 61 seconds, with a packet average at most 60 per second after one
millisecond of endpoint quantization allowance. This is a packet admission check,
not a per-instant decoded-frame guarantee; CPU, time and output limits remain.
The resulting H.264/AAC MP4 preserves portrait or landscape aspect ratio and
never upscales. The default maximum dimension is 1920 pixels. All tiers keep
the 30 fps, 25 MiB video and 640 pixel, 1 MiB thumbnail limits. Chapters and
source metadata are removed. Browser capture requests ideal Full HD when supported.

### FootVers World short UHD pilot

Keep `FOOTVERS_REELS_UHD` unset by default. In an isolated worker, apply
`20261228175500_FootVersWorldUhd` first and update the video and moderation
images, host orchestrator and pinned image IDs together. Only the operator can
set `FOOTVERS_REELS_UHD=1` in the host worker environment. The switch affects
eligible new jobs across the shared queue. It preserves dimensions only for
sources reported as 3840 × 2160 or 2160 × 3840 with a known duration up to
10 seconds. Other inputs take the existing HD path. The UHD tier re-encodes
H.264 at up to 16 Mbps with bounded lookahead and checks the final dimensions
and duration, allowing 100 ms of mux padding. The same stored revision and
moderation checks govern the single master. There is no unreviewed alternate URL.

Keep publication on hold. Validate decoder compatibility, memory limits and
review coverage on the target worker and phones before rollout. Unset the
worker switch to stop new UHD jobs. Continue supporting stored UHD results.
Reverting the database check fails while any UHD masters exist.

Browser MediaRecorder can produce a valid WebM without declared duration.
Such input is measured after decoding. A 61-second sentinel permits detection
and rejection of overlong input instead of publishing a silently truncated
minute. Only a complete, validated manifest marks success. Malformed files or
unsupported media produce a permanent rejection; interrupted infrastructure or
invalid worker output retries within the database's three-attempt limit.

Browser WebM can also report `avg_frame_rate=0/0` and `r_frame_rate=1000/1`
for an ordinary variable-rate recording. FFmpeg describes `r_frame_rate` as a
guess of the common timestamp base, not an average. The processor measures the
bounded video-packet timestamps instead. A final actual browser capture with
this metadata was processed successfully at 1920 × 1080; high-rate, duplicate,
non-finite and excessive packet data remain rejected. See the authoritative
[FFmpeg AVStream reference](https://ffmpeg.org/doxygen/trunk/structAVStream.html).

## Queue and authority

`club.claim_fan_video()` leases at most one job for five minutes. Its source hash
binds the bytes and declared normalized content type. The dedicated worker role
can execute only the claim and finish functions, without direct table access.
`club.finish_fan_video(...)` rechecks the lease, current post/video association
and author eligibility. A valid encoded result may still be rejected atomically
when storage quota is exhausted, or discarded when its post is no longer current.
The worker treats all these committed final states as completion, without a
second finish call after a lost response. Raw source bytes are not playback URLs.

Public, follower, friend and owner reads use current server-side authorization,
including thumbnail and range requests. Publication requires a ready video and
explicit owner submission followed by the existing SuperAdmin review authority.
Replacing content invalidates its publication and requires review again.

## Runtime requirements

Use a dedicated nonroot Linux service account, rootless Podman with functioning
resource limits, Python 3, PostgreSQL's `psql` client and an individually
provisioned restricted worker login. Build `ops/fan-video/Dockerfile` and record
the verified local `sha256:` image ID. Runtime uses `--pull=never`; no remote image
tag is resolved per job. Supply no production credentials to a codec image.

Provision a dedicated owner-only tmpfs mount, preferably 128–256 MiB with at
least 96 MiB free, for `FAN_VIDEO_SCRATCH`. The orchestrator checks that it is an
actual bounded mount, not a regular disk directory. Configure these variables
in an owner-only file at `~/.config/lefteria-fan-video/worker.env`:

```ini
FAN_VIDEO_SCRATCH=/run/lefteria-fan-video
FAN_VIDEO_PGSERVICEFILE=/home/lefteria-fan-video/.config/lefteria-fan-video/pg_service.conf
FAN_VIDEO_PGPASSFILE=/home/lefteria-fan-video/.config/lefteria-fan-video/pgpass
FAN_VIDEO_IMAGE_ID=sha256:REPLACE_WITH_VERIFIED_LOCAL_IMAGE_ID
```

The libpq service must be named `lefteria_fan_video_worker` and use the restricted
worker login over the reviewed private database connection and required TLS.
Keep its service and password files owned by that account with mode 0600. Never
put passwords in this repository or command arguments. Apply
`ops/postgres/fan-social-worker-grants.sql` to the separately created restricted
login using its `fan_video_worker_role` variable. Do not reuse the app or migration owner.

The prepared user units `lefteria-fan-video.service` and
`lefteria-fan-video.timer` assume the reviewed checkout is installed at
`/opt/lefteria-fc-os`. Their timer polls after each completed one-job invocation.
Install and enable them only after the staging checks below. Each codec runs
with no network, read-only root, no capabilities, no credentials, a read-only
input mount, bounded writable output, 512 MiB RAM, two CPUs, 64 PIDs and an
180-second container deadline. Container removal is explicitly checked.
The host service allows 330 seconds for preflight, bounded database calls,
container deadline and cleanup. The database's five-minute lease remains
authoritative: a late or stale completion cannot publish, and a future claim
recovers an expired attempt. A service deadline never extends media authority.

A lock prevents concurrent workers sharing one mount. If cleanup cannot be
confirmed, the worker preserves the scratch directory and stops taking new
jobs. The operator must confirm its generated container has stopped before
removing that abandoned job directory. Never clear another worker's mount or
delete pending database jobs to hide a failure. Restarting a healthy worker
recovers expired leases within the attempt limit.

## Verification and release evidence

Run the meaningful offline checks from the repository root:

```sh
python3 -B -m unittest discover -s ops/fan-video -p 'test_*.py' -v
```

These generate actual Full HD MP4, portrait WebM, MOV and streaming WebM fixtures
and inspect actual encoded results. Orchestrator tests use disposable adapters
for database and Podman calls; they are not live container/database proof.
The added CI job executes the real codec tests inside the restricted image.

Local final evidence contains 25 passing processor/orchestrator tests. An actual
browser MediaRecorder capture using synthetic camera/microphone input was also
converted in the final integrated run to a 1920 × 1080 H.264/AAC MP4
(2.270 seconds, 83,264 bytes) and fully
decoded by native FFmpeg. The available working headless browser lacks H.264/AAC
playback, so this is not browser decoding evidence. The separate Chrome CI job
requires supported codecs and advancing playback time, and the browser aggregate
depends on that job. Its CI execution remains outstanding.

Before enabling uploads in a deployed application, run the approved PostgreSQL
integration runner, migration forward/recovery checks, function-grant tests and
the real API lifecycle with two fans and a moderator. Then run the installed
rootless worker against a disposable staging database: capture/upload → claim →
actual encode → ready → review → permitted follower playback. Exercise expiry,
lost response, quota rejection, withdrawal, replacement, deletion and cleanup
failure. Verify real phone permissions and recording on supported iOS/Android
browsers. Build-only, fake-API browser screenshots and native codec tests do not
replace these gates.
