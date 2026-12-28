"""Offline extraction from the already-sanitized fan MP4, in a rootless sandbox.

No database, provider key, network, shell, or request-controlled paths. The final
manifest is emitted only after the complete decoded frame/audio checks succeed.
"""
import json
import math
import os
from pathlib import Path
import re
import resource
import selectors
import stat
import struct
import subprocess
import sys
import tempfile
import time
import wave
from fractions import Fraction

VIDEO_LIMIT = 25 * 1024 * 1024
FRAME_LIMIT = 1024 * 1024
AUDIO_LIMIT = 2 * 1024 * 1024
PROBE_LIMIT = 256 * 1024
PROFILE = "fan-content-v1"


class InvalidMedia(Exception):
    pass


def size(path, maximum):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or not 0 < info.st_size <= maximum:
        raise InvalidMedia("invalid_file")
    return info.st_size


def flags():
    return ["-protocol_whitelist", "file,pipe", "-probesize", "8388608", "-analyzeduration", "15000000",
            "-f", "mov", "-enable_drefs", "0", "-use_absolute_path", "0", "-err_detect", "explode"]


def run(args, seconds, file_limit, stdout=subprocess.DEVNULL):
    def limits():
        resource.setrlimit(resource.RLIMIT_FSIZE, (file_limit, file_limit))
        resource.setrlimit(resource.RLIMIT_CPU, (seconds, seconds + 1))
        resource.setrlimit(resource.RLIMIT_CORE, (0, 0))

    result = subprocess.run(args, stdin=subprocess.DEVNULL, stdout=stdout, stderr=subprocess.DEVNULL,
                            check=False, timeout=seconds, preexec_fn=limits,
                            env={"PATH": "/usr/bin:/bin", "LANG": "C"})
    if result.returncode:
        raise InvalidMedia("decode_failed")


def probe(path, frames=False):
    args = ["/usr/bin/ffprobe", "-v", "error", *flags()]
    if frames:
        args += ["-select_streams", "v:0", "-show_frames", "-show_entries", "frame=best_effort_timestamp_time"]
    else:
        args += ["-show_entries", "format=duration,format_name:stream=index,codec_type,codec_name,width,height,avg_frame_rate,nb_frames,duration,start_time,channels,sample_rate:stream_disposition=attached_pic"]
    with tempfile.TemporaryFile() as output:
        run([*args, "-of", "json", str(path)], 45 if frames else 15, PROBE_LIMIT, stdout=output)
        output.seek(0)
        raw = output.read(PROBE_LIMIT + 1)
    if len(raw) > PROBE_LIMIT:
        raise InvalidMedia("probe_limit")
    return json.loads(raw)


def number(value):
    if not isinstance(value, str) or not re.fullmatch(r"[0-9]{1,6}(?:\.[0-9]{1,9})?", value):
        raise InvalidMedia("metadata_number")
    result = float(value)
    if not math.isfinite(result):
        raise InvalidMedia("metadata_number")
    return result


def metadata(value):
    try:
        fmt, streams = value["format"], value["streams"]
        duration = number(fmt["duration"])
        if "mp4" not in fmt["format_name"].split(",") or not 0 < duration <= 60 or \
                not isinstance(streams, list) or not 1 <= len(streams) <= 2:
            raise InvalidMedia("container")
        videos = [item for item in streams if item["codec_type"] == "video"]
        audios = [item for item in streams if item["codec_type"] == "audio"]
        if len(videos) != 1 or len(audios) > 1 or len(videos) + len(audios) != len(streams):
            raise InvalidMedia("streams")
        video = videos[0]
        rate = video["avg_frame_rate"]
        width, height = video["width"], video["height"]
        if type(width) is not int or type(height) is not int:
            raise InvalidMedia("video_format")
        uhd = (width, height) in ((3840, 2160), (2160, 3840)) and duration <= 10.1
        if video["codec_name"] != "h264" or video["disposition"]["attached_pic"] != 0 or \
                not (uhd or (2 <= width <= 1920 and 2 <= height <= 1920)) or \
                not isinstance(rate, str) or not re.fullmatch(r"[0-9]{1,8}/[0-9]{1,8}", rate) or not 0 < Fraction(rate) <= 30:
            raise InvalidMedia("video_format")
        count = video["nb_frames"]
        if not isinstance(count, str) or not count.isascii() or not count.isdecimal() or not 1 <= int(count) <= (304 if uhd else 1801):
            raise InvalidMedia("frame_count")
        audio_ms, audio_start_ms, audio_channels, audio_rate = None, None, None, None
        if audios:
            audio = audios[0]
            audio_duration, audio_start = number(audio["duration"]), number(audio["start_time"])
            audio_channels, audio_rate = audio["channels"], audio["sample_rate"]
            if audio["codec_name"] != "aac" or not 0 < audio_duration <= 60 or not 0 <= audio_start < 60 or audio_duration + audio_start > duration + 0.1 or \
                    type(audio_channels) is not int or not 1 <= audio_channels <= 2 or not isinstance(audio_rate, str) or \
                    not re.fullmatch(r"[0-9]{4,5}", audio_rate) or not 8000 <= int(audio_rate) <= 48000:
                raise InvalidMedia("audio_format")
            audio_rate = int(audio_rate)
            audio_ms, audio_start_ms = round(audio_duration * 1000), round(audio_start * 1000)
        return {"duration_ms": round(duration * 1000), "frame_count": int(count),
                "audio_duration_ms": audio_ms, "audio_start_ms": audio_start_ms,
                "audio_channels": audio_channels, "audio_sample_rate": audio_rate}
    except (KeyError, TypeError, ValueError, ZeroDivisionError, OverflowError) as error:
        raise InvalidMedia("metadata") from error


