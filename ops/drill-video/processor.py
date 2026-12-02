"""Offline, single-job MP4 processor. Not an HTTP service or database worker.

Production orchestration must provide one isolated container per job, no network,
no credentials, bounded mounts, CPU/memory/PID limits and a wall-clock deadline.
Only the fixed output manifest is a completion marker. Never publish raw input.
"""
import json
import math
import os
from pathlib import Path
import resource
import stat
import subprocess
import sys
import tempfile
from fractions import Fraction

INPUT_LIMIT = 50 * 1024 * 1024
OUTPUT_LIMIT = 25 * 1024 * 1024
THUMB_LIMIT = 1024 * 1024
PROBE_LIMIT = 256 * 1024
DURATION_LIMIT = 60
INPUT_FLAGS = [
    "-protocol_whitelist", "file,pipe", "-f", "mov", "-enable_drefs", "0",
    "-use_absolute_path", "0",
]


class InvalidVideo(Exception):
    pass


def regular_size(path, maximum):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or not 0 < info.st_size <= maximum:
        raise InvalidVideo("invalid_file")
    return info.st_size


def run(args, seconds, file_limit, stdout=subprocess.DEVNULL):
    # No shell, no request-derived arguments, no codec stderr in logs.
    def limits():
        resource.setrlimit(resource.RLIMIT_FSIZE, (file_limit, file_limit))
        resource.setrlimit(resource.RLIMIT_CPU, (seconds, seconds + 1))
        resource.setrlimit(resource.RLIMIT_CORE, (0, 0))

    result = subprocess.run(
        args, stdin=subprocess.DEVNULL, stdout=stdout, stderr=subprocess.DEVNULL,
        timeout=seconds, check=False, preexec_fn=limits,
        env={"PATH": "/usr/bin:/bin", "LANG": "C", "HOME": "/tmp"},
    )
    if result.returncode:
        raise InvalidVideo("codec_failed")


def probe(path):
    with tempfile.TemporaryFile() as output:
        run(["/usr/bin/ffprobe", "-v", "error", *INPUT_FLAGS,
             "-show_entries",
             "format=duration,format_name:stream=index,codec_type,width,height,avg_frame_rate,codec_name:stream_disposition=attached_pic",
             "-of", "json", str(path)], 15, PROBE_LIMIT, stdout=output)
        output.seek(0)
        data = output.read(PROBE_LIMIT + 1)
    if len(data) > PROBE_LIMIT:
        raise InvalidVideo("probe_too_large")
    return json.loads(data)


def inspect(data, encoded=False):
    """Treat all codec metadata as untrusted; reject missing/ambiguous streams."""
    try:
        fmt = data["format"]
        duration = float(fmt["duration"])
        streams = data["streams"]
        if not math.isfinite(duration) or not 0 < duration <= DURATION_LIMIT:
            raise InvalidVideo("duration")
        if "mp4" not in fmt["format_name"].split(","):
            raise InvalidVideo("container")
        if not isinstance(streams, list) or not 1 <= len(streams) <= 2:
            raise InvalidVideo("streams")
        video = [s for s in streams if s["codec_type"] == "video"]
        audio = [s for s in streams if s["codec_type"] == "audio"]
        if len(video) != 1 or len(audio) > 1 or len(video) + len(audio) != len(streams):
            raise InvalidVideo("streams")
        v = video[0]
        if v["disposition"]["attached_pic"] != 0:
            raise InvalidVideo("cover_art")
        w, h = v["width"], v["height"]
        if type(w) is not int or type(h) is not int or not (1 <= w <= 4096 and 1 <= h <= 4096 and w * h <= 16_000_000):
            raise InvalidVideo("dimensions")
        fps = Fraction(v["avg_frame_rate"])
        if not 0 < fps <= 60:
            raise InvalidVideo("frame_rate")
        if encoded and (max(w, h) > 1280 or fps > 30 or v["codec_name"] != "h264"
                        or any(s["codec_name"] != "aac" for s in audio)):
            raise InvalidVideo("encoded_format")
        return {"duration_seconds": round(duration, 3), "width": w, "height": h}
    except (KeyError, TypeError, ValueError, ZeroDivisionError, OverflowError) as error:
        raise InvalidVideo("invalid_metadata") from error


