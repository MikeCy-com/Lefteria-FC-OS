# Opt-in drill video host worker

Requires merged job-lifecycle PR #634, a dedicated unprivileged Linux service
account, rootless Podman with resource limits, psql, and the separately
provisioned restricted worker database login. Do not mount a container engine
socket into the API, expose the worker as HTTP, or give database credentials to
the codec. Build the existing offline processor and configure its verified
local sha256 image ID. Use an owner-only dedicated tmpfs mount (128–256 MiB recommended, at least 96 MiB free); the worker verifies the mount and capacity before claiming a job. The writable codec output bind mount is thus bounded.

Set DRILL_VIDEO_SCRATCH, DRILL_VIDEO_PGSERVICEFILE, DRILL_VIDEO_PGPASSFILE
to absolute owner-only paths; configure the libpq service
lefteria_drill_video_worker with the dedicated login and appropriate TLS.
DRILL_VIDEO_IMAGE_ID must be the local image's sha256 ID. Run
python3 -I -B ops/drill-video/orchestrator.py as the dedicated nonroot account.
One invocation claims at most one job, performs bounded isolated processing,
validates the manifest and files, and submits an exact lease outcome.
Retryable failure is bounded by the database's attempt limit. Scratch
directories are removed after normal completion/failure only when container removal is confirmed. An unconfirmed removal leaves the scratch directory and does not finish or retry the job. A nonblocking host lock prevents simultaneous invocations on the same mount; abandoned directories block all new claims until the operator confirms the container is stopped and cleans the mount. A dedicated worker account and mount must not be shared.

This is not installed or scheduled by deployment. CI uses fake database and
codec adapters to test orchestration, and the existing real isolated codec
test. A full live PostgreSQL/rootless Podman integration and service setup on
disposable staging remain required before enabling any upload route.
