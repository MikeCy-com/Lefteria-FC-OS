"""One offline fan-video transcode inside the existing rootless media boundary.

No network, database, provider credentials or user-controlled command arguments.
Only a final manifest marks success. Sources are never served as published media.
The host orchestrator supplies the fixed input paths and an empty bounded output.
"""
import json
import math
import os
from pathlib import Path
import re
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
WEBM_PROBE_LIMIT = 1024 * 1024
DURATION_LIMIT = 60
UHD = ((3840, 2160), (2160, 3840))
CONTENT_TYPES = frozenset({"video/mp4", "video/quicktime", "video/webm"})


class InvalidVideo(Exception):
    pass


def regular_size(path, maximum):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or not 0 < info.st_size <= maximum:
        raise InvalidVideo("invalid_file")
    return info.st_size


def input_flags(content_type):
    if content_type not in CONTENT_TYPES:
        raise InvalidVideo("content_type")
    base = ["-protocol_whitelist", "file,pipe", "-probesize", "8388608", "-analyzeduration", "15000000"]
    if content_type == "video/webm":
        return base + ["-f", "matroska"]
    return base + ["-f", "mov", "-enable_drefs", "0", "-use_absolute_path", "0"]


def run(args, seconds, file_limit, stdout=subprocess.DEVNULL):
    def limits():
        resource.setrlimit(resource.RLIMIT_FSIZE, (file_limit, file_limit))
        resource.setrlimit(resource.RLIMIT_CPU, (seconds, seconds + 1))
        resource.setrlimit(resource.RLIMIT_CORE, (0, 0))

    result = subprocess.run(args, stdin=subprocess.DEVNULL, stdout=stdout,
                            stderr=subprocess.DEVNULL, timeout=seconds,
                            check=False, preexec_fn=limits,
                            env={"PATH": "/usr/bin:/bin", "LANG": "C", "HOME": "/tmp"})
    if result.returncode:
        raise InvalidVideo("codec_failed")


def probe(path, content_type="video/mp4"):
    # Browser WebM often has no average rate. Gather packet timestamps in this
    # same bounded probe; r_frame_rate is only a guessed timestamp base.
    webm = content_type == "video/webm"
    limit = WEBM_PROBE_LIMIT if webm else PROBE_LIMIT
    entries = "format=duration,format_name:stream=index,codec_type,width,height,avg_frame_rate,r_frame_rate,codec_name:stream_disposition=attached_pic"
    if webm:
        entries += ":packet=stream_index,pts_time"
    with tempfile.TemporaryFile() as output:
        run(["/usr/bin/ffprobe", "-v", "error", *input_flags(content_type),
             "-show_entries", entries,
             "-of", "json", str(path)], 15, limit, stdout=output)
        output.seek(0)
        data = output.read(limit + 1)
    if len(data) > limit:
        raise InvalidVideo("probe_too_large")
    return json.loads(data)


def measured_webm_packet_rate(data, video_index):
    """Bound the packet average when browser WebM omits its average frame rate.

    This is not a per-instant decoded-frame guarantee. The byte, CPU, wall-time
    and output bounds remain authoritative, including for packed video frames.
    """
    packets = data.get("packets")
    if type(video_index) is not int or video_index < 0 or not isinstance(packets, list):
        raise InvalidVideo("packet_rate")
    times = []
    try:
        for packet in packets:
            if not isinstance(packet, dict) or type(packet.get("stream_index")) is not int:
                raise InvalidVideo("packet_rate")
            if packet["stream_index"] != video_index:
                continue
            raw = packet.get("pts_time")
            if not isinstance(raw, str) or not re.fullmatch(r"[0-9]{1,12}(?:\.[0-9]{1,9})?", raw):
                raise InvalidVideo("packet_rate")
            point = Fraction(raw)
            if point < 0 or (times and point <= times[-1]):
                raise InvalidVideo("packet_rate")
            times.append(point)
            if len(times) > 60 * (DURATION_LIMIT + 1):
                raise InvalidVideo("packet_count")
        if len(times) < 2:
            raise InvalidVideo("packet_rate")
        span = times[-1] - times[0]
        if span > DURATION_LIMIT + 1:
            raise InvalidVideo("duration")
        # A single millisecond covers rounded interval endpoints, never one
        # tolerance per packet. Known average rates keep their exact limit.
        if len(times) - 1 > 60 * (span + Fraction(1, 1000)):
            raise InvalidVideo("frame_rate")
        return Fraction(len(times) - 1, 1) / span
    except (TypeError, ValueError, ZeroDivisionError, OverflowError) as error:
        raise InvalidVideo("packet_rate") from error


