import contextlib
import importlib.util
import io
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location("training_ingress", Path(__file__).with_name("check-training-hub-ingress.py"))
smoke = importlib.util.module_from_spec(spec)
spec.loader.exec_module(smoke)


class Response:
    def __init__(self, status, headers):
        self.status = status
        self.headers = headers

    def getheader(self, name):
        return self.headers.get(name)


def response(status=401, challenge="Bearer"):
    return Response(status, {"Cache-Control": "no-store", "X-Robots-Tag": "noindex, nofollow",
                             "X-Content-Type-Options": "nosniff", "WWW-Authenticate": challenge})


class TrainingIngressTests(unittest.TestCase):
    def test_exact_route_matrix_and_preview_only_target(self):
        cases = list(smoke.cases())
        self.assertEqual(len(cases), 24)
        self.assertEqual(len({(method, path) for method, path, _, _ in cases}), len(cases))
        self.assertEqual(smoke.ORIGIN, "https://srv1649602.hstgr.cloud:8443")
        self.assertEqual(sum(status == 401 for _, _, status, _ in cases), 8)
        self.assertTrue(all(path.startswith("/api/mobile/hub/training-achievements") or
                            path.startswith(smoke.ADMIN) for _, path, _, _ in cases))

    def test_fail_closed_on_unexpected_success_missing_headers_or_basic(self):
        self.assertTrue(smoke.verify_response(response(), 401, True))
        self.assertFalse(smoke.verify_response(response(200), 401, True))
        self.assertFalse(smoke.verify_response(response(challenge="Basic"), 401, True))
        self.assertFalse(smoke.verify_response(response(challenge=""), 401, True))
        self.assertTrue(smoke.verify_response(response(404, ""), 404, False))
        for header in ("Cache-Control", "X-Robots-Tag", "X-Content-Type-Options"):
            invalid = response()
            del invalid.headers[header]
            self.assertFalse(smoke.verify_response(invalid, 401, True))

    def test_matrix_has_no_credentials_or_writes_and_never_redirects(self):
        observed = []
        expected = {(method, path): (status, bearer) for method, path, status, bearer in smoke.cases()}

        class Connection:
            def request(self, method, path, body, headers):
                self.key = (method, path)
                observed.append(self.key)
                if "Authorization" in headers or "Cookie" in headers:
                    raise AssertionError("Unexpected credentials")
                if method == "POST":
                    assert body in ("{}", '{"operation":"read"}')
                else:
                    assert body is None

            def getresponse(self):
                status, bearer = expected[self.key]
                return response(status, "Bearer" if bearer else "")

            def close(self):
                pass

        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(smoke.run(Connection), 0)
        self.assertEqual(observed, list(expected))

        class Redirect(Connection):
            def getresponse(self):
                return response(302, "")

        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(smoke.run(Redirect), 1)
