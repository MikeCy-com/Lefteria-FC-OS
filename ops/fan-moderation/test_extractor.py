"""Synthetic-only codec checks. No external files, credentials or provider calls."""
import copy
import json
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import wave

import extractor


def generate_fixture(source, audio=None):
    args = ["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-threads", "1", "-f", "lavfi", "-i", "color=c=blue:s=64x64:r=30"]
    stereo = audio in {"stereo_silent", "stereo_tone", "antiphase"}
    if audio:
        sound = "anullsrc=r=16000:cl=mono" if audio == "silent" else "sine=frequency=440:sample_rate=16000"
        if stereo:
            sound = "anullsrc=r=48000:cl=stereo" if audio == "stereo_silent" else \
                    "aevalsrc=0.1*sin(2*PI*440*t)|" + ("-" if audio == "antiphase" else "") + "0.1*sin(2*PI*440*t):s=48000:d=2.1:c=stereo"
        args += ["-f", "lavfi", "-i", sound]
    args += ["-t", "2.1", "-c:v", "libx264", "-threads", "1", "-pix_fmt", "yuv420p"]
    if audio:
        args += ["-c:a", "aac", "-ar", "48000" if stereo else "16000", "-ac", "2" if stereo else "1"]
        if audio == "antiphase":
            args += ["-b:a", "128k", "-aac_ms", "1", "-aac_pns", "0", "-aac_is", "0"]
    args += ["-movflags", "+faststart", str(source)]
    subprocess.run(args, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE,
                   env={"PATH": "/usr/bin:/bin", "LANG": "C"}, timeout=15, check=True)


def metadata(audio=False):
    streams = [{"index": 0, "codec_type": "video", "codec_name": "h264", "width": 64, "height": 64,
                "avg_frame_rate": "30/1", "nb_frames": "60", "duration": "2.000000", "start_time": "0.000000",
                "disposition": {"attached_pic": 0}}]
    if audio:
        streams.append({"index": 1, "codec_type": "audio", "codec_name": "aac", "duration": "2.000000", "start_time": "0.000000",
                        "channels": 1, "sample_rate": "16000"})
    return {"format": {"format_name": "mov,mp4,m4a,3gp,3g2,mj2", "duration": "2.000000"}, "streams": streams}


class ExtractionPolicy(unittest.TestCase):
    def test_native_uhd_preserves_ordinary_moderation_bounds(self):
        for width, height in ((3840, 2160), (2160, 3840)):
            meta = metadata(True)
            meta["streams"][0].update(width=width, height=height)
            self.assertEqual(extractor.metadata(meta)["audio_duration_ms"], 2000)
            for stream, field, value in ((0, "width", 1921), (0, "height", 3840.0),
                                         (0, "nb_frames", "305"), (None, "duration", "10.101")):
                data = metadata(True)
                data["streams"][0].update(width=width, height=height)
                (data["format"] if stream is None else data["streams"][stream])[field] = value
                with self.assertRaises(extractor.InvalidMedia):
                    extractor.metadata(data)

    def test_metadata_requires_processed_codec_bounded_duration_and_streams(self):
        self.assertEqual(extractor.metadata(metadata(True))["audio_duration_ms"], 2000)
        mutations = [lambda x: x["format"].update(duration="61"),
                     lambda x: x["streams"][0].update(codec_name="rawvideo"),
                     lambda x: x["streams"][0].update(avg_frame_rate="120/1"),
                     lambda x: x["streams"][0].update(width=10000),
                     lambda x: x["streams"][0].update(nb_frames="9999999"),
                     lambda x: x["streams"].append({"codec_type": "subtitle"}),
                     lambda x: x["streams"][1].update(duration="59"),
                     lambda x: x["streams"][1].update(channels=6),
                     lambda x: x["streams"][1].update(sample_rate="192000")]
        for mutate in mutations:
            value = metadata(True); mutate(value)
            with self.subTest(value=value), self.assertRaises(extractor.InvalidMedia):
                extractor.metadata(value)

    def test_full_frame_trace_and_start_end_samples(self):
        for duration in (34, 1000, 1034, 2000, 60000):
            points = [round(index * 1000 / 30) for index in range(round(duration * 30 / 1000))]
            selected = extractor.samples(points)
            self.assertEqual(selected[0], 0)
            self.assertEqual(selected[-1], len(points) - 1)
            self.assertLessEqual(len(selected), 61)
        self.assertEqual(len(extractor.samples(list(range(0, 60000, 33)))) <= 61, True)

    def test_partial_frames_and_missing_tail_fail(self):
        info = extractor.metadata(metadata())
        frames = {"frames": [{"best_effort_timestamp_time": f"{i / 30:.6f}"} for i in range(60)]}
        self.assertEqual(len(extractor.timestamps(frames, info)), 60)
        bad = copy.deepcopy(frames); bad["frames"].pop()
        with self.assertRaises(extractor.InvalidMedia):
            extractor.timestamps(bad, info)
        bad = copy.deepcopy(frames); bad["frames"][-1]["best_effort_timestamp_time"] = "1.000000"
        with self.assertRaises(extractor.InvalidMedia):
            extractor.timestamps(bad, info)

    def test_protocol_and_demuxer_are_fixed(self):
        args = extractor.flags()
        self.assertEqual(args[args.index("-protocol_whitelist") + 1], "file,pipe")
        self.assertEqual(args[args.index("-f") + 1], "mov")
        self.assertEqual(args[args.index("-enable_drefs") + 1], "0")
        self.assertEqual(args[args.index("-use_absolute_path") + 1], "0")

    def test_float_silence_handles_signed_zero_and_rejects_nonfinite_or_partial_samples(self):
        self.assertTrue(extractor.float_samples_silent(struct.pack("<ff", 0.0, -0.0)))
        self.assertFalse(extractor.float_samples_silent(struct.pack("<ff", 0.0, 0.0000001)))
        for raw in (struct.pack("<f", float("nan")), struct.pack("<f", float("inf")),
                    struct.pack("<f", float("-inf")), b"\x00\x00\x00"):
            with self.subTest(raw=raw), self.assertRaises(extractor.InvalidMedia):
                extractor.float_samples_silent(raw)