def inspect(data, encoded=False, content_type="video/mp4", *, uhd=False):
    """Unknown-duration browser WebM is checked after bounded full decoding.

    A 61-second sentinel makes a source over 60 seconds fail, rather than silently
    truncating and approving its first minute. Encoded output always has duration.
    """
    try:
        fmt, streams = data["format"], data["streams"]
        formats = set(fmt["format_name"].split(","))
        if content_type not in CONTENT_TYPES:
            raise InvalidVideo("content_type")
        webm = not encoded and content_type == "video/webm"
        if (webm and not {"matroska", "webm"}.issubset(formats)) or (not webm and "mp4" not in formats):
            raise InvalidVideo("container")
        raw_duration = fmt.get("duration")
        duration = None if raw_duration in (None, "N/A") and webm else float(raw_duration)
        if duration is not None and (not math.isfinite(duration) or not 0 < duration <= DURATION_LIMIT):
            raise InvalidVideo("duration")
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
        if type(w) is not int or type(h) is not int or not (2 <= w <= 4096 and 2 <= h <= 4096 and w * h <= 16_000_000):
            raise InvalidVideo("dimensions")
        rate = v.get("avg_frame_rate")
        unknown_webm_rate = webm and rate in (None, "0/0", "0/1")
        if not unknown_webm_rate and (not isinstance(rate, str) or not re.fullmatch(r"[0-9]{1,10}/[0-9]{1,10}", rate)):
            raise InvalidVideo("frame_rate")
        fps = None if unknown_webm_rate else Fraction(rate)
        if fps is not None and not 0 < fps <= 60:
            raise InvalidVideo("frame_rate")
        if webm and (v["codec_name"] not in {"vp8", "vp9", "av1"}
                     or any(s["codec_name"] not in {"opus", "vorbis"} for s in audio)):
            raise InvalidVideo("webm_codecs")
        if unknown_webm_rate:
            measured_webm_packet_rate(data, v["index"])
        # Match the requested output tier exactly. A smaller source can never
        # qualify for UHD, even if it is portrait or carries rotation metadata.
        size_ok = ((w, h) in UHD and duration is not None and duration <= 10.1) if uhd else max(w, h) <= 1920
        if encoded and (not size_ok or fps is None or fps > 30 or v["codec_name"] != "h264"
                        or any(s["codec_name"] != "aac" for s in audio)):
            raise InvalidVideo("encoded_format")
        return {"duration_seconds": round(duration, 3) if duration is not None else None,
                "width": w, "height": h}
    except (KeyError, TypeError, ValueError, ZeroDivisionError, OverflowError) as error:
        raise InvalidVideo("invalid_metadata") from error


