"""Bounded fan-content-v1 inputs and literal rules. No provider or media decoding."""
import base64
from dataclasses import dataclass
import json
import math
import unicodedata
import uuid

PROFILE = "fan-content-v1"
VIDEO_LIMIT = 25 * 1024 * 1024
IMAGE_LIMIT = 1024 * 1024
AUDIO_LIMIT = 2 * 1024 * 1024
MAX_TRANSCRIPT = 8000
MAX_FRAMES = 61
ERRORS = frozenset({"provider_unavailable", "provider_invalid_response",
                    "video_analysis_unavailable", "media_invalid", "analysis_unavailable"})
IMAGE_CATEGORIES = frozenset({"sexual", "violence", "violence/graphic", "self-harm",
                              "self-harm/intent", "self-harm/instructions"})
CATEGORIES = IMAGE_CATEGORIES | frozenset({"sexual/minors", "harassment", "harassment/threatening",
                                          "hate", "hate/threatening", "illicit", "illicit/violent"})
COVERAGE = frozenset({"text", "images", "video_frames", "video_audio"})


class AnalysisError(Exception):
    """Only a fixed safe code may cross a logging/database boundary."""
    def __init__(self, code="analysis_unavailable", retry=False):
        if code not in ERRORS:
            raise ValueError("Unknown error code")
        super().__init__(code)
        self.code, self.retry = code, retry


def strict_json(data):
    def pairs(items):
        result = {}
        for key, value in items:
            if key in result:
                raise ValueError("Duplicate JSON key")
            result[key] = value
        return result

    def constant(_):
        raise ValueError("Nonfinite JSON number")

    return json.loads(data, object_pairs_hook=pairs, parse_constant=constant)


def strict_uuid(value):
    if not isinstance(value, str) or str(uuid.UUID(value)) != value or uuid.UUID(value).int == 0:
        raise ValueError("Invalid identity")
    return value


def bounded_int(value, lower, upper):
    return type(value) is int and lower <= value <= upper


def tokens(value):
    """Literal Unicode token/phrase matching, with no transliteration or admin regex.

    NFKC folds presentation variants; casefold includes Greek final sigma.
    Decomposed accents/format characters disappear. Punctuation separates words.
    Original display text is never rewritten or sent back to persistence.
    """
    folded = unicodedata.normalize("NFD", unicodedata.normalize("NFKC", value).casefold())
    clean = []
    for char in folded:
        kind = unicodedata.category(char)
        if kind.startswith("M") or kind == "Cf":
            continue
        clean.append(char if char.isalnum() else " ")
    return tuple("".join(clean).split())


def word_match(text, terms):
    haystack = tokens(text)
    for term in terms:
        needle = tokens(term)
        if needle and any(haystack[i:i + len(needle)] == needle
                          for i in range(len(haystack) - len(needle) + 1)):
            return True
    return False


def jpeg(value):
    return isinstance(value, bytes) and 4 <= len(value) <= IMAGE_LIMIT and \
        value.startswith(b"\xff\xd8") and value.endswith(b"\xff\xd9")


def decode_bytes(value, maximum):
    if not isinstance(value, str) or len(value) > math.ceil(maximum / 3) * 4 * 1.02 + 128:
        raise ValueError("Invalid binary envelope")
    # PostgreSQL encode(base64) inserts linefeeds. Other whitespace is invalid.
    raw = base64.b64decode(value.replace("\n", ""), validate=True)
    if not 0 < len(raw) <= maximum:
        raise ValueError("Invalid binary length")
    return raw


@dataclass(frozen=True, repr=False)
class Video:
    id: str
    mp4: bytes
    duration_ms: int


@dataclass(frozen=True, repr=False)
class Claim:
    job_id: str
    lease: str
    post_id: str
    post_revision: int
    policy_version: int
    body: str
    blocked_terms: tuple
    review_categories: frozenset
    images: tuple
    video: Video | None
    attempts: int


def claim_payload(value):
    required = {"job_id", "lease", "post_id", "post_revision", "policy_version", "body",
                "blocked_terms", "review_categories", "images", "video", "attempts"}
    if not isinstance(value, dict) or set(value) != required:
        raise ValueError("Invalid claim")
    for key in ("job_id", "lease", "post_id"):
        strict_uuid(value[key])
    if not all(bounded_int(value[key], 1, 2147483647) for key in ("post_revision", "policy_version")) or \
            not bounded_int(value["attempts"], 1, 3):
        raise ValueError("Invalid claim version")
    body, terms, categories = value["body"], value["blocked_terms"], value["review_categories"]
    if not isinstance(body, str) or len(body) > 2000 or any(unicodedata.category(c) == "Cs" for c in body):
        raise ValueError("Invalid body")
    if not isinstance(terms, list) or len(terms) > 100 or any(
            not isinstance(term, str) or not 1 <= len(term) <= 80 or not tokens(term) for term in terms):
        raise ValueError("Invalid literal rules")
    if not isinstance(categories, list) or not 1 <= len(categories) <= len(CATEGORIES) or \
            any(not isinstance(c, str) or c not in CATEGORIES for c in categories) or len(set(categories)) != len(categories) or "sexual/minors" not in categories:
        raise ValueError("Invalid categories")
    if not isinstance(value["images"], list) or len(value["images"]) > 4:
        raise ValueError("Invalid images")
    images, slots = [], set()
    for image in value["images"]:
        if not isinstance(image, dict) or set(image) != {"slot", "jpeg"} or not bounded_int(image["slot"], 1, 4) or image["slot"] in slots:
            raise ValueError("Invalid image slot")
        data = decode_bytes(image["jpeg"], IMAGE_LIMIT)
        if not jpeg(data):
            raise ValueError("Invalid JPEG")
        slots.add(image["slot"])
        images.append(data)
    video = None
    if value["video"] is not None:
        item = value["video"]
        if not isinstance(item, dict) or set(item) != {"id", "mp4", "duration_ms"} or not bounded_int(item["duration_ms"], 1, 60000):
            raise ValueError("Invalid video")
        data = decode_bytes(item["mp4"], VIDEO_LIMIT)
        if len(data) < 12 or data[4:8] != b"ftyp":
            raise ValueError("Invalid MP4")
        video = Video(strict_uuid(item["id"]), data, item["duration_ms"])
    return Claim(value["job_id"], value["lease"], value["post_id"], value["post_revision"],
                 value["policy_version"], body, tuple(terms), frozenset(categories), tuple(images), video, value["attempts"])


def sample_indices(timestamps):
    """First decoded frame at/after each second, plus the final decoded frame."""
    result, next_ms = [], 0
    for index, timestamp in enumerate(timestamps):
        if timestamp >= next_ms:
            result.append(index)
            next_ms += 1000
    if timestamps and (not result or result[-1] != len(timestamps) - 1):
        result.append(len(timestamps) - 1)
    return result