def process(source, output):
    regular_size(source, INPUT_LIMIT)
    if not output.is_dir() or output.is_symlink() or any(output.iterdir()):
        raise InvalidVideo("output_not_empty")
    initial = inspect(probe(source))
    with tempfile.TemporaryDirectory(prefix="encode-", dir=output) as temp:
        temp = Path(temp)
        video, thumb = temp / "video.mp4", temp / "thumbnail.jpg"
        run(["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-xerror",
             "-threads", "2", *INPUT_FLAGS, "-i", str(source),
             "-map", "0:v:0", "-map", "0:a:0?", "-sn", "-dn",
             "-map_metadata", "-1", "-map_chapters", "-1", "-filter_threads", "1",
             "-vf", "scale=w='min(1280,iw)':h='min(1280,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2,fps=30,setsar=1",
             "-c:v", "libx264", "-threads", "2", "-preset", "fast", "-crf", "24",
             "-pix_fmt", "yuv420p", "-maxrate", "2500k", "-bufsize", "5000k",
             "-c:a", "aac", "-b:a", "96k", "-ac", "2", "-ar", "44100",
             "-movflags", "+faststart", "-t", str(DURATION_LIMIT), "-f", "mp4", str(video)],
            120, OUTPUT_LIMIT)
        size = regular_size(video, OUTPUT_LIMIT)
        final = inspect(probe(video), encoded=True)
        if abs(final["duration_seconds"] - initial["duration_seconds"]) > 0.5:
            raise InvalidVideo("truncated_output")
        run(["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-xerror",
             "-threads", "2", *INPUT_FLAGS, "-i", str(video), "-map", "0:v:0",
             "-map_metadata", "-1", "-map_chapters", "-1", "-an",
             "-filter_threads", "1", "-vf",
             "scale=w='min(640,iw)':h='min(640,ih)':force_original_aspect_ratio=decrease",
             "-frames:v", "1", "-c:v", "mjpeg", "-threads", "1", "-q:v", "3",
             "-f", "image2", str(thumb)], 15, THUMB_LIMIT)
        thumbnail_size = regular_size(thumb, THUMB_LIMIT)
        with thumb.open("rb") as f:
            if f.read(2) != b"\xff\xd8":
                raise InvalidVideo("thumbnail")
            f.seek(-2, os.SEEK_END)
            if f.read() != b"\xff\xd9":
                raise InvalidVideo("thumbnail")
        manifest = {"schema": 1, **final, "video_bytes": size, "thumbnail_bytes": thumbnail_size}
        (temp / "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
        # Commit marker last. A failed/interrupted job is never complete.
        for name in ("video.mp4", "thumbnail.jpg", "manifest.json"):
            (temp / name).rename(output / name)
    return manifest


def self_test():
    with tempfile.TemporaryDirectory(prefix="drill-video-test-") as base:
        base = Path(base)
        source = base / "source.mp4"
        run(["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-f", "lavfi",
             "-i", "testsrc2=size=160x120:rate=24", "-t", "1", "-c:v", "libx264",
             "-threads", "1", "-pix_fmt", "yuv420p", str(source)], 15, INPUT_LIMIT)
        output = base / "output"
        output.mkdir()
        result = process(source, output)
        assert result["width"] == 160 and result["height"] == 120
        assert 0.5 < result["duration_seconds"] <= 1.5
        assert set(p.name for p in output.iterdir()) == {"video.mp4", "thumbnail.jpg", "manifest.json"}
        assert json.loads((output / "manifest.json").read_text()) == result
        malformed = base / "bad.mp4"
        malformed.write_bytes(b"not an mp4")
        bad = base / "bad-output"
        bad.mkdir()
        try:
            process(malformed, bad)
        except InvalidVideo:
            assert not (bad / "manifest.json").exists()
        else:
            raise AssertionError("malformed video accepted")
        # Independently pin metadata bounds and unsupported stream types.
        valid = probe(source)
        for key, value in (("width", 4097), ("avg_frame_rate", "1000/1"),
                           ("disposition", {"attached_pic": 1})):
            candidate = json.loads(json.dumps(valid))
            candidate["streams"][0][key] = value
            try:
                inspect(candidate)
            except InvalidVideo:
                pass
            else:
                raise AssertionError("unsafe metadata accepted")
        print("PASS offline drill MP4 transcode and rejection checks")


if __name__ == "__main__":
    try:
        if sys.argv[1:] == ["--self-test"]:
            self_test()
        elif len(sys.argv) == 1:
            process(Path("/input/source.mp4"), Path("/output"))
        else:
            raise InvalidVideo("invalid_invocation")
    except (InvalidVideo, OSError, subprocess.SubprocessError, ValueError, TypeError):
        print("Drill video processing rejected or unavailable", file=sys.stderr)
        sys.exit(1)
