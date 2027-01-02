"""Test one isolated model and optionally keep its GPU available to the owner locally."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import secrets
import signal
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parent
MIB = 1024 ** 2
VPS_LIMIT = 1_500_000_000
CPU_MODEL_LIMIT = 1_499_987_968
PROBE_LIMIT = 64 * MIB
CPU_SERVER = "ghcr.io/ggml-org/llama.cpp@sha256:32ba20005892c83df1b9f609a27b5ccf58aa45e2f7539694a95c7dc971548461"
CPU_WEIGHTS = "aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223"
GPU_UUID = r"GPU-[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}"
SHA = r"[0-9a-f]{64}"


class Refused(ValueError):
    """Only fixed failure reasons are safe for the operator report."""


def require(condition, reason):
    if not condition:
        raise Refused(reason)


def probe(action):
    """Runs inside the text-only probe image with the actual private chat adapter."""
    from urllib.request import build_opener, ProxyHandler
    from worker import complete, ContextLimit, model_json, NoRedirects

    def sleeping():
        with build_opener(ProxyHandler({}), NoRedirects()).open("http://model:8080/props", timeout=3) as r:
            data = r.read(65537)
        require(len(data) <= 65536, "oversized_props")
        value = json.loads(data).get("is_sleeping")
        require(type(value) is bool, "idle_status_unavailable")
        return value

    if action == "status":
        return {"is_sleeping": sleeping()}
    if action == "invoke":
        path, body = json.loads(sys.stdin.buffer.read(65537))
        # The private worker enforces its two fixed endpoints and deadline.
        return model_json(path, body, time.monotonic() + 72)
    if action == "ready":
        require(not sleeping(), "already_asleep")
        return {"ready": True}
    if action == "sleep":
        deadline = time.monotonic() + 55
        while time.monotonic() < deadline:
            if sleeping():
                return {"sleeping": True}
            time.sleep(2)
        raise Refused("idle_timeout")
    if action == "overflow":
        try:
            complete("Answer briefly.", "😀" * 1000, 96, 72)
        except ContextLimit:
            return {"overflow_refused": True}
        raise Refused("overflow_not_refused")
    cold = action in {"cold", "rewake"}
    require(sleeping() is cold, "unexpected_residency")
    question, answer = {
        "first": ("What is the capital of France?", "Paris"),
        "cold": ("Ποια είναι η πρωτεύουσα της Ελλάδας;", "Αθήνα"),
        "warm": ("What is the capital of France?", "Paris"),
        "rewake": ("What is the capital of Italy?", "Rome"),
    }[action]
    started = time.monotonic()
    result = complete("Return only the city name in the language of the question.", question, 32, 72)
    elapsed = time.monotonic() - started
    require(elapsed <= 72 and result.strip(" .!\n").casefold() == answer.casefold(), "synthetic_answer_failed")
    require(not sleeping(), "wake_unconfirmed")
    return {"elapsed_ms": round(elapsed * 1000)}


def settings(args):
    require(re.fullmatch("sha256:" + SHA, args.worker_image_id), "worker_image_id_required")
    require(re.fullmatch(r"ghcr\.io/ggml-org/llama\.cpp@sha256:" + SHA, args.server_image),
            "server_digest_required")
    require(re.fullmatch(SHA, args.model_sha256), "model_digest_required")
    env = {"TRIAL_SERVER_IMAGE": args.server_image, "TRIAL_WORKER_IMAGE_ID": args.worker_image_id}
    if args.gpu is not None:
        require(re.fullmatch(GPU_UUID, args.gpu) and args.server_image != CPU_SERVER
                and args.gpu_host_mib is not None and 1024 <= args.gpu_host_mib <= 262144,
                "dedicated_gpu_configuration_required")
        env.update(TRIAL_GPU_UUID=args.gpu, TRIAL_GPU_LAYERS="999",
                   TRIAL_GPU_HOST_BYTES=str(args.gpu_host_mib * MIB))
    else:
        require(args.gpu_host_mib is None, "cpu_budget_is_fixed")
        require(not args.serve, "serving_requires_dedicated_gpu")
    return env


def weights(expected, gpu):
    path = ROOT / "models" / "chat.gguf"
    require(path.is_file() and path.resolve() == path, "regular_staged_model_required")
    before = path.stat()
    require(0 < before.st_size <= (256 * 1024 * MIB if gpu else CPU_MODEL_LIMIT), "model_file_too_large")
    with path.open("rb") as stream:
        require(stream.read(4) == b"GGUF", "gguf_required")
        stream.seek(0)
        require(hashlib.file_digest(stream, "sha256").hexdigest() == expected, "model_digest_mismatch")
    return before


def headroom(reserve):
    match = re.search(r"^MemAvailable:\s+(\d+) kB$", Path("/proc/meminfo").read_text(), re.M)
    require(match and int(match[1]) * 1024 >= reserve + 512 * MIB, "insufficient_host_headroom")


def cgroup(pid, identity):
    # Refuse a host/root cgroup or the metrics of a different process.
    require(type(pid) is int and pid > 1 and re.fullmatch(SHA, identity), "invalid_model_identity")
    row = Path(f"/proc/{pid}/cgroup").read_text().strip()
    require(row.startswith("0::/") and "\n" not in row and identity in row and ".." not in row,
            "docker_cgroup_v2_required")
    return Path("/sys/fs/cgroup") / row[4:]


def memory(folder, limit):
    def read(name):
        return (folder / ("memory." + name)).read_text().strip()

    events = dict(line.split() for line in read("events").splitlines())
    stats = dict(line.split() for line in read("stat").splitlines())
    resident = int(stats["anon"])
    ceiling, peak = int(read("max")), int(read("peak"))
    require(0 < resident <= peak <= ceiling == limit and read("swap.max") == "0", "memory_enforcement_failed")
    require(events["oom"] == events["oom_kill"] == "0", "oom_observed")
    return {"limit_bytes": ceiling, "peak_bytes": peak, "anon_bytes": resident}


def gpu_memory(rows, uuid, pids):
    # nvidia-smi reports process usage in whole MiB. Never count unrelated processes.
    used = 0
    for row in rows.strip().splitlines():
        device, pid, mib = (s.strip() for s in row.split(","))
        if device == uuid and pid in pids:
            require(mib.isdecimal(), "gpu_memory_unavailable")
            used += int(mib)
    return used


def offload(log):
    counts = re.findall(r"\boffloaded (\d+)/(\d+) layers to GPU\b", log)
    require(len(counts) >= 3 and all(a == b and int(a) > 0 for a, b in counts)
            and len(set(counts)) == 1, "full_offload_unconfirmed")
    return int(counts[0][0])


def exercise(call, observe, gpu):
    # Compare anonymous RAM (no mmap) or dedicated VRAM before/after sleep.
    # A server flag or a visible GPU alone cannot establish residency.
    report = {}
    for phase in ("first", "idle", "cold", "warm", "overflow", "idle_again", "rewake"):
        idle = phase.startswith("idle")
        result = call("sleep" if idle else phase)
        if idle:
            require(result.get("sleeping") is True, "sleep_unconfirmed")
        elif phase == "overflow":
            require(result.get("overflow_refused") is True, "overflow_not_refused")
        else:
            elapsed = result.get("elapsed_ms")
            require(type(elapsed) is int and 0 <= elapsed <= 72000, "turn_timed_out")
        sample = observe()
        report[phase] = {**result, **sample}
        if not idle and gpu:
            require(sample["process_vram_mib"] > 0, "gpu_fallback")
        if idle:
            active = report["first" if phase == "idle" else "warm"]
            metric, minimum = ("process_vram_mib", 32) if gpu else ("anon_bytes", 32 * MIB)
            require(active[metric] - sample[metric] >= minimum, "idle_release_unconfirmed")
    return report


def run(args):
    env = settings(args)
    limit = int(env.get("TRIAL_GPU_HOST_BYTES", CPU_MODEL_LIMIT))
    headroom(limit + PROBE_LIMIT)
    staged = weights(args.model_sha256, args.gpu)
    project = "lf-zev-trial-" + secrets.token_hex(8)
    docker = ["/usr/bin/docker", "--host", "unix:///var/run/docker.sock"]
    compose = [*docker, "compose", "--project-name", project, "--env-file", "/dev/null",
               "-f", "compose.candidate.yaml"]
    if args.gpu:
        compose += ["-f", "compose.candidate-gpu.yaml"]

    def command(*cmd, timeout=30, logs=False, payload=None):
        output = subprocess.run(cmd, check=True, timeout=timeout, cwd=ROOT, capture_output=True,
                                env={"PATH": "/usr/bin:/bin", **env}, input=payload)
        return (output.stdout + (output.stderr if logs else b"")).decode("utf-8", "replace").strip()

    def image(reference):
        return command(*docker, "image", "inspect", "--format", "{{.Id}}", reference)

    require(image(args.worker_image_id) == args.worker_image_id, "worker_image_mismatch")
    expected = {"model": image(args.server_image), "probe": args.worker_image_id}
    require(re.fullmatch("sha256:" + SHA, expected["model"]), "local_server_required")
    command(*compose, "config", "-q")
    headroom(limit + PROBE_LIMIT)
    try:
        command(*compose, "up", "-d", "--no-build", "--pull", "never")
        ids = {service: command(*compose, "ps", "-q", service) for service in expected}

        def verify(service):
            identity = ids[service]
            require(re.fullmatch(SHA, identity), "candidate_missing")
            row, = json.loads(command(*docker, "inspect", identity))
            state = row["State"]
            require(row["Image"] == expected[service] and state["Running"] and not state["OOMKilled"]
                    and row["RestartCount"] == 0 and not row["HostConfig"]["PortBindings"]
                    and list(row["NetworkSettings"]["Networks"]) == [project + "_inference"],
                    "candidate_identity_changed")
            return cgroup(state["Pid"], identity)

        model, helper = verify("model"), verify("probe")
        memory(model, limit)
        memory(helper, PROBE_LIMIT)

        def observe():
            result = memory(model, limit)
            if args.gpu:
                rows = command("/usr/bin/nvidia-smi", "--query-compute-apps=gpu_uuid,pid,used_gpu_memory",
                               "--format=csv,noheader,nounits", timeout=5)
                result["process_vram_mib"] = gpu_memory(rows, args.gpu, (model / "cgroup.procs").read_text().split())
            return result

        def call(action, payload=None):
            if action in ("cold", "rewake"):
                headroom(limit)
            stdin = ["-i"] if payload is not None else []
            data = command(*docker, "exec", *stdin, ids["probe"], "python", "-B", "/opt/model_trial.py",
                           "--probe", action, payload=payload,
                           timeout=8 if action in {"ready", "status"} else 82)
            return json.loads(data)

        # A first readiness probe may race the native loader. Status checks never
        # retry a completion and never wake the model.
        started = time.monotonic()
        while True:
            try:
                require(call("ready") == {"ready": True}, "bad_readiness")
                break
            except subprocess.CalledProcessError:
                require(time.monotonic() - started < 90, "server_start_timeout")
                time.sleep(2)
        report = {"mode": "gpu" if args.gpu else "cpu", "model_sha256": args.model_sha256,
                  "project": project, "model_bytes": staged.st_size, "images": expected,
                  "samples": exercise(call, observe, args.gpu)}
        if args.gpu:
            report["offloaded_layers"] = offload(command(*docker, "logs", ids["model"], logs=True))
            report["sampled_max_process_vram_mib"] = max(s["process_vram_mib"] for s in report["samples"].values())
        def verify_trial():
            require(verify("model") == model and verify("probe") == helper, "runtime_changed")
            current = (ROOT / "models" / "chat.gguf").stat()
            require((staged.st_ino, staged.st_size, staged.st_ctime_ns) ==
                    (current.st_ino, current.st_size, current.st_ctime_ns), "staged_model_changed")

        verify_trial()
        report["probe"] = memory(helper, PROBE_LIMIT)
        report["model_peak_bytes"] = memory(model, limit)["peak_bytes"]
        require(args.gpu or report["model_peak_bytes"] <= VPS_LIMIT, "vps_budget_exceeded")
        if args.serve:
            from trial_listener import serve

            def invoke(path, body):
                verify_trial()
                state = call("status")
                require(type(state.get("is_sleeping")) is bool, "unknown_residency")
                if path == "/props":
                    return {**state, **observe()}
                if state["is_sleeping"]:
                    headroom(limit)
                response = call("invoke", json.dumps([path, body], ensure_ascii=False).encode())
                verify_trial()
                require(observe()["process_vram_mib"] > 0, "gpu_fallback")
                if state["is_sleeping"]:
                    require(offload(command(*docker, "logs", ids["model"], logs=True)) == report["offloaded_layers"],
                            "offload_changed")
                return response

            serve(invoke, report)
        return report
    finally:
        # Only the randomly named trial, with no external networks or volumes.
        command(*compose, "down", "--timeout", "8")


if __name__ == "__main__":
    if len(sys.argv) == 3 and sys.argv[1] == "--probe" and ROOT == Path("/opt") and Path("/.dockerenv").exists():
        print(json.dumps(probe(sys.argv[2])))
    else:
        parser = argparse.ArgumentParser(description=__doc__)
        parser.add_argument("--worker-image-id", required=True)
        parser.add_argument("--model-sha256", default=CPU_WEIGHTS)
        parser.add_argument("--server-image", default=CPU_SERVER)
        parser.add_argument("--gpu")
        parser.add_argument("--gpu-host-mib", type=int)
        parser.add_argument("--serve", action="store_true", help="Allow 15 minutes of local synthetic GPU requests after the trial")
        def terminate(*_):
            raise KeyboardInterrupt
        signal.signal(signal.SIGTERM, terminate)
        try:
            print(json.dumps(run(parser.parse_args()), sort_keys=True))
        except Refused as e:
            raise SystemExit("Candidate refused: " + str(e)) from None
        except Exception:
            raise SystemExit("Candidate failed or inconclusive. Verify trial cleanup before retrying.") from None
