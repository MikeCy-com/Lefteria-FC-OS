import base64
import copy
import json
import os
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch

import policy
import provider
import worker
import extractor
from test_extractor import generate_fixture
from test_policy_provider import JPEG, KEY, moderation, wav_bytes

JOB = "11111111-1111-4111-8111-111111111111"
LEASE = "22222222-2222-4222-8222-222222222222"
POST = "33333333-3333-4333-8333-333333333333"
VIDEO = "44444444-4444-4444-8444-444444444444"
MP4 = b"\x00\x00\x00\x14ftypisomfake-processed-video"


def claim(video=False, images=(), body="Club support", terms=()):
    return {"job_id": JOB, "lease": LEASE, "post_id": POST, "post_revision": 2, "policy_version": 3,
            "body": body, "blocked_terms": list(terms), "review_categories": ["sexual", "harassment", "sexual/minors"],
            "images": [{"slot": i + 1, "jpeg": base64.b64encode(data).decode()} for i, data in enumerate(images)],
            "video": {"id": VIDEO, "mp4": base64.b64encode(MP4).decode(), "duration_ms": 9000} if video else None, "attempts": 1}


class FakeProviderTransport:
    def __init__(self, fail_at=None, transcript="We support the club", late_flag=False):
        self.calls, self.fail_at, self.transcript, self.late_flag = [], fail_at, transcript, late_flag

    def __call__(self, path, body, _content_type, _timeout):
        self.calls.append((path, body))
        if self.fail_at == len(self.calls):
            raise policy.AnalysisError("provider_unavailable", retry=True)
        if path == provider.TRANSCRIPTION_PATH:
            return {"text": self.transcript}
        items = json.loads(body)["input"]
        modality = "text" if items[0]["type"] == "text" else "image"
        if modality == "image":
            media = [base64.b64decode(item["image_url"]["url"].split(",", 1)[1]) for item in items]
            flags = {"sexual"} if any(b"flagged" in item or self.late_flag and b"frame-9" in item for item in media) else set()
        else:
            flags = {"harassment"} if "provider-positive" in items[0]["text"] else set()
        return moderation(modality, flags)


