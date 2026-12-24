"""One opt-in fan-content check on the trusted host; never inside the API.

Only fixed allowlisted provider endpoints receive submitted content. The offline
decoder sees a processed MP4 and an empty output directory, never credentials.
"""
from dataclasses import dataclass
import fcntl
import io
import json
import os
from pathlib import Path
import re
import resource
import shutil
import stat
import subprocess
import sys
import tempfile
import uuid
import wave

from policy import (AnalysisError, AUDIO_LIMIT, CATEGORIES, COVERAGE, ERRORS, IMAGE_LIMIT, MAX_FRAMES, PROFILE,
                    bounded_int, claim_payload, jpeg, sample_indices, strict_json, strict_uuid, word_match)
from provider import IMAGE_BATCH, Provider

PSQL = "/usr/bin/psql"
PODMAN = "/usr/bin/podman"
DB_LIMIT = 48 * 1024 * 1024


class WorkerError(Exception):
    pass


class CleanupUnconfirmed(WorkerError):
    """The decoder may still be alive. Preserve its mounts; allow lease expiry."""


@dataclass(frozen=True, repr=False)
class Decision:
    outcome: str
    reasons: tuple
    coverage: tuple
    error: str | None
    details: dict


def read_private(path, maximum):
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as file:
        info = os.fstat(file.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_uid != os.geteuid() or not 0 < info.st_size <= maximum:
            raise AnalysisError("media_invalid")
        data = file.read(maximum + 1)
    if len(data) != info.st_size:
        raise AnalysisError("media_invalid")
    return data


@dataclass(frozen=True, repr=False)
class Extracted:
    frames: tuple
    timestamps: tuple
    audio: bytes | None
    audio_state: str


def extracted_result(directory, video):
    """Independently validate every codec path, count, timeline and WAV envelope."""
    try:
        manifest = strict_json(read_private(directory / "manifest.json", 32768))
        keys = {"schema", "profile", "duration_ms", "source_bytes", "sample_interval_ms", "decoded_timestamps_ms",
                "frames", "audio", "audio_source_duration_ms", "audio_source_start_ms"}
        if not isinstance(manifest, dict) or set(manifest) != keys or type(manifest["schema"]) is not int or manifest["schema"] != 1 or \
                manifest["profile"] != PROFILE or type(manifest["source_bytes"]) is not int or manifest["source_bytes"] != len(video.mp4) or \
                not bounded_int(manifest["duration_ms"], 1, 60000) or abs(manifest["duration_ms"] - video.duration_ms) > 2 or \
                type(manifest["sample_interval_ms"]) is not int or manifest["sample_interval_ms"] != 1000:
            raise AnalysisError("media_invalid")
        points, frames = manifest["decoded_timestamps_ms"], manifest["frames"]
        duration = manifest["duration_ms"]
        if not isinstance(points, list) or not 1 <= len(points) <= 1801 or any(not bounded_int(p, 0, duration - 1) for p in points) or \
                points[0] > 34 or duration - points[-1] > 100 or any(b <= a or b - a > 1000 for a, b in zip(points, points[1:])):
            raise AnalysisError("media_invalid")
        selected = sample_indices(points)
        if not isinstance(frames, list) or not 1 <= len(frames) <= MAX_FRAMES or len(frames) != len(selected):
            raise AnalysisError("media_invalid")
        data, selected_times, expected_names = [], [], {"manifest.json"}
        for index, frame in enumerate(frames):
            name = f"frame-{index:03d}.jpg"
            if not isinstance(frame, dict) or set(frame) != {"name", "timestamp_ms", "bytes"} or frame["name"] != name or \
                    type(frame["timestamp_ms"]) is not int or frame["timestamp_ms"] != points[selected[index]] or \
                    not bounded_int(frame["bytes"], 4, IMAGE_LIMIT):
                raise AnalysisError("media_invalid")
            content = read_private(directory / name, IMAGE_LIMIT)
            if not jpeg(content) or len(content) != frame["bytes"]:
                raise AnalysisError("media_invalid")
            data.append(content)
            selected_times.append(frame["timestamp_ms"])
            expected_names.add(name)
        audio_info = manifest["audio"]
        if not isinstance(audio_info, dict) or audio_info.get("state") not in {"absent", "silent", "present"}:
            raise AnalysisError("media_invalid")
        audio = None
        if audio_info["state"] == "absent":
            if set(audio_info) != {"state"} or manifest["audio_source_duration_ms"] is not None or manifest["audio_source_start_ms"] is not None:
                raise AnalysisError("media_invalid")
        else:
            if set(audio_info) != {"state", "bytes", "duration_ms", "source_silent"} or type(audio_info["source_silent"]) is not bool or \
                    not bounded_int(audio_info["bytes"], 44, AUDIO_LIMIT) or \
                    not bounded_int(audio_info["duration_ms"], 1, 60000) or not bounded_int(manifest["audio_source_duration_ms"], 1, 60000) or \
                    not bounded_int(manifest["audio_source_start_ms"], 0, 59999) or \
                    manifest["audio_source_duration_ms"] + manifest["audio_source_start_ms"] > duration + 100:
                raise AnalysisError("media_invalid")
            audio = read_private(directory / "audio.wav", AUDIO_LIMIT)
            if len(audio) != audio_info["bytes"]:
                raise AnalysisError("media_invalid")
            with wave.open(io.BytesIO(audio), "rb") as wav:
                if wav.getnchannels() != 1 or wav.getsampwidth() != 2 or wav.getframerate() != 16000 or wav.getcomptype() != "NONE":
                    raise AnalysisError("media_invalid")
                count = wav.getnframes()
                pcm = wav.readframes(count + 1)
            audio_ms = round(count * 1000 / 16000)
            if len(pcm) != count * 2 or audio_ms != audio_info["duration_ms"] or \
                    abs(audio_ms - manifest["audio_source_duration_ms"]) > 120 or \
                    (audio_info["state"] == "silent") != (not any(pcm)):
                raise AnalysisError("media_invalid")
            if audio_info["state"] == "silent" and not audio_info["source_silent"]:
                raise AnalysisError("video_analysis_unavailable")
            if audio_info["state"] == "present" and audio_info["source_silent"]:
                raise AnalysisError("media_invalid")
            expected_names.add("audio.wav")
        if {path.name for path in directory.iterdir()} != expected_names:
            raise AnalysisError("media_invalid")
        return Extracted(tuple(data), tuple(selected_times), audio, audio_info["state"])
    except AnalysisError:
        raise
    except (OSError, ValueError, TypeError, KeyError, wave.Error, EOFError):
        raise AnalysisError("media_invalid") from None


class Codec:
    def __init__(self, image):
        if not isinstance(image, str) or not re.fullmatch(r"sha256:[a-f0-9]{64}", image) or os.geteuid() == 0:
            raise AnalysisError("video_analysis_unavailable")
        self.image = image
        self.env = {key: os.environ[key] for key in ("HOME", "XDG_RUNTIME_DIR", "XDG_CONFIG_HOME", "XDG_DATA_HOME",
                    "DBUS_SESSION_BUS_ADDRESS") if key in os.environ}
        self.env.update({"PATH": "/usr/bin:/bin", "LANG": "C"})
        try:
            result = subprocess.run([PODMAN, "info", "--format", "{{.Host.Security.Rootless}}"],
                                    env=self.env, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, check=False, timeout=15)
        except (OSError, subprocess.SubprocessError):
            raise AnalysisError("video_analysis_unavailable") from None
        if result.returncode or result.stdout.strip() != b"true":
            raise AnalysisError("video_analysis_unavailable")

    def __call__(self, input_dir, output_dir):
        name = "lefteria-fan-moderation-" + uuid.uuid4().hex
        uid, gid = os.geteuid(), os.getegid()
        args = [PODMAN, "run", "--rm", "--name", name, "--pull=never", "--network=none", "--read-only",
                "--cap-drop=ALL", "--security-opt=no-new-privileges", "--pids-limit=64", "--memory=512m", "--cpus=2",
                "--userns=keep-id", "--user", f"{uid}:{gid}", "--http-proxy=false", "--unsetenv-all",
                "--tmpfs", "/tmp:rw,noexec,nosuid,nodev,size=32m",
                "--volume", f"{input_dir}:/input:ro,nosuid,nodev,noexec,Z",
                "--volume", f"{output_dir}:/output:rw,nosuid,nodev,noexec,Z", "--timeout=150", self.image]
        try:
            result = subprocess.run(args, env=self.env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                                    stderr=subprocess.DEVNULL, check=False, timeout=165)
            if result.returncode:
                raise AnalysisError("media_invalid" if result.returncode == 2 else "video_analysis_unavailable")
        except (OSError, subprocess.SubprocessError):
            raise AnalysisError("video_analysis_unavailable", retry=True) from None
        finally:
            try:
                result = subprocess.run([PODMAN, "rm", "-f", "--ignore", name], env=self.env,
                                        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                        check=False, timeout=10)
                if result.returncode:
                    raise CleanupUnconfirmed("Decoder cleanup unconfirmed")
            except (OSError, subprocess.SubprocessError):
                raise CleanupUnconfirmed("Decoder cleanup unconfirmed") from None


def inspect_video(video, codec, scratch):
    root = Path(tempfile.mkdtemp(prefix="fan-moderation-", dir=scratch))
    cleanup_safe = True
    try:
        source, output = root / "input", root / "output"
        source.mkdir(mode=0o700)
        output.mkdir(mode=0o700)
        with (source / "video.mp4").open("xb") as file:
            file.write(video.mp4)
        codec(source, output)
        return extracted_result(output, video)
    except CleanupUnconfirmed:
        cleanup_safe = False
        raise
    finally:
        if cleanup_safe:
            shutil.rmtree(root)


def analyze(job, provider, codec, scratch):
    coverage, details = [], {"profile": PROFILE}
    if job.video is None:
        details["audio"] = "not_applicable"

    def finish(reasons=(), error=None):
        return Decision("flagged" if reasons else "retry" if error and error.retry else "unavailable" if error else "clean",
                        tuple(sorted(reasons)), tuple(coverage), error.code if error else None, details.copy())

    try:
        if not job.body.strip() and not job.images and job.video is None:
            raise AnalysisError("analysis_unavailable")
        if word_match(job.body, job.blocked_terms):
            return finish({"word_filter"})
        provider.require_enabled()
        reasons = provider.moderate(job.body, (), job.review_categories) if job.body.strip() else frozenset()
        coverage.append("text")
        if reasons:
            return finish(reasons)
        if job.images:
            # There are at most four attachments; a single bounded request
            # contains every sanitized JPEG. No thumbnail replaces an image.
            reasons = provider.moderate("", job.images, job.review_categories)
            coverage.append("images")
            if reasons:
                return finish(reasons)
        if job.video is not None:
            media = inspect_video(job.video, codec, scratch)
            for offset in range(0, len(media.frames), IMAGE_BATCH):
                batch = media.frames[offset:offset + IMAGE_BATCH]
                reasons = provider.moderate("", batch, job.review_categories)
                checked = offset + len(batch)
                details.update({"video_sample_interval_ms": 1000, "video_frame_count": checked,
                                "sample_timestamps_ms": list(media.timestamps[:checked])})
                if checked == len(media.frames):
                    coverage.append("video_frames")
                if reasons:
                    return finish(reasons)
            if media.audio_state in {"absent", "silent"}:
                details["audio"] = "silent"
                coverage.append("video_audio")
            else:
                transcript = provider.transcribe(media.audio)
                details["audio"] = "transcribed"
                if word_match(transcript, job.blocked_terms):
                    return finish({"word_filter"})
                reasons = provider.moderate(transcript, (), job.review_categories)
                coverage.append("video_audio")
                if reasons:
                    return finish(reasons)
        return finish()
    except AnalysisError as error:
        return finish(error=error)
    except (OSError, ValueError, TypeError, subprocess.SubprocessError):
        return finish(error=AnalysisError("analysis_unavailable"))


def safe_details(value):
    allowed = {"profile", "video_sample_interval_ms", "video_frame_count", "audio", "sample_timestamps_ms"}
    if not isinstance(value, dict) or not set(value).issubset(allowed) or value.get("profile") != PROFILE:
        raise WorkerError("Invalid details")
    if "audio" in value and value["audio"] not in {"not_applicable", "transcribed", "silent"}:
        raise WorkerError("Invalid audio details")
    if "video_sample_interval_ms" in value and (type(value["video_sample_interval_ms"]) is not int or value["video_sample_interval_ms"] != 1000):
        raise WorkerError("Invalid sampling details")
    if "video_frame_count" in value and not bounded_int(value["video_frame_count"], 1, MAX_FRAMES):
        raise WorkerError("Invalid frame details")
    if "sample_timestamps_ms" in value:
        points = value["sample_timestamps_ms"]
        if not isinstance(points, list) or not 1 <= len(points) <= MAX_FRAMES or len(points) != value.get("video_frame_count") or \
                any(not bounded_int(p, 0, 60000) for p in points) or any(b <= a for a, b in zip(points, points[1:])):
            raise WorkerError("Invalid timestamp details")
    return json.dumps(value, separators=(",", ":")).encode("utf-8").hex()


class Database:
    def __init__(self, service_file, pass_file):
        self.env = {"PATH": "/usr/bin:/bin", "LANG": "C", "PGSERVICEFILE": str(service_file),
                    "PGPASSFILE": str(pass_file), "PGCONNECT_TIMEOUT": "5", "PGOPTIONS": "-c statement_timeout=35000"}

    def query(self, sql):
        def limits():
            resource.setrlimit(resource.RLIMIT_FSIZE, (DB_LIMIT, DB_LIMIT))
            resource.setrlimit(resource.RLIMIT_CORE, (0, 0))

        with tempfile.TemporaryFile() as output:
            result = subprocess.run([PSQL, "-X", "-A", "-t", "-q", "-w", "-v", "ON_ERROR_STOP=1",
                                     "--dbname=service=lefteria_fan_moderation_worker"],
                                    input=sql.encode("ascii"), stdout=output, stderr=subprocess.DEVNULL,
                                    env=self.env, preexec_fn=limits, timeout=45, check=False)
            if result.returncode:
                raise WorkerError("Database unavailable")
            output.seek(0)
            raw = output.read(DB_LIMIT + 1)
        if len(raw) > DB_LIMIT:
            raise WorkerError("Database output limit")
        return raw.decode("utf-8", errors="strict").strip()

    def claim(self):
        raw = self.query("SELECT club.claim_fan_content_check()::text;")
        return strict_json(raw) if raw else None

    def finish(self, job, decision):
        strict_uuid(job.job_id)
        strict_uuid(job.lease)
        if decision.outcome not in {"clean", "flagged", "retry", "unavailable"} or \
                not set(decision.reasons).issubset(CATEGORIES | {"word_filter"}) or len(set(decision.reasons)) != len(decision.reasons) or \
                not set(decision.coverage).issubset(COVERAGE) or len(set(decision.coverage)) != len(decision.coverage) or \
                decision.error is not None and decision.error not in ERRORS or \
                decision.outcome == "flagged" and not decision.reasons or \
                decision.outcome != "flagged" and decision.reasons or \
                decision.outcome in {"clean", "flagged"} and decision.error is not None or \
                decision.outcome in {"retry", "unavailable"} and decision.error is None:
            raise WorkerError("Invalid decision")
        if decision.outcome == "clean":
            required = {"text"} | ({"images"} if job.images else set()) | ({"video_frames", "video_audio"} if job.video else set())
            audio_states = {"silent", "transcribed"} if job.video else {"not_applicable"}
            if set(decision.coverage) != required or decision.details.get("audio") not in audio_states or job.video and (
                    decision.details.get("video_sample_interval_ms") != 1000 or
                    not bounded_int(decision.details.get("video_frame_count"), 1, MAX_FRAMES)):
                raise WorkerError("Incomplete clean decision")
        def array(values):
            return "ARRAY[" + ",".join("'" + v + "'" for v in values) + "]::text[]"
        error = "NULL" if decision.error is None else "'" + decision.error + "'"
        details = "convert_from(decode('" + safe_details(decision.details) + "','hex'),'UTF8')::jsonb"
        sql = (f"SELECT club.finish_fan_content_check('{job.job_id}'::uuid,'{job.lease}'::uuid,'{decision.outcome}',"
               f"{array(decision.reasons)},{array(decision.coverage)},{error},{details});")
        state = self.query(sql)
        # A concurrent policy edit may requeue any otherwise valid completion.
        allowed = {decision.outcome, "retry", "discarded", "unavailable"}
        if decision.outcome == "retry":
            allowed.add("unavailable")
        if state not in allowed:
            raise WorkerError("Unknown committed outcome")
        return state


def run_once(database, provider, codec, scratch):
    value = database.claim()
    if value is None:
        return "idle"
    # Malformed claims never supply identities to a fabricated completion call.
    job = claim_payload(value)
    # The visual analyzer above remains available to isolated synthetic
    # codec tests only. Never send new visual media to a generic provider.
    details = {"profile": PROFILE, "audio": "not_applicable"}
    if job.images or job.video is not None or not job.body.strip():
        decision = Decision("unavailable", (), (), "analysis_unavailable", details)
    else:
        try:
            # Even a local literal match must complete the mandatory text
            # safety check before it may enter ordinary human approval.
            provider.require_enabled()
            reasons = set(provider.moderate(job.body, (), job.review_categories | {"sexual/minors"}))
            if word_match(job.body, job.blocked_terms):
                reasons.add("word_filter")
            decision = Decision("flagged" if reasons else "clean", tuple(sorted(reasons)), ("text",), None, details)
        except AnalysisError as error:
            decision = Decision("retry" if error.retry else "unavailable", (), (), error.code, details)
        except (OSError, ValueError, TypeError, subprocess.SubprocessError):
            decision = Decision("unavailable", (), (), "analysis_unavailable", details)
    # Keep completion outside analysis recovery. A lost commit receipt must not
    # cause a second outcome or repeat an external request on the same lease.
    return database.finish(job, decision)


def private_path(value, directory=False):
    path = Path(value)
    info = path.lstat()
    kind_ok = stat.S_ISDIR(info.st_mode) if directory else stat.S_ISREG(info.st_mode)
    if not path.is_absolute() or not kind_ok or info.st_uid != os.geteuid() or info.st_mode & 0o077 or info.st_nlink != 1 and not directory:
        raise WorkerError("Private worker path required")
    if any(c in str(path) for c in (":", "\n", "\r")):
        raise WorkerError("Invalid worker path")
    return path.resolve()


def check_scratch(scratch):
    if not os.path.ismount(scratch) or any(c.isspace() or c == "\\" for c in str(scratch)):
        raise WorkerError("Dedicated scratch mount required")
    entries = Path("/proc/self/mountinfo").read_text().splitlines()
    if not any(line.split(" - ", 1)[0].split()[4] == str(scratch) and line.split(" - ", 1)[1].split()[0] == "tmpfs" for line in entries):
        raise WorkerError("Scratch tmpfs required")
    fs = os.statvfs(scratch)
    if fs.f_blocks * fs.f_frsize > 256 * 1024 * 1024 or fs.f_bavail * fs.f_frsize < 96 * 1024 * 1024:
        raise WorkerError("Scratch capacity")


def main():
    os.umask(0o077)
    scratch = private_path(os.environ["FAN_MODERATION_SCRATCH"], directory=True)
    check_scratch(scratch)
    service = private_path(os.environ["FAN_MODERATION_PGSERVICEFILE"])
    password = private_path(os.environ["FAN_MODERATION_PGPASSFILE"])
    provider = Provider(os.environ.get("FAN_MODERATION_ENABLED") == "true", os.environ.get("FAN_MODERATION_API_KEY", ""))

    def codec(input_dir, output_dir):
        Codec(os.environ.get("FAN_MODERATION_IMAGE_ID", ""))(input_dir, output_dir)

    fd = os.open(scratch / ".worker.lock", os.O_CREAT | os.O_RDWR | os.O_NOFOLLOW | os.O_NONBLOCK, 0o600)
    with os.fdopen(fd, "rb") as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_uid != os.geteuid() or info.st_mode & 0o077:
            raise WorkerError("Invalid worker lock")
        fcntl.flock(lock.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        if any(path.name != ".worker.lock" for path in scratch.iterdir()):
            raise WorkerError("Abandoned scratch requires cleanup")
        state = run_once(Database(service, password), provider, codec, scratch)
        if state != "idle":
            print("Fan moderation job:", state)


if __name__ == "__main__":
    try:
        main()
    except (WorkerError, AnalysisError, OSError, KeyError, ValueError, TypeError, subprocess.SubprocessError):
        print("Fan moderation unavailable; uncommitted lease will expire", file=sys.stderr)
        sys.exit(1)
