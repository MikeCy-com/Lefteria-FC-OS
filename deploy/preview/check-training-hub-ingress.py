#!/usr/bin/env python3
"""Credential-free negative ingress checks of the dedicated HTTPS preview.
Never performs an authenticated operation, follows redirects or prints bodies.
"""
import http.client
import ssl
import sys

HOST = "srv1649602.hstgr.cloud"
PORT = 8443
BASE = "/api/mobile/hub/training-achievements"
ADMIN = "/api/admin/hub/training-educational-release"
ROUTES = (
    ("GET", BASE), ("POST", BASE + "/share"),
    ("POST", BASE + "/guardian/consent"), ("POST", BASE + "/guardian/share"),
    ("POST", BASE + "/guardian/earned"), ("GET", BASE + "/celebrations"),
    ("POST", BASE + "/celebrations/acknowledge"),
)
ORIGIN = f"https://{HOST}:{PORT}"


def cases():
    for method, path in ROUTES:
        yield method, path, 401, True
        yield "POST" if method == "GET" else "GET", path, 404, False
        yield method, path + "/extra", 404, False
    yield "POST", ADMIN, 401, False
    yield "GET", ADMIN, 404, False
    yield "POST", ADMIN + "/extra", 404, False


def verify_response(response, status, bearer):
    if response.status != status:
        return False
    if "no-store" not in (response.getheader("Cache-Control") or "").lower():
        return False
    if "noindex" not in (response.getheader("X-Robots-Tag") or "").lower():
        return False
    if (response.getheader("X-Content-Type-Options") or "").lower() != "nosniff":
        return False
    challenge = (response.getheader("WWW-Authenticate") or "").lower()
    if "basic" in challenge or (bearer and not challenge.startswith("bearer")):
        return False
    return True


def run(connection_factory=None):
    if connection_factory is None:
        context = ssl.create_default_context()
        connection_factory = lambda: http.client.HTTPSConnection(HOST, PORT, timeout=10, context=context)
    failures = 0
    for method, path, status, bearer in cases():
        connection = connection_factory()
        headers = {"Accept": "application/json", "Cache-Control": "no-store"}
        body = None
        if method == "POST":
            headers.update({"Content-Type": "application/json", "Origin": ORIGIN, "X-Lefteria-Admin": "1"})
            body = '{"operation":"read"}' if path == ADMIN else '{}'
        try:
            connection.request(method, path, body=body, headers=headers)
            response = connection.getresponse()
            ok = verify_response(response, status, bearer)
            print(f"{'PASS' if ok else 'FAIL'} {method} {path}: {response.status} (expected {status})")
            failures += not ok
        except (OSError, http.client.HTTPException):
            # No exception detail, response body, cookies or headers are printed.
            print(f"FAIL {method} {path}: transport failure")
            failures += 1
        finally:
            connection.close()
    return int(failures != 0)


if __name__ == "__main__":
    if len(sys.argv) != 1:
        print("No arguments accepted; target is the dedicated HTTPS preview.", file=sys.stderr)
        sys.exit(2)
    sys.exit(run())