class FakeCodec:
    def __init__(self, audio="absent", mutate=None, duration=9000):
        self.audio, self.mutate, self.calls, self.duration = audio, mutate, [], duration

    def __call__(self, source, output):
        self.calls.append((source, output))
        self.assert_source = (source / "video.mp4").read_bytes()
        points = [round(index * 1000 / 30) for index in range((self.duration * 30 + 999) // 1000)]
        selected = policy.sample_indices(points)
        frames = []
        for i, selected_index in enumerate(selected):
            data = b"\xff\xd8frame-" + str(i).encode() + b"\xff\xd9"
            name = f"frame-{i:03d}.jpg"
            (output / name).write_bytes(data)
            frames.append({"name": name, "timestamp_ms": points[selected_index], "bytes": len(data)})
        audio_info = {"state": "absent"}
        if self.audio != "absent":
            audio = wav_bytes(silent=self.audio == "silent")
            (output / "audio.wav").write_bytes(audio)
            audio_info = {"state": self.audio, "duration_ms": 1000, "bytes": len(audio), "source_silent": self.audio == "silent"}
        manifest = {"schema": 1, "profile": policy.PROFILE, "duration_ms": self.duration, "source_bytes": len(MP4),
                    "sample_interval_ms": 1000, "decoded_timestamps_ms": points, "frames": frames, "audio": audio_info,
                    "audio_source_duration_ms": None if self.audio == "absent" else 1000,
                    "audio_source_start_ms": None if self.audio == "absent" else 0}
        if self.mutate:
            self.mutate(manifest, output)
        (output / "manifest.json").write_text(json.dumps(manifest))


class FakeDatabase:
    def __init__(self, value, state=None, fail=False):
        self.value, self.state, self.fail, self.finishes = value, state, fail, []

    def claim(self):
        return self.value

    def finish(self, job, decision):
        self.finishes.append((job, decision))
        if self.fail:
            raise worker.WorkerError("Lost completion receipt")
        return self.state or decision.outcome


class WorkerChecks(unittest.TestCase):
    def run_job(self, value=None, codec=None, transport=None, enabled=True):
        codec, transport = codec or FakeCodec(), transport or FakeProviderTransport()
        database = FakeDatabase(value if value is not None else claim())
        client = provider.Provider(enabled, KEY, transport)
        with tempfile.TemporaryDirectory() as temp:
            job = policy.claim_payload(database.value)
            # Exercise the retained visual analyzer with synthetic fixtures
            # only; production run_once has a separate fail-closed boundary.
            if job.images or job.video is not None:
                result = database.finish(job, worker.analyze(job, client, codec, Path(temp)))
            else:
                result = worker.run_once(database, client, codec, Path(temp))
            self.assertEqual(list(Path(temp).iterdir()), [])
        return result, database.finishes[0][1], codec, transport

    @unittest.skipUnless(shutil.which("ffmpeg") and shutil.which("ffprobe"), "ffmpeg/ffprobe unavailable")
    def test_real_extractor_manifest_and_media_validate_at_host_boundary(self):
        for audio in (None, "silent", "tone", "stereo_silent", "stereo_tone"):
            with self.subTest(audio=audio), tempfile.TemporaryDirectory() as temp:
                root = Path(temp)
                source, output = root / "video.mp4", root / "output"
                output.mkdir()
                generate_fixture(source, audio)
                manifest = extractor.extract(source, output)
                video = policy.Video(VIDEO, source.read_bytes(), manifest["duration_ms"])
                result = worker.extracted_result(output, video)
                self.assertEqual(result.timestamps[0], 0)
                self.assertGreater(result.timestamps[-1], 2000)
                self.assertEqual(len(result.frames), 4)
                self.assertEqual(result.audio_state, "absent" if audio is None else "silent" if audio in {"silent", "stereo_silent"} else "present")

    @unittest.skipUnless(shutil.which("ffmpeg") and shutil.which("ffprobe"), "ffmpeg/ffprobe unavailable")
    def test_real_antiphase_stereo_is_unavailable_without_audio_clearance(self):
        with tempfile.TemporaryDirectory() as temp:
            source = Path(temp) / "video.mp4"
            generate_fixture(source, "antiphase")
            value = claim(video=True)
            value["video"].update(mp4=base64.b64encode(source.read_bytes()).decode(), duration_ms=2100)
            def real_codec(input_dir, output_dir):
                extractor.extract(input_dir / "video.mp4", output_dir)
            state, decision, _, transport = self.run_job(value, real_codec)
            self.assertEqual(state, "unavailable")
            self.assertEqual(decision.error, "video_analysis_unavailable")
            self.assertNotIn("video_audio", decision.coverage)
            self.assertNotIn("audio", decision.details)
            self.assertFalse(any(path == provider.TRANSCRIPTION_PATH for path, _ in transport.calls))

    def test_source_silence_evidence_is_required_and_strictly_boolean(self):
        for evidence in (None, 0, "true"):
            def mutate(manifest, _):
                if evidence is None:
                    del manifest["audio"]["source_silent"]
                else:
                    manifest["audio"]["source_silent"] = evidence
            with self.subTest(evidence=evidence):
                state, decision, _, _ = self.run_job(claim(video=True), FakeCodec("silent", mutate))
                self.assertEqual(state, "unavailable")
                self.assertEqual(decision.error, "media_invalid")

    def test_production_worker_holds_media_without_provider_or_codec_calls(self):
        for value in (claim(images=[JPEG]), claim(video=True), claim(video=True, images=[JPEG]),
                      claim(images=[JPEG], body="Blocked phrase", terms=["blocked phrase"])):
            with self.subTest(video=bool(value["video"]), images=len(value["images"])):
                database = FakeDatabase(value)
                codec, transport = FakeCodec(), FakeProviderTransport()
                with tempfile.TemporaryDirectory() as temp:
                    state = worker.run_once(database, provider.Provider(True, KEY, transport), codec, Path(temp))
                    self.assertEqual(list(Path(temp).iterdir()), [])
                self.assertEqual(state, "unavailable")
                self.assertEqual(database.finishes[0][1].error, "analysis_unavailable")
                self.assertFalse(codec.calls)
                self.assertFalse(transport.calls)

    def test_production_worker_preserves_mandatory_signal_for_server_hold(self):
        database = FakeDatabase(claim(body="Synthetic signal", terms=["Synthetic"]))
        def positive(path, body, content_type, timeout):
            return moderation("text", {"sexual/minors"})
        self.assertEqual(worker.run_once(database, provider.Provider(True, KEY, positive), None, None), "flagged")
        self.assertIn("sexual/minors", database.finishes[0][1].reasons)
        self.assertEqual(database.finishes[0][1].coverage, ("text",))

    def test_text_clean_after_real_adapter_response(self):
        state, decision, codec, transport = self.run_job()
        self.assertEqual(state, "clean")
        self.assertEqual(decision.coverage, ("text",))
        self.assertEqual(decision.details, {"profile": policy.PROFILE, "audio": "not_applicable"})
        self.assertEqual(codec.calls, [])
        self.assertEqual(len(transport.calls), 1)

    def test_local_rule_requires_mandatory_text_check_and_does_not_change_original(self):
        value = claim(body="ΜΕΓΆΛΗ ΝΊΚΗ", terms=["μεγαλη νικη"])
        state, decision, _, transport = self.run_job(value, enabled=False)
        self.assertEqual(state, "unavailable")
        self.assertEqual(decision.error, "provider_unavailable")
        self.assertFalse(transport.calls)
        state, decision, _, transport = self.run_job(value)
        self.assertEqual(state, "flagged")
        self.assertEqual(decision.reasons, ("word_filter",))
        self.assertEqual(decision.coverage, ("text",))
        self.assertEqual(value["body"], "ΜΕΓΆΛΗ ΝΊΚΗ")
        self.assertEqual(len(transport.calls), 1)

    def test_all_attached_images_checked_mixed_flags_hold(self):
        state, decision, _, transport = self.run_job(claim(images=[JPEG, b"\xff\xd8flagged\xff\xd9"]))
        self.assertEqual(state, "flagged")
        self.assertEqual(decision.reasons, ("sexual",))
        self.assertIn("images", decision.coverage)
        self.assertEqual(len(json.loads(transport.calls[-1][1])["input"]), 2)

    def test_empty_caption_still_requires_image_provider(self):
        state, decision, _, transport = self.run_job(claim(body="", images=[JPEG]))
        self.assertEqual(state, "clean")
        self.assertEqual(set(decision.coverage), {"text", "images"})
        self.assertEqual(len(transport.calls), 1)

    def test_whitespace_without_media_is_not_a_clean_submission(self):
        state, decision, _, transport = self.run_job(claim(body="\t\n\u00a0"))
        self.assertEqual(state, "unavailable")
        self.assertEqual(decision.error, "analysis_unavailable")
        self.assertEqual(decision.coverage, ())
        self.assertFalse(transport.calls)

    def test_video_clean_has_complete_sampled_visual_and_silent_audio_evidence(self):
        state, decision, codec, _ = self.run_job(claim(video=True))
        self.assertEqual(state, "clean")
        self.assertEqual(codec.assert_source, MP4)
        self.assertEqual(set(decision.coverage), {"text", "video_frames", "video_audio"})
        self.assertEqual(decision.details["audio"], "silent")
        self.assertEqual(decision.details["video_sample_interval_ms"], 1000)
        self.assertEqual(decision.details["video_frame_count"], 10)
        self.assertEqual(decision.details["sample_timestamps_ms"][0], 0)
        self.assertGreater(decision.details["sample_timestamps_ms"][-1], 8900)

    def test_late_frame_in_second_batch_flags(self):
        state, decision, _, transport = self.run_job(claim(video=True), transport=FakeProviderTransport(late_flag=True))
        self.assertEqual(state, "flagged")
        self.assertEqual(decision.reasons, ("sexual",))
        self.assertEqual(len(transport.calls), 3)
        self.assertEqual(decision.details["video_frame_count"], 10)

    def test_audio_transcript_positive_rule_and_semantic_flags(self):
        for transcript, terms, reason in (("spoken blocked phrase", ["blocked phrase"], "word_filter"),
                                          ("spoken provider-positive", [], "harassment")):
            with self.subTest(transcript=transcript):
                state, decision, _, transport = self.run_job(claim(video=True, terms=terms), FakeCodec("present"),
                                                             FakeProviderTransport(transcript=transcript))
                self.assertEqual(state, "flagged")
                self.assertEqual(decision.reasons, (reason,))
                self.assertEqual(decision.details["audio"], "transcribed")
                self.assertTrue(any(path == provider.TRANSCRIPTION_PATH for path, _ in transport.calls))

    def test_complete_audio_transcription_clear_and_digital_silence(self):
        for mode, expected in (("present", "transcribed"), ("silent", "silent")):
            with self.subTest(mode=mode):
                state, decision, _, transport = self.run_job(claim(video=True), FakeCodec(mode))
                self.assertEqual(state, "clean")
                self.assertEqual(decision.details["audio"], expected)
                self.assertEqual(any(path == provider.TRANSCRIPTION_PATH for path, _ in transport.calls), mode == "present")

    def test_largest_post_checks_all_61_frames_4_images_and_full_audio_within_call_budget(self):
        value = claim(video=True, images=[JPEG] * 4)
        value["video"]["duration_ms"] = 60000
        state, decision, _, transport = self.run_job(value, FakeCodec("present", duration=60000))
        self.assertEqual(state, "clean")
        self.assertEqual(len(transport.calls), 12)
        self.assertEqual(set(decision.coverage), policy.COVERAGE)
        self.assertEqual(decision.details["video_frame_count"], 61)
        self.assertEqual(decision.details["sample_timestamps_ms"][-1], 59967)

    def test_disabled_transient_and_empty_transcript_do_not_clear(self):
        state, decision, _, _ = self.run_job(enabled=False)
        self.assertEqual(state, "unavailable")
        self.assertEqual(decision.error, "provider_unavailable")
        state, decision, _, _ = self.run_job(claim(video=True), transport=FakeProviderTransport(fail_at=3))
        self.assertEqual(state, "retry")
        self.assertNotIn("video_frames", decision.coverage)
        state, decision, _, _ = self.run_job(claim(video=True), FakeCodec("present"), FakeProviderTransport(transcript=""))
        self.assertEqual(state, "unavailable")
        self.assertNotIn("video_audio", decision.coverage)

    def test_missing_frame_mismatched_duration_partial_audio_and_extra_paths_hold(self):
        def missing(manifest, output):
            (output / manifest["frames"][-1]["name"]).unlink()
        def duration(manifest, _):
            manifest["duration_ms"] = 1000
        def audio(manifest, _):
            manifest["audio_source_duration_ms"] = 2000
        def extra(_manifest, output):
            (output / "unreviewed.jpg").write_bytes(JPEG)
        def lie_silence(manifest, _):
            manifest["audio"]["state"] = "silent"
        def missing_tail(manifest, _):
            manifest["decoded_timestamps_ms"] = manifest["decoded_timestamps_ms"][:-20]
        for mutate in (missing, duration, audio, extra, lie_silence, missing_tail):
            with self.subTest(mutate=mutate):
                state, decision, _, _ = self.run_job(claim(video=True), FakeCodec("present", mutate))
                self.assertEqual(state, "unavailable")
                self.assertEqual(decision.error, "media_invalid")

    def test_symlink_and_hardlink_outputs_rejected(self):
        for hard in (False, True):
            def mutate(manifest, output):
                victim = output / manifest["frames"][0]["name"]
                victim.unlink()
                target = output / manifest["frames"][1]["name"]
                os.link(target, victim) if hard else victim.symlink_to(target)
            with self.subTest(hard=hard):
                state, _, _, _ = self.run_job(claim(video=True), FakeCodec(mutate=mutate))
                self.assertEqual(state, "unavailable")

    def test_invalid_claim_never_finishes(self):
        bad = claim(); bad["lease"] = "' unsafe"
        database = FakeDatabase(bad)
        with self.assertRaises(ValueError):
            worker.run_once(database, None, None, None)
        self.assertFalse(database.finishes)

    def test_stale_delivery_is_discarded_and_lost_receipt_is_not_retried(self):
        for fail in (False, True):
            database = FakeDatabase(claim(), state="discarded", fail=fail)
            client = provider.Provider(True, KEY, FakeProviderTransport())
            if fail:
                with self.assertRaises(worker.WorkerError):
                    worker.run_once(database, client, None, None)
            else:
                self.assertEqual(worker.run_once(database, client, None, None), "discarded")
            self.assertEqual(len(database.finishes), 1)

    def test_unconfirmed_cleanup_preserves_scratch_and_no_finish(self):
        database = FakeDatabase(claim(video=True))
        def broken(_input, _output):
            raise worker.CleanupUnconfirmed("unconfirmed")
        with tempfile.TemporaryDirectory() as temp:
            with self.assertRaises(worker.CleanupUnconfirmed):
                worker.analyze(policy.claim_payload(database.value), provider.Provider(True, KEY, FakeProviderTransport()), broken, Path(temp))
            self.assertEqual(len(list(Path(temp).iterdir())), 1)
        self.assertFalse(database.finishes)


class DatabaseAndSandbox(unittest.TestCase):
    def test_finish_uses_seven_arguments_with_only_allowlisted_or_hex_values(self):
        database = worker.Database("/private/service", "/private/pass")
        job = policy.claim_payload(claim())
        result = worker.Decision("clean", (), ("text",), None, {"profile": policy.PROFILE, "audio": "not_applicable"})
        with patch.object(database, "query", return_value="discarded") as query:
            self.assertEqual(database.finish(job, result), "discarded")
        sql = query.call_args.args[0]
        self.assertIn("club.finish_fan_content_check(", sql)
        self.assertIn("NULL,convert_from(decode('", sql)
        self.assertNotIn(job.body, sql)
        self.assertNotIn(KEY, repr(database.env))
        self.assertEqual(database.env["PGSERVICEFILE"], "/private/service")
        with patch.object(database, "query", return_value="retry"):
            self.assertEqual(database.finish(job, result), "retry")

    def test_claim_policy_limits_match_database_contract(self):
        cases = []
        value = claim(); value["blocked_terms"] = ["term"] * 101; cases.append(value)
        value = claim(); value["review_categories"] = ["sexual"]; cases.append(value)
        value = claim(); value["blocked_terms"] = ["!!!"]; cases.append(value)
        for value in cases:
            with self.subTest(value=value), self.assertRaises(ValueError):
                policy.claim_payload(value)

    def test_finish_refuses_unchecked_clean_and_unsafe_reason(self):
        database = worker.Database("/private/service", "/private/pass")
        bad = [worker.Decision("clean", (), (), None, {"profile": policy.PROFILE}),
               worker.Decision("flagged", ("evil');SELECT",), (), None, {"profile": policy.PROFILE})]
        for result in bad:
            with self.subTest(result=result), patch.object(database, "query") as query, self.assertRaises(worker.WorkerError):
                database.finish(policy.claim_payload(claim(video=True)), result)
            query.assert_not_called()

    def test_codec_command_is_rootless_offline_fixed_image_and_no_secret_environment(self):
        image = "sha256:" + "a" * 64
        calls = []
        def run(args, **kwargs):
            calls.append((args, kwargs))
            return type("Result", (), {"returncode": 0, "stdout": b"true\n"})()
        with patch.object(worker.os, "geteuid", return_value=1000), patch.object(worker.os, "getegid", return_value=1000), \
                patch.object(worker.subprocess, "run", side_effect=run), patch.dict(os.environ, {"FAN_MODERATION_API_KEY": KEY, "PGPASSWORD": "test-private"}):
            worker.Codec(image)(Path("/scratch/input"), Path("/scratch/output"))
        command, options = calls[1]
        for flag in ("--network=none", "--read-only", "--cap-drop=ALL", "--security-opt=no-new-privileges",
                     "--http-proxy=false", "--unsetenv-all", "--pull=never", "--memory=512m", "--timeout=150"):
            self.assertIn(flag, command)
        self.assertEqual(command[-1], image)
        self.assertNotIn("FAN_MODERATION_API_KEY", options["env"])
        self.assertNotIn("PGPASSWORD", options["env"])
        self.assertNotIn(KEY, repr(calls))
        self.assertFalse(options.get("shell", False))
        self.assertEqual(calls[-1][0][1:4], ["rm", "-f", "--ignore"])

    def test_rootful_or_mutable_image_ref_is_not_run(self):
        for image, uid in (("latest", 1000), ("sha256:" + "a" * 64, 0)):
            with self.subTest(image=image), patch.object(worker.os, "geteuid", return_value=uid), \
                    patch.object(worker.subprocess, "run") as run, self.assertRaises(policy.AnalysisError):
                worker.Codec(image)
            run.assert_not_called()


if __name__ == "__main__":
    unittest.main()
