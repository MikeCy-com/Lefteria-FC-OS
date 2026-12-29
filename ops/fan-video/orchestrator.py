"""Opt-in, one-job fan trusted host orchestrator. Never run inside the API.
The child codec gets only one read-only input directory and one output directory.
No database credentials or container-management socket enter the codec.
"""
import base64
import hashlib
import fcntl
import json
import math
import os
from pathlib import Path
import re
import resource
import stat
import shutil
import subprocess
import sys
import tempfile
import uuid

INPUT_LIMIT = 50 * 1024 * 1024
VIDEO_LIMIT = 25 * 1024 * 1024
THUMB_LIMIT = 1024 * 1024
DB_RESPONSE_LIMIT = 75 * 1024 * 1024
PSQL = "/usr/bin/psql"
PODMAN = "/usr/bin/podman"


class WorkerError(Exception):
    pass


class CleanupUnconfirmed(WorkerError):
    """The decoder may still be alive; do not retry or remove its mounts."""


class RejectedVideo(WorkerError):
    """The isolated processor rejected the input; no retry can publish it."""


def strict_uuid(value):
    if not isinstance(value, str) or str(uuid.UUID(value)) != value:
        raise WorkerError("invalid_job_identity")
    return value


def claim_payload(value):
    if not isinstance(value, dict) or set(value) != {"job_id", "lease", "source", "source_sha256", "source_content_type"}:
        raise WorkerError("invalid_claim")
    job, lease = strict_uuid(value["job_id"]), strict_uuid(value["lease"])
    digest = value["source_sha256"]
    if not isinstance(digest, str) or not re.fullmatch(r"[a-f0-9]{64}", digest):
        raise WorkerError("invalid_source_hash")
    if not isinstance(value["source"], str) or len(value["source"]) > DB_RESPONSE_LIMIT:
        raise WorkerError("invalid_source")
    data = base64.b64decode(value["source"].replace("\n", ""), validate=True)
    if not 0 < len(data) <= INPUT_LIMIT or hashlib.sha256(data).hexdigest() != digest:
        raise WorkerError("source_integrity")
    content_type = value["source_content_type"]
    if not isinstance(content_type, str) or content_type not in {"video/mp4", "video/quicktime", "video/webm"}:
        raise WorkerError("invalid_source_content_type")
    return job, lease, data, content_type