@unittest.skipUnless(shutil.which("ffmpeg") and shutil.which("ffprobe"), "ffmpeg/ffprobe unavailable")
class RealSyntheticExtraction(unittest.TestCase):
    def test_actual_mp4_all_sample_frames_and_audio_modes(self):
        for audio in (None, "silent", "tone", "stereo_silent", "stereo_tone"):
            with self.subTest(audio=audio), tempfile.TemporaryDirectory() as temp:
                root = Path(temp)
                source, output = root / "video.mp4", root / "output"
                output.mkdir()
                generate_fixture(source, audio)
                manifest = extractor.extract(source, output)
                self.assertEqual(manifest["frames"][0]["timestamp_ms"], 0)
                self.assertGreater(manifest["frames"][-1]["timestamp_ms"], 2000)
                self.assertEqual(len(manifest["frames"]), 4)
                silent = audio in {"silent", "stereo_silent"}
                self.assertEqual(manifest["audio"]["state"], "absent" if audio is None else "silent" if silent else "present")
                if audio:
                    self.assertTrue((output / "audio.wav").read_bytes().startswith(b"RIFF"))
                    self.assertIs(manifest["audio"]["source_silent"], silent)
                self.assertEqual(json.loads((output / "manifest.json").read_text())["profile"], "fan-content-v1")

    def test_antiphase_stereo_has_audible_source_channels_despite_silent_mono(self):
        with tempfile.TemporaryDirectory() as temp:
            source, output = Path(temp) / "video.mp4", Path(temp) / "output"
            output.mkdir()
            generate_fixture(source, "antiphase")
            manifest = extractor.extract(source, output)
            original = subprocess.run(["/usr/bin/ffmpeg", "-nostdin", "-v", "error", *extractor.flags(), "-i", str(source),
                                       "-map", "0:a:0", "-c:a", "pcm_f32le", "-f", "f32le", "pipe:1"],
                                      stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                                      env={"PATH": "/usr/bin:/bin", "LANG": "C"}, check=True, timeout=15).stdout
            values = [sample for (sample,) in struct.iter_unpack("<f", original)]
            for channel in (0, 1):
                self.assertGreater(max(abs(sample) for sample in values[channel::2]), 0.05)
            with wave.open(str(output / "audio.wav"), "rb") as wav:
                self.assertFalse(any(wav.readframes(wav.getnframes())))
            self.assertEqual(manifest["audio"]["state"], "silent")
            self.assertIs(manifest["audio"]["source_silent"], False)

    def test_source_scan_rejects_incomplete_oversized_and_timed_out_audio(self):
        with tempfile.TemporaryDirectory() as temp:
            source = Path(temp) / "video.mp4"
            generate_fixture(source, "stereo_tone")
            info = extractor.metadata(extractor.probe(source))
            for expected in (1, 10000):
                with self.subTest(expected=expected), self.assertRaises(extractor.InvalidMedia):
                    extractor.source_audio_silent(source, dict(info, audio_duration_ms=expected))
            with patch("extractor.selectors.DefaultSelector") as selector:
                selector.return_value.__enter__.return_value.select.return_value = []
                with self.assertRaises(subprocess.TimeoutExpired):
                    extractor.source_audio_silent(source, info)

    def test_nonvideo_and_incomplete_mp4_never_emit_success_manifest(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source, output = root / "video.mp4", root / "output"
            output.mkdir()
            source.write_bytes(b"not a movie")
            with self.assertRaises(extractor.InvalidMedia):
                extractor.extract(source, output)
            self.assertFalse((output / "manifest.json").exists())
            source.unlink()
            generate_fixture(source)
            data = source.read_bytes()
            source.write_bytes(data[:len(data) // 2])
            with self.assertRaises(extractor.InvalidMedia):
                extractor.extract(source, output)
            self.assertFalse((output / "manifest.json").exists())


if __name__ == "__main__":
    unittest.main()
