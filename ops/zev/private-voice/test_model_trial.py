"""Synthetic candidate checks. No Docker daemon, weight files, GPU or network required."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import Mock, patch

import model_trial as trial
import trial_listener as listener
import worker

GPU = "GPU-12345678-4321-4321-4321-123456789abc"
WORKER = "sha256:" + "a" * 64
SERVER = "sha256:" + "b" * 64
GGUF = b"GGUF fake fixture"


def settings(**overrides):
    return argparse.Namespace(**{
        "server_image": trial.CPU_SERVER, "worker_image_id": WORKER,
        "model_sha256": hashlib.sha256(GGUF).hexdigest(),
        "gpu": None, "gpu_host_mib": None, "serve": False, **overrides})


def metrics(folder, cap, resident=100 * trial.MIB):
    for name, value in {
        "max": cap, "swap.max": 0, "peak": 120 * trial.MIB,
        "events": "oom 0\noom_kill 0", "stat": f"anon {resident}",
    }.items():
        (folder / ("memory." + name)).write_text(str(value))


class TrialTests(unittest.TestCase):
    def test_cpu_and_owned_gpu_are_distinct(self):
        self.assertEqual(trial.settings(settings()), {"TRIAL_SERVER_IMAGE": trial.CPU_SERVER,
                                                      "TRIAL_WORKER_IMAGE_ID": WORKER})
        self.assertEqual(trial.CPU_MODEL_LIMIT, 1_499_987_968)
        gpu = settings(gpu=GPU, gpu_host_mib=65536, server_image="ghcr.io/ggml-org/llama.cpp@" + SERVER)
        env = trial.settings(gpu)
        self.assertEqual(env["TRIAL_GPU_UUID"], GPU)
        self.assertEqual(env["TRIAL_GPU_LAYERS"], "999")
        self.assertEqual(int(env["TRIAL_GPU_HOST_BYTES"]), 65536 * trial.MIB)
        for invalid in [settings(serve=True), settings(gpu_host_mib=65536), settings(gpu=GPU),
                        settings(gpu="all", gpu_host_mib=65536),
                        settings(gpu=GPU, gpu_host_mib=65536), settings(worker_image_id="latest"),
                        settings(server_image="https://example.test/"), settings(model_sha256="invalid")]:
            with self.assertRaises(trial.Refused):
                trial.settings(invalid)

    def test_hard_memory_and_swap_guards(self):
        with tempfile.TemporaryDirectory() as work:
            path = Path(work)
            for name, bad in [
                ("max", trial.VPS_LIMIT + 1), ("swap.max", 1), ("peak", trial.CPU_MODEL_LIMIT + 1),
                ("events", "oom 1\noom_kill 0"), ("events", "oom 0\noom_kill 1"),
            ]:
                metrics(path, trial.CPU_MODEL_LIMIT)
                self.assertEqual(trial.memory(path, trial.CPU_MODEL_LIMIT)["peak_bytes"], 120 * trial.MIB)
                (path / ("memory." + name)).write_text(str(bad))
                with self.assertRaises(trial.Refused):
                    trial.memory(path, trial.CPU_MODEL_LIMIT)

    def test_trial_refuses_low_or_unknown_available_memory(self):
        for data in ["", "MemAvailable: 600000 kB\n"]:
            with patch.object(Path, "read_text", return_value=data), self.assertRaises(trial.Refused):
                trial.headroom(trial.CPU_MODEL_LIMIT)
        with patch.object(Path, "read_text", return_value="MemAvailable:    2200000 kB\n"):
            trial.headroom(trial.CPU_MODEL_LIMIT)

    def test_device_visibility_and_partial_gpu_placement_are_insufficient(self):
        rows = f"{GPU}, 123, 1010\n{GPU}, 456, 8090\nother, 123, 1024"
        self.assertEqual(trial.gpu_memory(rows, GPU, ["123"]), 1010)
        self.assertEqual(trial.gpu_memory(rows, GPU, ["987"]), 0)
        full = "load_tensors: offloaded 49/49 layers to GPU\n"
        self.assertEqual(trial.offload(full * 3), 49)
        for log in ["", full, full * 2 + "offloaded 35/49 layers to GPU", "offloaded 0/0 layers to GPU\n" * 3]:
            with self.assertRaises(trial.Refused):
                trial.offload(log)

    def test_sleep_requires_released_memory_and_real_wake(self):
        def call(action):
            return {"sleep": {"sleeping": True}, "overflow": {"overflow_refused": True}}.get(
                action, {"elapsed_ms": 1090})
        for gpu in (False, True):
            def sample(mib):
                return {"anon_bytes": mib * trial.MIB, "process_vram_mib": mib}
            values = iter([80, 5, 80, 80, 80, 5, 80])
            report = trial.exercise(call, lambda: sample(next(values)), gpu)
            self.assertEqual(report["rewake"]["elapsed_ms"], 1090)
            with self.assertRaisesRegex(trial.Refused, "idle_release"):
                trial.exercise(call, lambda: sample(80), gpu)
        with self.assertRaisesRegex(trial.Refused, "gpu_fallback"):
            trial.exercise(call, lambda: sample(0), True)
        with self.assertRaisesRegex(trial.Refused, "turn_timed_out"):
            trial.exercise(lambda _: {"elapsed_ms": 72001}, lambda: sample(80), False)

    def test_fixed_probe_uses_exact_existing_token_protocol_and_cold_state(self):
        with patch("urllib.request.build_opener") as opener, patch.object(worker, "model_json") as model:
            response = opener.return_value.open.return_value.__enter__.return_value
            response.read.side_effect = [b'{"is_sleeping":true}', b'{"is_sleeping":false}']
            model.side_effect = [
                {"input_tokens": 40},
                {"usage": {"prompt_tokens": 40}, "choices": [
                    {"finish_reason": "stop", "message": {"content": "Αθήνα"}}]},
                {"input_tokens": 2000},
            ]
            self.assertIn("elapsed_ms", trial.probe("cold"))
            self.assertEqual(trial.probe("overflow"), {"overflow_refused": True})
            self.assertEqual([c.args[0] for c in model.call_args_list], [
                "/v1/chat/completions/input_tokens", "/v1/chat/completions",
                "/v1/chat/completions/input_tokens"])
            opener.return_value.open.assert_called_with("http://model:8080/props", timeout=3)

    def test_wrong_gguf_and_failed_start_never_leave_the_trial_running(self):
        calls = []

        def fake(cmd, **kwargs):
            calls.append(cmd)
            if "up" in cmd:
                raise subprocess.CalledProcessError(1, cmd)
            content = WORKER if cmd[-1] == WORKER else SERVER
            return subprocess.CompletedProcess(cmd, 0, stdout=content.encode(), stderr=b"")

        with tempfile.TemporaryDirectory() as work, patch.object(trial, "ROOT", Path(work)), \
                patch.object(subprocess, "run", fake), patch.object(trial, "headroom"):
            (Path(work) / "models").mkdir()
            (Path(work) / "models/chat.gguf").write_bytes(GGUF)
            with self.assertRaisesRegex(trial.Refused, "model_digest_mismatch"):
                trial.run(settings(model_sha256="0" * 64))
            self.assertFalse(calls)
            with self.assertRaises(subprocess.CalledProcessError):
                trial.run(settings())
            self.assertIn("--no-build", calls[-2])
            self.assertIn("never", calls[-2])
            self.assertIn("down", calls[-1])
            self.assertEqual(calls[-2][5], calls[-1][5])
            self.assertTrue(calls[-1][5].startswith("lf-zev-trial-"))
            self.assertNotIn("--volumes", calls[-1])

    def test_cpu_docker_trial_tracks_cgroup_peaks_through_rewake(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            model, helper = root / "models", root / "probe"
            model.mkdir()
            helper.mkdir()
            (model / "chat.gguf").write_bytes(GGUF)
            metrics(model, trial.CPU_MODEL_LIMIT)
            metrics(helper, trial.PROBE_LIMIT, resident=12 * trial.MIB)
            (helper / "memory.peak").write_text(str(18 * trial.MIB))
            actions = []

            def fake(cmd, **kwargs):
                self.assertEqual(cmd[:3], ("/usr/bin/docker", "--host", "unix:///var/run/docker.sock"))
                response = ""
                if "image" in cmd:
                    response = WORKER if cmd[-1] == WORKER else SERVER
                elif "ps" in cmd:
                    response = ("1" if cmd[-1] == "model" else "2") * 64
                elif "inspect" in cmd:
                    first = cmd[-1][0] == "1"
                    response = json.dumps([{
                        "Image": SERVER if first else WORKER, "State": {
                            "Running": True, "Pid": 45 if first else 46, "OOMKilled": False},
                        "RestartCount": 0, "HostConfig": {"PortBindings": {}},
                        "NetworkSettings": {"Networks": {"lf-zev-trial-abc_inference": {}}},
                    }])
                elif "exec" in cmd:
                    actions.append(cmd[-1])
                    asleep = cmd[-1] == "sleep"
                    metrics(model, trial.CPU_MODEL_LIMIT, resident=(10 if asleep else 100) * trial.MIB)
                    response = json.dumps({"ready": True, "elapsed_ms": 50, "sleeping": asleep,
                                           "overflow_refused": True} if cmd[-1] != "ready" else {"ready": True})
                return subprocess.CompletedProcess(cmd, 0, stdout=response.encode(), stderr=b"")

            with patch.object(trial, "ROOT", root), patch.object(subprocess, "run", fake), \
                    patch.object(trial.secrets, "token_hex", return_value="abc"), \
                    patch.object(trial, "headroom") as host, \
                    patch.object(trial, "cgroup", side_effect=lambda pid, _: model if pid == 45 else helper):
                report = trial.run(settings())
            self.assertEqual(actions, ["ready", "first", "sleep", "cold", "warm", "overflow", "sleep", "rewake"])
            self.assertEqual(report["model_peak_bytes"], 120 * trial.MIB)
            self.assertEqual(report["probe"]["peak_bytes"], 18 * trial.MIB)
            self.assertEqual(host.call_count, 4)
            self.assertNotIn("offloaded_layers", report)

    def test_cpu_uses_existing_pins_and_no_trial_exposes_a_port(self):
        base = (trial.ROOT / "compose.candidate.yaml").read_text()
        overlay = (trial.ROOT / "compose.candidate-gpu.yaml").read_text()
        self.assertIn(trial.CPU_SERVER, (trial.ROOT / "compose.yaml").read_text())
        self.assertIn(trial.CPU_WEIGHTS, (trial.ROOT / "download.sh").read_text())
        self.assertIn("internal: true", base)
        for forbidden in ("ports:", "external:", "privileged:", "network_mode:", "docker.sock"):
            self.assertNotIn(forbidden, base + overlay)
        self.assertIn("pull_policy: never", base)
        self.assertIn("--sleep-idle-seconds", base)
        for limit in (trial.CPU_MODEL_LIMIT, trial.PROBE_LIMIT):
            for key in ("mem_limit", "memswap_limit"):
                self.assertIn(f"{key}: {limit}", base)
        self.assertIn("device_ids:", overlay)
        self.assertNotIn("device_ids:", base)
        demand = (trial.ROOT / "compose.demand.yaml").read_text()
        self.assertIn("mem_limit: 1499987968", demand)
        self.assertIn("memswap_limit: 1499987968", demand)
        self.assertNotIn("ports:", demand)
        self.assertNotIn("image:", demand)
        self.assertEqual(base.split("    command:\n", 1)[1].split("    volumes:")[0].replace(
            "${TRIAL_GPU_LAYERS:-0}", "0"), demand.split("    command:\n", 1)[1].split("      - --log-disable")[0])

    def test_operator_session_expires_even_when_busy(self):
        with patch.object(listener, "HTTPServer") as http, patch("builtins.print"), \
                patch.object(listener.time, "monotonic", side_effect=[100, 100, 999, 1000]):
            listener.serve(Mock(), {})
        server = http.return_value.__enter__.return_value
        self.assertEqual(server.timeout, 1)
        self.assertEqual(server.handle_request.call_count, 2)
        http.return_value.__exit__.assert_called_once()

    def test_operator_listener_accepts_real_worker_protocol_only(self):
        self.assertEqual(listener.ADDRESS, ("127.0.0.1", 18080))
        with patch.object(worker, "model_json", side_effect=[
                {"input_tokens": 40}, {"usage": {"prompt_tokens": 40}, "choices": [
                    {"finish_reason": "stop", "message": {"content": "Paris"}}]}]) as model:
            worker.complete("One word.", "Capital of France?", 32, 72)
            for operation in model.call_args_list:
                path, body, _ = operation.args
                self.assertEqual(listener.request_body(path, body), body)
        for invalid in ({"stream": True}, {"messages": []}, {"max_tokens": 181},
                        {"tools": []}, {"model": "unreviewed"}, {"cache_prompt": True}):
            with self.assertRaises(ValueError):
                listener.request_body(path, {**body, **invalid})
        for invalid_path in ("/props", "/health", "/v1/chat/completions?x", "https://example.test/"):
            with self.assertRaises(ValueError):
                listener.request_body(invalid_path, body)

    def test_listener_refuses_browser_and_nonlocal_requests_without_waking(self):
        server = Mock()
        server.invoke.return_value = {"is_sleeping": True}

        def request(method="GET", path="/props", host="127.0.0.1:18080", extra="", body=b""):
            sock = Mock()
            raw = (f"{method} {path} HTTP/1.1\r\nHost: {host}\r\n{extra}"
                   f"Content-Type: application/json\r\nContent-Length: {len(body)}\r\n\r\n").encode()
            sock.makefile.return_value = io.BytesIO(raw + body)
            listener.Handler(sock, ("127.0.0.1", 41000), server)
            return sock.sendall.call_args_list[0].args[0].split()[1]

        self.assertEqual(request(host="other.test"), b"403")
        self.assertEqual(request(extra="Origin: https://example.test\r\n"), b"403")
        self.assertEqual(request(path="/v1/models"), b"404")
        self.assertEqual(request("POST", "/v1/chat/completions", body=b"{}"), b"400")
        server.invoke.assert_not_called()
        self.assertEqual(request(), b"200")
        server.invoke.assert_called_once_with("/props", None)
        path = "/v1/chat/completions/input_tokens"
        body = {"messages": [{"role": "user", "content": "Synthetic input"}], "max_tokens": 32}
        self.assertEqual(request("POST", path, body=json.dumps(body).encode()), b"200")
        server.invoke.assert_called_with(path, listener.request_body(path, body))


if __name__ == "__main__":
    unittest.main()
