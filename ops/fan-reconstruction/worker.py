"""One private three-frame reconstruction at a time. Never log inputs or results."""
import argparse
import json
import math
import os
from pathlib import Path
import resource
import selectors
import signal
import struct
import subprocess
import sys
import time

import psycopg
from psycopg.types.json import Jsonb


SITE = "limassol-tsirion"
GEOMETRY = Path(__file__).resolve().with_name("geometry.py")
MAX_FRAME = 3 * 1024 * 1024
MAX_OUTPUT = 1024 * 1024
WALL_SECONDS = 120
CHILD_ENV = {
    "OPENBLAS_NUM_THREADS": "1",
    "OMP_NUM_THREADS": "1",
    "OPENCV_FOR_THREADS_NUM": "1",
}


def _limits():
    for kind, maximum in (
        (resource.RLIMIT_AS, 2 * 1024**3),
        (resource.RLIMIT_CPU, 90),
        (resource.RLIMIT_FSIZE, 0),
        (resource.RLIMIT_CORE, 0),
        (resource.RLIMIT_NOFILE, 64),
    ):
        _, hard = resource.getrlimit(kind)
        limit = maximum if hard == resource.RLIM_INFINITY else min(maximum, hard)
        resource.setrlimit(kind, (limit, limit))


def _packet(frames):
    if len(frames) != 3:
        raise ValueError()
    body = bytearray()
    for frame in frames:
        if not isinstance(frame, bytes) or not 64 <= len(frame) <= MAX_FRAME:
            raise ValueError()
        if not frame.startswith(b"\xff\xd8") or not frame.endswith(b"\xff\xd9"):
            raise ValueError()
        body.extend(struct.pack(">I", len(frame)))
        body.extend(frame)
    return body


def _exchange(process, packet):
    # Bound both pipes. communicate() would first accumulate arbitrary child output.
    remaining = memoryview(packet)
    output = bytearray()
    deadline = time.monotonic() + WALL_SECONDS
    with selectors.DefaultSelector() as selector:
        os.set_blocking(process.stdin.fileno(), False)
        os.set_blocking(process.stdout.fileno(), False)
        selector.register(process.stdin, selectors.EVENT_WRITE)
        selector.register(process.stdout, selectors.EVENT_READ)
        while selector.get_map():
            timeout = deadline - time.monotonic()
            if timeout <= 0:
                raise TimeoutError()
            for key, _ in selector.select(timeout):
                if key.fileobj is process.stdin:
                    sent = os.write(key.fd, remaining[:65536])
                    remaining = remaining[sent:]
                    if not remaining:
                        selector.unregister(process.stdin)
                        process.stdin.close()
                else:
                    block = os.read(key.fd, 65536)
                    if not block:
                        selector.unregister(process.stdout)
                    output.extend(block)
                    if len(output) > MAX_OUTPUT:
                        raise ValueError()
    if process.wait(timeout=max(0, deadline - time.monotonic())) != 0:
        raise ValueError()
    return output


def _strict_object(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError()
    return result


def _result(output):
    if not 0 < len(output) <= MAX_OUTPUT:
        raise ValueError()
    result = json.loads(output, object_pairs_hook=_strict_object)
    if result == {"status": "insufficient"}:
        return "insufficient", None
    if (not isinstance(result, dict) or set(result) not in ({"status", "points"}, {"status", "points", "cameras"})
            or result["status"] != "ready"):
        raise ValueError()
    points = result["points"]
    if not isinstance(points, list) or not 32 <= len(points) <= 4096:
        raise ValueError()
    for point in points:
        if not isinstance(point, list) or len(point) != 6:
            raise ValueError()
        if not all(type(v) in (float, int) and math.isfinite(v) and abs(v) <= 10000 for v in point[:3]):
            raise ValueError()
        if not all(type(v) is int and 0 <= v <= 255 for v in point[3:]):
            raise ValueError()
    if "cameras" in result:
        cameras = result["cameras"]
        if (not isinstance(cameras, list) or len(cameras) != 9 or not all(
                type(v) in (float, int) and math.isfinite(v) and abs(v) <= 100 for v in cameras)):
            raise ValueError()
        return "ready", {"points": points, "cameras": cameras}
    return "ready", points


def reconstruct(frames):
    try:
        packet = _packet(frames)
        # No shell, inherited descriptors, credentials, site, owner or job identifier.
        with subprocess.Popen(
            [sys.executable, "-I", "-B", str(GEOMETRY)],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            env=CHILD_ENV, close_fds=True, bufsize=0, start_new_session=True, preexec_fn=_limits,
        ) as process:
            try:
                return _result(_exchange(process, packet))
            finally:
                if process.poll() is None:
                    try:
                        os.killpg(process.pid, signal.SIGKILL)
                    except ProcessLookupError:
                        pass
    except Exception:
        # A decoder failure is terminal. Lost workers are retried by the database lease.
        return "failed", None


def _connection(dsn):
    return psycopg.connect(
        dsn, autocommit=True, connect_timeout=5, application_name="footvers_reconstruction",
        options="-c statement_timeout=15000 -c lock_timeout=3000",
    )


def work_once(dsn):
    with _connection(dsn) as db:
        row = db.execute("SELECT token,frames FROM footvers_worker.claim(%s)", (SITE,), binary=True).fetchone()
    if row is None:
        return False
    token, frames = row
    del row
    status, points = reconstruct(frames)
    del frames
    with _connection(dsn) as db:
        # A false receipt means the lease, owner, consent or site was revoked.
        # Discard the result in every case. The worker has no read-back capability.
        db.execute(
            "SELECT footvers_worker.finish(%s,%s,%s,%s)",
            (SITE, token, status, Jsonb(points) if points is not None else None),
        ).fetchone()
    return True


def main():
    parser = argparse.ArgumentParser(description="Process private FootVers reconstruction leases.")
    parser.add_argument("--once", action="store_true", help="Claim at most one eligible job and exit.")
    args = parser.parse_args()
    if (os.getenv("FOOTVERS_RECONSTRUCTION_ENABLED") != "true" or
            os.getenv("FOOTVERS_RECONSTRUCTION_SITE") != SITE):
        return 0
    dsn = os.getenv("FOOTVERS_RECONSTRUCTION_DSN")
    if not dsn or not dsn.strip():
        print("Private reconstruction is not configured.", file=sys.stderr)
        return 2
    resource.setrlimit(resource.RLIMIT_CORE, (0, 0))
    while True:
        try:
            worked = work_once(dsn)
        except Exception:
            print("Private reconstruction is temporarily unavailable.", file=sys.stderr)
            if args.once:
                return 1
            time.sleep(20)
            continue
        if args.once:
            return 0
        if not worked:
            time.sleep(5)


if __name__ == "__main__":
    sys.exit(main())
