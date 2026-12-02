# Private drill video HTTP API

The exact version routes under /api/admin/academy/drills/{drillId}/versions/{version}/videos
support metadata-only listing, ready MP4 playback with HTTP ranges, and JPEG
thumbnail retrieval. Super-admins can see current-version job states; academy
managers and coaches see ready videos on approved drills only. Each read
rechecks the current session, academy scope and exact version in PostgreSQL.
Raw sources, lease tokens, worker credentials and storage keys are never returned.

POST accepts one raw video/mp4 request body (not multipart), with same-origin
mutation checks, 50 MiB limit, one concurrent upload per API process and
database authorization before reading. The enqueue repeats authority checks.
It returns HTTP 202 and the quarantined job ID, not a playback URL.
DrillVideo:UploadsEnabled defaults to false; do not enable it until isolated
worker provisioning, end-to-end processing, reverse proxy request limits,
retention and load testing are verified. No production config is changed.
Current video links do not carry to new drill versions; this is intentional
until video lifecycle inheritance and retention are implemented. Playback
currently loads a bounded MP4 into API memory per authorized request; capacity
testing is required before rollout.