def process(source, output, content_type, *, uhd=False):
    regular_size(source, INPUT_LIMIT)
    if not output.is_dir() or output.is_symlink() or any(output.iterdir()):
        raise InvalidVideo("output_not_empty")
    flags = input_flags(content_type)
    with source.open("rb") as stream:
        header = stream.read(12)
    if content_type == "video/webm":
        if header[:4] != b"\x1a\x45\xdf\xa3":
            raise InvalidVideo("container_envelope")
    elif len(header) < 12 or header[4:8] != b"ftyp":
        raise InvalidVideo("container_envelope")
    initial = inspect(probe(source, content_type), content_type=content_type)
    preserve = (uhd is True and (initial["width"], initial["height"]) in UHD and
                initial["duration_seconds"] is not None and initial["duration_seconds"] <= 10)
    # Limit decoder and lookahead buffers for the existing 512 MiB codec sandbox.
    threads = "1" if preserve else "2"
    if preserve:
        filters = "fps=30,setsar=1"
        options = ["-preset", "veryfast", "-tune", "zerolatency", "-refs", "1",
                   "-crf", "17", "-maxrate", "16000k", "-bufsize", "12000k"]
    else:
        filters = ("scale=w='min(1920,iw)':h='min(1920,ih)':"
                   "force_original_aspect_ratio=decrease:force_divisible_by=2,fps=30,setsar=1")
        options = ["-preset", "fast", "-crf", "20", "-maxrate", "3000k", "-bufsize", "6000k"]
    with tempfile.TemporaryDirectory(prefix="encode-", dir=output) as temp:
        temp = Path(temp)
        video, thumb = temp / "video.mp4", temp / "thumbnail.jpg"
        run(["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-xerror", "-threads", threads,
             *flags, "-i", str(source), "-map", "0:v:0", "-map", "0:a:0?", "-sn", "-dn",
             "-map_metadata", "-1", "-map_chapters", "-1", "-filter_threads", "1",
             "-vf", filters, "-c:v", "libx264", "-threads", threads, *options, "-pix_fmt", "yuv420p",
             "-c:a", "aac", "-b:a", "128k", "-ac", "2", "-ar", "48000",
             "-movflags", "+faststart", "-t", str(11 if preserve else DURATION_LIMIT + 1), "-f", "mp4", str(video)],
            120, OUTPUT_LIMIT)
        size = regular_size(video, OUTPUT_LIMIT)
        final = inspect(probe(video), encoded=True, uhd=preserve)
        if initial["duration_seconds"] is not None and abs(final["duration_seconds"] - initial["duration_seconds"]) > 0.5:
            raise InvalidVideo("truncated_output")
        run(["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-xerror", "-threads", threads,
             *input_flags("video/mp4"), "-i", str(video), "-map", "0:v:0",
             "-map_metadata", "-1", "-map_chapters", "-1", "-an", "-filter_threads", "1",
             "-vf", "scale=w='min(640,iw)':h='min(640,ih)':force_original_aspect_ratio=decrease",
             "-frames:v", "1", "-c:v", "mjpeg", "-threads", "1", "-q:v", "3",
             "-f", "image2", str(thumb)], 15, THUMB_LIMIT)
        thumbnail_size = regular_size(thumb, THUMB_LIMIT)
        with thumb.open("rb") as stream:
            if stream.read(2) != b"\xff\xd8":
                raise InvalidVideo("thumbnail")
            stream.seek(-2, os.SEEK_END)
            if stream.read() != b"\xff\xd9":
                raise InvalidVideo("thumbnail")
        manifest = {"schema": 1, **final, "video_bytes": size, "thumbnail_bytes": thumbnail_size}
        (temp / "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
        for name in ("video.mp4", "thumbnail.jpg", "manifest.json"):
            (temp / name).rename(output / name)
    return manifest


def main():
    if len(sys.argv) != 1:
        raise InvalidVideo("invalid_invocation")
    metadata_path = Path("/input/source.json")
    regular_size(metadata_path, 128)
    metadata = json.loads(metadata_path.read_text())
    if not isinstance(metadata, dict) or not (
            set(metadata) == {"content_type"} or
            (set(metadata) == {"content_type", "uhd"} and metadata["uhd"] is True)):
        raise InvalidVideo("invalid_input_metadata")
    process(Path("/input/source.media"), Path("/output"), metadata["content_type"], uhd=metadata.get("uhd", False))


if __name__ == "__main__":
    try:
        main()
    except (InvalidVideo, ValueError, TypeError):
        print("Fan video rejected", file=sys.stderr)
        sys.exit(2)
    except (OSError, subprocess.SubprocessError):
        print("Fan video processor unavailable", file=sys.stderr)
        sys.exit(1)