def timestamps(value, info):
    try:
        frames = value["frames"]
        if not isinstance(frames, list) or len(frames) != info["frame_count"]:
            raise InvalidMedia("incomplete_frames")
        points = [round(number(item["best_effort_timestamp_time"]) * 1000) for item in frames]
        if not points or points[0] > 34 or any(point < 0 or point >= info["duration_ms"] for point in points) or \
                any(b <= a or b - a > 1000 for a, b in zip(points, points[1:])) or info["duration_ms"] - points[-1] > 100:
            raise InvalidMedia("incomplete_timeline")
        return points
    except (KeyError, TypeError, ValueError) as error:
        raise InvalidMedia("frame_timestamps") from error


def samples(points):
    result, next_ms = [], 0
    for index, timestamp in enumerate(points):
        if timestamp >= next_ms:
            result.append(index)
            next_ms += 1000
    if points and (not result or result[-1] != len(points) - 1):
        result.append(len(points) - 1)
    if not 1 <= len(result) <= 61:
        raise InvalidMedia("sample_count")
    return result


def float_samples_silent(raw):
    if len(raw) % 4:
        raise InvalidMedia("audio_samples")
    silent = True
    for (sample,) in struct.iter_unpack("<f", raw):
        if not math.isfinite(sample):
            raise InvalidMedia("audio_samples")
        if sample != 0.0:  # Both IEEE positive and negative zero are silence.
            silent = False
    return silent