def read_private(path, limit):
    # Reject symlinks, devices and hard links before reading codec output.
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as stream:
        info = os.fstat(stream.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or not 0 < info.st_size <= limit:
            raise WorkerError("invalid_output_file")
        content = stream.read(limit + 1)
    if len(content) != info.st_size:
        raise WorkerError("output_size_changed")
    return content


def valid_size(w, h, ms, uhd):
    return (all(type(v) is int for v in (w, h, ms)) and 1 <= ms <= 60000 and
            ((2 <= w <= 1920 and 2 <= h <= 1920) or
             (uhd is True and ms <= 10100 and (w, h) in ((3840, 2160), (2160, 3840)))))


def read_result(directory, *, uhd=False):
    if set(p.name for p in directory.iterdir()) != {"manifest.json", "video.mp4", "thumbnail.jpg"}:
        raise WorkerError("unexpected_output")
    manifest = json.loads(read_private(directory / "manifest.json", 4096))
    if not isinstance(manifest, dict) or set(manifest) != {
        "schema", "duration_seconds", "width", "height", "video_bytes", "thumbnail_bytes"
    } or type(manifest["schema"]) is not int or manifest["schema"] != 1:
        raise WorkerError("invalid_manifest")
    duration, w, h = manifest["duration_seconds"], manifest["width"], manifest["height"]
    if type(duration) not in (int, float) or not math.isfinite(duration) or not 0 < duration <= 60:
        raise WorkerError("duration")
    if not valid_size(w, h, round(duration * 1000), uhd):
        raise WorkerError("dimensions")
    video = read_private(directory / "video.mp4", VIDEO_LIMIT)
    thumb = read_private(directory / "thumbnail.jpg", THUMB_LIMIT)
    if type(manifest["video_bytes"]) is not int or manifest["video_bytes"] != len(video) or \
            type(manifest["thumbnail_bytes"]) is not int or manifest["thumbnail_bytes"] != len(thumb):
        raise WorkerError("manifest_size")
    if len(video) < 12 or video[4:8] != b"ftyp" or len(thumb) < 4 or not thumb.startswith(b"\xff\xd8") or not thumb.endswith(b"\xff\xd9"):
        raise WorkerError("result_envelope")
    ms = round(duration * 1000)
    if not 1 <= ms <= 60000:
        raise WorkerError("duration")
    return video, thumb, ms, w, h


class Database:
    """psql subprocess with a fixed service, private libpq configuration and
    bounded output. No request-derived identifiers or raw SQL fragments.
    All binary parameters are encoded as hex; no SQL reaches the codec.
    """
    def __init__(self, service_file, pass_file, *, uhd=False):
        self.uhd = uhd
        self.env = {"PATH": "/usr/bin:/bin", "LANG": "C", "PGSERVICEFILE": str(service_file),
                    "PGPASSFILE": str(pass_file), "PGCONNECT_TIMEOUT": "5",
                    "PGOPTIONS": "-c statement_timeout=35000"}

    def query(self, sql):
        def limit():
            resource.setrlimit(resource.RLIMIT_FSIZE, (DB_RESPONSE_LIMIT, DB_RESPONSE_LIMIT))
            resource.setrlimit(resource.RLIMIT_CORE, (0, 0))

        with tempfile.TemporaryFile() as output:
            result = subprocess.run(
                [PSQL, "-X", "-A", "-t", "-q", "-w", "-v", "ON_ERROR_STOP=1",
                 "--dbname=service=lefteria_fan_video_worker"],
                input=sql.encode("ascii"), stdout=output, stderr=subprocess.DEVNULL,
                env=self.env, preexec_fn=limit, timeout=45, check=False)
            if result.returncode:
                raise WorkerError("database_unavailable")
            output.seek(0)
            response = output.read(DB_RESPONSE_LIMIT + 1)
        if len(response) > DB_RESPONSE_LIMIT:
            raise WorkerError("database_output_limit")
        return response.decode("utf-8").strip()

    def claim(self):
        value = self.query(
            "SELECT json_build_object('job_id',job_id,'lease',lease,'source_sha256',"
            "encode(source_sha256,'hex'),'source',encode(source_bytes,'base64'),"
            "'source_content_type',source_content_type)::text "
            "FROM club.claim_fan_video();")
        return json.loads(value) if value else None

    def finish(self, job, lease, outcome, result=None):
        strict_uuid(job)
        strict_uuid(lease)
        if outcome in {"retry", "rejected"} and result is None:
            args = "NULL,NULL,NULL,NULL,NULL"
        elif outcome == "ready" and result is not None:
            video, thumb, ms, w, h = result
            if len(video) > VIDEO_LIMIT or len(thumb) > THUMB_LIMIT or \
                    not valid_size(w, h, ms, self.uhd):
                raise WorkerError("invalid_result")
            args = f"decode('{video.hex()}','hex'),decode('{thumb.hex()}','hex'),{ms},{w},{h}"
        else:
            raise WorkerError("invalid_outcome")
        state = self.query(f"SELECT club.finish_fan_video('{job}'::uuid,'{lease}'::uuid,'{outcome}',{args});")
        # Completion may atomically reject an otherwise valid encode when the
        # stored-output quota has filled since claim. It is a committed result.
        allowed = ({"ready", "rejected", "discarded"} if outcome == "ready" else
                   {"rejected", "discarded"} if outcome == "rejected" else
                   {"quarantined", "rejected", "discarded"})
        if state not in allowed:
            raise WorkerError("unknown_job_outcome")
        return state


class Codec:
    def __init__(self, image):
        if not re.fullmatch(r"sha256:[a-f0-9]{64}", image) or os.geteuid() == 0:
            raise WorkerError("rootless_local_image_required")
        self.image = image
        self.env = {k: os.environ[k] for k in ("HOME", "XDG_RUNTIME_DIR", "XDG_CONFIG_HOME",
                    "XDG_DATA_HOME", "DBUS_SESSION_BUS_ADDRESS") if k in os.environ}
        self.env.update({"PATH": "/usr/bin:/bin", "LANG": "C"})
        check = subprocess.run([PODMAN, "info", "--format", "{{.Host.Security.Rootless}}"],
                               env=self.env, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                               check=False, timeout=15)
        if check.returncode or check.stdout.strip() != b"true":
            raise WorkerError("rootless_container_required")

    def __call__(self, input_dir, output_dir):
        name = "lefteria-fan-video-" + uuid.uuid4().hex
        uid, gid = os.geteuid(), os.getegid()
        args = [PODMAN, "run", "--rm", "--name", name, "--pull=never",
                "--network=none", "--read-only", "--cap-drop=ALL",
                "--security-opt=no-new-privileges", "--pids-limit=64",
                "--memory=512m", "--cpus=2", "--userns=keep-id", "--user", f"{uid}:{gid}",
                "--http-proxy=false", "--unsetenv-all",
                "--tmpfs", "/tmp:rw,noexec,nosuid,nodev,size=128m",
                "--volume", f"{input_dir}:/input:ro,nosuid,nodev,noexec,Z",
                "--volume", f"{output_dir}:/output:rw,nosuid,nodev,noexec,Z",
                "--timeout=180", self.image]
        try:
            run = subprocess.run(args, env=self.env, stdin=subprocess.DEVNULL,
                                 stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                 check=False, timeout=195)
            if run.returncode == 2:
                raise RejectedVideo("invalid_video")
            if run.returncode:
                raise WorkerError("codec_failed")
        finally:
            # Remove only this job's generated container name.
            try:
                removal = subprocess.run([PODMAN, "rm", "-f", "--ignore", name], env=self.env,
                                         stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                         check=False, timeout=10)
                if removal.returncode:
                    raise CleanupUnconfirmed("codec_removal_failed")
            except (OSError, subprocess.SubprocessError) as error:
                raise CleanupUnconfirmed("codec_removal_unconfirmed") from error


def run_once(database, codec, scratch, *, uhd=False):
    claim = database.claim()
    if claim is None:
        return "idle"
    # Invalid claims must not be used to call finish with fabricated identities.
    job, lease, source, content_type = claim_payload(claim)
    root = Path(tempfile.mkdtemp(prefix="fan-video-", dir=scratch))
    cleanup_safe = True
    try:
        input_dir, output_dir = root / "input", root / "output"
        input_dir.mkdir(mode=0o700)
        output_dir.mkdir(mode=0o700)
        with (input_dir / "source.media").open("xb") as file:
            file.write(source)
        metadata = {"content_type": content_type}
        if uhd is True:
            metadata["uhd"] = True
        (input_dir / "source.json").write_text(json.dumps(metadata))
        codec(input_dir, output_dir)
        result = read_result(output_dir, uhd=uhd)
    except CleanupUnconfirmed:
        # The container might still be reading/writing this mount. Preserve
        # scratch, stop the worker and leave the lease to expire. A future
        # invocation refuses abandoned scratch until an operator intervenes.
        cleanup_safe = False
        raise
    except RejectedVideo:
        return database.finish(job, lease, "rejected")
    except (WorkerError, OSError, subprocess.SubprocessError, ValueError, TypeError):
        # Infrastructure/output failures retry; SQL bounds attempts and leases.
        return database.finish(job, lease, "retry")
    finally:
        if cleanup_safe:
            shutil.rmtree(root)
    # Never submit a second outcome if the first commit response is lost.
    # An uncommitted attempt is recovered through the lease expiry.
    return database.finish(job, lease, "ready", result)


def private_path(value, directory=False):
    path = Path(value)
    info = path.lstat()
    correct_kind = stat.S_ISDIR(info.st_mode) if directory else stat.S_ISREG(info.st_mode)
    if not path.is_absolute() or not correct_kind or info.st_uid != os.geteuid() or info.st_mode & 0o077:
        raise WorkerError("private_worker_path_required")
    if any(c in str(path) for c in (":", "\n", "\r")):
        raise WorkerError("invalid_worker_path")
    return path.resolve()


def check_scratch(scratch):
    # The untrusted codec has a writable output bind mount. Enforce an
    # actual bounded tmpfs, not just a convention in deployment docs.
    if not os.path.ismount(scratch) or any(c.isspace() or c == "\\" for c in str(scratch)):
        raise WorkerError("dedicated_scratch_mount_required")
    entries = Path("/proc/self/mountinfo").read_text().splitlines()
    if not any(line.split(" - ", 1)[0].split()[4] == str(scratch)
               and line.split(" - ", 1)[1].split()[0] == "tmpfs" for line in entries):
        raise WorkerError("scratch_tmpfs_required")
    fs = os.statvfs(scratch)
    if fs.f_blocks * fs.f_frsize > 256 * 1024 * 1024 or fs.f_bavail * fs.f_frsize < 96 * 1024 * 1024:
        raise WorkerError("scratch_capacity")


def main():
    os.umask(0o077)
    scratch = private_path(os.environ["FAN_VIDEO_SCRATCH"], directory=True)
    check_scratch(scratch)
    service = private_path(os.environ["FAN_VIDEO_PGSERVICEFILE"])
    password = private_path(os.environ["FAN_VIDEO_PGPASSFILE"])
    codec = Codec(os.environ["FAN_VIDEO_IMAGE_ID"])
    # One worker per scratch mount. A failed cleanup or crashed invocation
    # leaves a directory that blocks subsequent claims until inspected.
    fd = os.open(scratch / ".worker.lock", os.O_CREAT | os.O_RDWR | os.O_NOFOLLOW | os.O_NONBLOCK, 0o600)
    with os.fdopen(fd, "rb") as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_uid != os.geteuid() or info.st_mode & 0o077:
            raise WorkerError("invalid_worker_lock")
        fcntl.flock(lock.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        if any(p.name != ".worker.lock" for p in scratch.iterdir()):
            raise WorkerError("abandoned_scratch_requires_cleanup")
        uhd = os.environ.get("FOOTVERS_REELS_UHD") == "1"
        state = run_once(Database(service, password, uhd=uhd), codec, scratch, uhd=uhd)
        if state != "idle":
            print("Fan video job:", state)


if __name__ == "__main__":
    try:
        main()
    except (WorkerError, OSError, KeyError, ValueError, TypeError, subprocess.SubprocessError):
        print("Fan video worker unavailable; uncommitted lease will expire", file=sys.stderr)
        sys.exit(1)
