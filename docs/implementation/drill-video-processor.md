# Offline drill video processor (foundation only)

This is the first processing slice; it is not an enabled upload or playback route.
The current input policy admits MP4 up to 50 MiB. The processor uses FFprobe and
FFmpeg, not MIME or filename as proof of video validity. It accepts a video of
up to 60 seconds with one real video track and at most one audio track, bounded
dimensions and frame rate. It produces H.264/AAC MP4 (maximum 1280 pixels on
either side, 30 fps, 25 MiB), JPEG preview and a bounded completion manifest.
Input metadata and chapters are not copied. Unsupported streams fail closed.

The API must not execute this container through a privileged Docker socket.
A separate trusted job orchestrator must lease exactly one quarantined input,
mount it read-only at /input/source.mp4, mount an empty private output directory,
run with network none, read-only root, no capabilities, no credentials,
nonroot user, bounded CPU/memory/PIDs, and a wall-clock timeout. Only successful
exit and validated manifest/files may transition a private video to ready.
An interrupted or rejected job must never be published. Runtime delivery must
recheck exact drill version and current academy authorization, including ranges.
Output paths, ownership, retention and deletion are orchestrator responsibilities.
No service, shared volume, queue, API route, or deployment is enabled here.

CI builds the isolated image and runs real synthetic MP4 encoding and malformed
input rejection with the same restricted execution flags. It uses no club data.