def source_audio_silent(source, info):
    """Scan every original channel at its native rate, without persisting PCM."""
    args = ["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-xerror", "-threads", "2", *flags(),
            "-i", str(source), "-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1",
            "-c:a", "pcm_f32le", "-f", "f32le", "pipe:1"]
    frame_bytes = info["audio_channels"] * 4
    rate = info["audio_sample_rate"]
    maximum = ((info["audio_duration_ms"] + 120) * rate // 1000 + 1) * frame_bytes

    def limits():
        resource.setrlimit(resource.RLIMIT_FSIZE, (0, 0))
        resource.setrlimit(resource.RLIMIT_CPU, (15, 16))
        resource.setrlimit(resource.RLIMIT_CORE, (0, 0))

    deadline = time.monotonic() + 15
    with subprocess.Popen(args, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                          preexec_fn=limits, env={"PATH": "/usr/bin:/bin", "LANG": "C"}) as process:
        try:
            total, pending, silent = 0, b"", True
            with selectors.DefaultSelector() as selector:
                selector.register(process.stdout, selectors.EVENT_READ)
                while True:
                    remaining = deadline - time.monotonic()
                    if remaining <= 0 or not selector.select(remaining):
                        raise subprocess.TimeoutExpired(args, 15)
                    chunk = os.read(process.stdout.fileno(), 65536)
                    if not chunk:
                        break
                    total += len(chunk)
                    if total > maximum:
                        raise InvalidMedia("audio_limit")
                    chunk = pending + chunk
                    complete = len(chunk) - len(chunk) % 4
                    chunk_silent = float_samples_silent(chunk[:complete])
                    silent = silent and chunk_silent
                    pending = chunk[complete:]
            remaining = deadline - time.monotonic()
            if remaining <= 0:
                raise subprocess.TimeoutExpired(args, 15)
            if process.wait(timeout=remaining):
                raise InvalidMedia("audio_decode_failed")
            if pending or not total or total % frame_bytes or \
                    abs(round(total / frame_bytes * 1000 / rate) - info["audio_duration_ms"]) > 120:
                raise InvalidMedia("incomplete_audio")
            return silent
        finally:
            if process.poll() is None:
                process.kill()
            process.wait()


def audio_result(path, expected_ms, source_silent):
    audio_size = size(path, AUDIO_LIMIT)
    with wave.open(str(path), "rb") as audio:
        if audio.getnchannels() != 1 or audio.getsampwidth() != 2 or audio.getframerate() != 16000 or audio.getcomptype() != "NONE":
            raise InvalidMedia("audio_output")
        frames = audio.getnframes()
        pcm = audio.readframes(frames + 1)
    duration = round(frames * 1000 / 16000)
    if len(pcm) != frames * 2 or not 0 < duration <= 60000 or abs(duration - expected_ms) > 120:
        raise InvalidMedia("incomplete_audio")
    return {"state": "present" if any(pcm) else "silent", "bytes": audio_size, "duration_ms": duration,
            "source_silent": source_silent}


def extract(source, output):
    source_size = size(source, VIDEO_LIMIT)
    if not output.is_dir() or output.is_symlink() or any(output.iterdir()):
        raise InvalidMedia("output_not_empty")
    with source.open("rb") as file:
        header = file.read(12)
    if len(header) != 12 or header[4:8] != b"ftyp":
        raise InvalidMedia("container")
    info = metadata(probe(source))
    points = timestamps(probe(source, frames=True), info)
    selected = samples(points)
    source_silent = None if info["audio_duration_ms"] is None else source_audio_silent(source, info)
    with tempfile.TemporaryDirectory(prefix="extract-", dir=output) as temp:
        temp = Path(temp)
        selection = "+".join("eq(n," + str(index) + ")" for index in selected)
        args = ["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-xerror", "-threads", "2", *flags(),
                "-i", str(source), "-map", "0:v:0", "-an", "-sn", "-dn", "-map_metadata", "-1",
                "-filter_threads", "1", "-vf", "select='" + selection + "',scale=w='min(640,iw)':h='min(640,ih)':force_original_aspect_ratio=decrease",
                "-fps_mode", "passthrough", "-c:v", "mjpeg", "-threads", "1", "-q:v", "4", "-start_number", "0",
                "-f", "image2", str(temp / "frame-%03d.jpg")]
        if info["audio_duration_ms"] is not None:
            args += ["-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1", "-c:a", "pcm_s16le", "-ac", "1", "-ar", "16000",
                     "-f", "wav", str(temp / "audio.wav")]
        run(args, 75, AUDIO_LIMIT)
        frames = []
        expected_names = {f"frame-{i:03d}.jpg" for i in range(len(selected))}
        if info["audio_duration_ms"] is not None:
            expected_names.add("audio.wav")
        if {p.name for p in temp.iterdir()} != expected_names:
            raise InvalidMedia("incomplete_output")
        for index, selected_index in enumerate(selected):
            name = f"frame-{index:03d}.jpg"
            length = size(temp / name, FRAME_LIMIT)
            with (temp / name).open("rb") as file:
                if file.read(2) != b"\xff\xd8":
                    raise InvalidMedia("frame_format")
                file.seek(-2, 2)
                if file.read() != b"\xff\xd9":
                    raise InvalidMedia("frame_format")
            frames.append({"name": name, "timestamp_ms": points[selected_index], "bytes": length})
        audio = {"state": "absent"} if info["audio_duration_ms"] is None else audio_result(temp / "audio.wav", info["audio_duration_ms"], source_silent)
        manifest = {"schema": 1, "profile": PROFILE, "duration_ms": info["duration_ms"], "source_bytes": source_size,
                    "sample_interval_ms": 1000, "decoded_timestamps_ms": points, "frames": frames, "audio": audio,
                    "audio_source_duration_ms": info["audio_duration_ms"], "audio_source_start_ms": info["audio_start_ms"]}
        (temp / "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
        size(temp / "manifest.json", 32768)
        for path in temp.iterdir():
            path.rename(output / path.name)
    return manifest


def main():
    if len(sys.argv) != 1:
        raise InvalidMedia("invalid_invocation")
    extract(Path("/input/video.mp4"), Path("/output"))


if __name__ == "__main__":
    try:
        main()
    except (InvalidMedia, ValueError, TypeError, wave.Error):
        print("Fan moderation media unavailable", file=sys.stderr)
        sys.exit(2)
    except (OSError, subprocess.SubprocessError):
        print("Fan moderation extractor unavailable", file=sys.stderr)
        sys.exit(1)
