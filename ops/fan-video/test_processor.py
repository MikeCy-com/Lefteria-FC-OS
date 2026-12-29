"""Real offline codec checks with generated fixtures; not a Podman/DB claim."""
import copy
import json
from pathlib import Path
import subprocess
import tempfile
import unittest

from processor import INPUT_LIMIT, InvalidVideo, inspect, measured_webm_packet_rate, probe, process, run


def make_source(path, kind="mp4", duration="1", size="320x180", audio=False, live=False, rate=24):
    args = ["/usr/bin/ffmpeg", "-nostdin", "-v", "error", "-f", "lavfi", "-i", f"testsrc2=size={size}:rate={rate}"]
    if audio:
        args += ["-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000"]
    args += ["-t", duration, "-threads", "1", "-metadata", "comment=FAN_SOURCE_PRIVATE_METADATA"]
    if kind == "webm":
        args += ["-c:v", "libvpx", "-deadline", "realtime", "-cpu-used", "8", "-b:v", "250k"]
        if audio:
            args += ["-c:a", "libopus"]
        if live:
            args += ["-live", "1"]
    else:
        args += ["-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p"]
        if audio:
            args += ["-c:a", "aac"]
    args += ["-f", kind, str(path)]
    run(args, 60, INPUT_LIMIT)


class ProcessorTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix="fan-codec-fixtures-")
        cls.root = Path(cls.temp.name)
        cls.mp4 = cls.root / "hd.mp4"
        cls.webm = cls.root / "portrait.webm"
        cls.live = cls.root / "recording.webm"
        cls.mov = cls.root / "phone.mov"
        cls.long_live = cls.root / "too-long.webm"
        cls.fast_live = cls.root / "high-rate.webm"
        make_source(cls.mp4, size="1920x1080", audio=True)
        make_source(cls.webm, "webm", size="1080x1920")
        make_source(cls.live, "webm", audio=True, live=True)
        make_source(cls.mov, "mov", size="640x360")
        make_source(cls.long_live, "webm", duration="61.2", size="160x90", live=True)
        make_source(cls.fast_live, "webm", size="160x90", live=True, rate=120)

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def encode(self, source, mime):
        output = Path(tempfile.mkdtemp(prefix="out-", dir=self.root))
        result = process(source, output, mime)
        self.assertEqual(set(p.name for p in output.iterdir()), {"video.mp4", "thumbnail.jpg", "manifest.json"})
        self.assertEqual(json.loads((output / "manifest.json").read_text()), result)
        return result, output

    def test_native_uhd_both_orientations_no_upscaling_and_safe_default(self):
        for size in ("3840x2160", "2160x3840", "320x180"):
            with self.subTest(size=size):
                src = self.root / (size + ".mp4")
                make_source(src, size=size, duration="0.35")
                dest = Path(tempfile.mkdtemp(dir=self.root))
                result = process(src, dest, "video/mp4", uhd=True)
                self.assertEqual((result["width"], result["height"]), tuple(map(int, size.split("x"))))
                self.assertLessEqual(result["video_bytes"], 25 * 1024 * 1024)
                info = probe(dest / "video.mp4")
                self.assertNotIn("FAN_SOURCE_PRIVATE_METADATA", json.dumps(info))
                if size != "320x180":
                    with self.assertRaises(InvalidVideo):
                        inspect(info, encoded=True)
                    info["format"]["duration"] = "10.101"
                    with self.assertRaises(InvalidVideo):
                        inspect(info, encoded=True, uhd=True)
        default, _ = self.encode(self.root / "3840x2160.mp4", "video/mp4")
        self.assertEqual((default["width"], default["height"]), (1920, 1080))

    def test_real_fullhd_mp4_and_audio_are_reencoded_without_source_metadata(self):
        result, output = self.encode(self.mp4, "video/mp4")
        self.assertEqual((result["width"], result["height"]), (1920, 1080))
        self.assertLessEqual(result["video_bytes"], 25 * 1024 * 1024)
        info = subprocess.check_output(["/usr/bin/ffprobe", "-v", "error", "-show_format", "-show_streams", "-of", "json", str(output / "video.mp4")])
        self.assertNotIn(b"FAN_SOURCE_PRIVATE_METADATA", info)
        codecs = [s["codec_name"] for s in json.loads(info)["streams"]]
        self.assertEqual(codecs, ["h264", "aac"])

    def test_portrait_webm_preserves_orientation_and_fullhd_dimensions(self):
        result, _ = self.encode(self.webm, "video/webm")
        self.assertEqual((result["width"], result["height"]), (1080, 1920))

    def test_browser_style_missing_duration_is_decoded_and_measured(self):
        metadata = inspect(probe(self.live, "video/webm"), content_type="video/webm")
        self.assertIsNone(metadata["duration_seconds"])
        result, _ = self.encode(self.live, "video/webm")
        self.assertGreater(result["duration_seconds"], 0.8)
        self.assertLess(result["duration_seconds"], 1.3)

    def test_overlong_unknown_duration_is_rejected_without_completion_marker(self):
        metadata = inspect(probe(self.long_live, "video/webm"), content_type="video/webm")
        self.assertIsNone(metadata["duration_seconds"])
        output = Path(tempfile.mkdtemp(prefix="rejected-", dir=self.root))
        with self.assertRaises(InvalidVideo):
            process(self.long_live, output, "video/webm")
        self.assertFalse((output / "manifest.json").exists())
        self.assertEqual(list(output.iterdir()), [])

    def test_browser_timestamp_base_guess_does_not_replace_measured_packet_average(self):
        data = probe(self.live, "video/webm")
        video = next(s for s in data["streams"] if s["codec_type"] == "video")
        video["avg_frame_rate"] = "0/0"
        video["r_frame_rate"] = "1000/1"
        self.assertIsNone(inspect(data, content_type="video/webm")["duration_seconds"])
        self.assertLess(measured_webm_packet_rate(data, video["index"]), 25)

    def test_real_high_rate_packets_reject_an_unknown_or_explicit_average(self):
        data = probe(self.fast_live, "video/webm")
        with self.assertRaises(InvalidVideo):
            inspect(data, content_type="video/webm")
        video = next(s for s in data["streams"] if s["codec_type"] == "video")
        video["avg_frame_rate"] = "0/0"
        with self.assertRaises(InvalidVideo):
            inspect(data, content_type="video/webm")

    def test_packet_quantization_and_malformed_or_unbounded_timestamps(self):
        # Sixty frames in one second have rounded millisecond timestamps.
        times = [f"{n / 60:.3f}" for n in range(60)]
        sample = lambda values: {"packets": [{"stream_index": 1, "pts_time": t} for t in values]}
        self.assertGreater(measured_webm_packet_rate(sample(times), 1), 59)
        for values in [[], ["0"], ["0", "0"], ["0.1", "0"], ["0", "NaN"],
                       ["0", "Infinity"], ["-1", "0"], ["0", "62"],
                       ["0", "1e999999999"], ["0", "1/1000"],
                       ["0", "0.001"], [f"{n / 60:.6f}" for n in range(3661)]]:
            with self.subTest(values=values[:3], count=len(values)), self.assertRaises(InvalidVideo):
                measured_webm_packet_rate(sample(values), 1)
        # Audio timestamp irregularity must not masquerade as video frame rate.
        mixed = sample(times)
        mixed["packets"].insert(0, {"stream_index": 0, "pts_time": "-0.007"})
        self.assertGreater(measured_webm_packet_rate(mixed, 1), 59)

    def test_mov_file_is_supported_without_upscaling(self):
        result, _ = self.encode(self.mov, "video/quicktime")
        self.assertEqual((result["width"], result["height"]), (640, 360))

    def test_malformed_mime_mismatch_and_input_links_are_rejected(self):
        bad = self.root / "invalid.mp4"
        bad.write_bytes(b"not a movie")
        link = self.root / "source-link.mp4"
        link.symlink_to(self.mp4)
        for source, mime in [(bad, "video/mp4"), (self.webm, "video/mp4"), (self.mp4, "video/webm"), (link, "video/mp4")]:
            output = Path(tempfile.mkdtemp(prefix="bad-", dir=self.root))
            with self.assertRaises(InvalidVideo):
                process(source, output, mime)
            self.assertFalse((output / "manifest.json").exists())

    def test_untrusted_probe_metadata_bounds_and_hidden_tracks(self):
        original = probe(self.mp4)
        for field, value in [("width", 4097), ("height", True), ("avg_frame_rate", "1000/1"),
                             ("avg_frame_rate", "1e999999999"), ("disposition", {"attached_pic": 1})]:
            data = copy.deepcopy(original)
            data["streams"][0][field] = value
            with self.assertRaises(InvalidVideo):
                inspect(data)
        for duration in ["NaN", "Infinity", "-1", "0", "60.001"]:
            data = copy.deepcopy(original)
            data["format"]["duration"] = duration
            with self.assertRaises(InvalidVideo):
                inspect(data)
        data = copy.deepcopy(original)
        data["streams"].append({"codec_type": "subtitle"})
        with self.assertRaises(InvalidVideo):
            inspect(data)


if __name__ == "__main__":
    unittest.main()
