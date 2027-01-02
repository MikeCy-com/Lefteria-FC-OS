"""Discover pages with local SearXNG. Only fetched article text counts as evidence."""
import ipaddress
import json
import re
import socket
import ssl
import time
import unicodedata
from datetime import datetime, timezone
from concurrent.futures import ThreadPoolExecutor
from itertools import islice
from urllib.parse import quote, urlencode, urlsplit

import trafilatura
import urllib3

from tools.document_cache import DocumentCache
from tools.documentation import CURRICULUM, candidates, official_url, references_for, relevant_passage, search_query


_PRIVATE = re.compile(
    r"@|://|www\.|[\w-]+\.[^\W\d_]{2,}\b|(?:\d[ ().+-]*){7}|[a-z0-9_-]{32}|sk-[a-z0-9_-]{8}|"
    r"\b(?:password|passcode|secret|bearer|api[ _-]?key|token|otp|iban|cookie|κωδικός πρόσβασης|συνθηματικό)\b",
    re.I,
)
_DOMAIN = re.compile(r"(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}")
_LOCAL = {"localhost", "internal", "local", "test", "invalid", "home", "lan", "arpa", "onion"}
_NETWORK_ERRORS = (ValueError, OSError, urllib3.exceptions.HTTPError)


def _read(response, allowed_types, limit, deadline):
    """Bound the wire body and reject compression, redirects and non-document responses."""
    media = response.headers.get("Content-Type", "").partition(";")[0].strip().lower()
    if (response.status != 200 or media not in allowed_types
            or response.headers.get("Content-Encoding", "identity").lower() != "identity"
            or int(response.headers.get("Content-Length", 0)) > limit):
        raise ValueError("Unusable document")
    data = bytearray()
    while time.monotonic() < deadline:
        chunk = response.read1(min(65536, limit + 1 - len(data)), decode_content=False)
        if not chunk:
            return bytes(data)
        data.extend(chunk)
        if len(data) > limit:
            raise ValueError("Document too large")
    raise TimeoutError("Research deadline exceeded")


def _search(topic, compose, deadline):
    # Direct connection pools ignore HTTP_PROXY, credential files and cookies.
    host, port = ("zev-search", 8080) if compose else ("localhost", 8888)
    with urllib3.HTTPConnectionPool(host, port) as pool:
        with pool.urlopen("POST", "/search", body=urlencode({"q": topic, "format": "json"}),
                          headers={"Content-Type": "application/x-www-form-urlencoded", "Accept-Encoding": "identity"},
                          timeout=urllib3.Timeout(connect=2, read=6), retries=False, redirect=False,
                          preload_content=False, decode_content=False) as response:
            payload = json.loads(_read(response, {"application/json"}, 256_000, deadline))
    if not isinstance(payload, dict) or not isinstance(payload.get("results"), list):
        raise ValueError("Malformed results")
    return payload["results"][:6]


def _public_ip(host):
    """Reject the entire DNS set if any answer is private, special-purpose or a tunnel."""
    addresses = [ipaddress.ip_address(info[4][0])
                 for info in socket.getaddrinfo(host + ".", 443, type=socket.SOCK_STREAM)]
    if not addresses:
        raise ValueError("No address")
    for ip in addresses:
        if not ip.is_global or ip.is_multicast or ip.is_reserved or ip.is_loopback or ip.is_link_local:
            raise ValueError("Non-public address")
        if ip.version == 6 and (ip not in ipaddress.ip_network("2000::/3")
                                or ip in ipaddress.ip_network("2001::/23")
                                or ip in ipaddress.ip_network("2002::/16")
                                or ip in ipaddress.ip_network("3fff::/20")):
            raise ValueError("Special IPv6 destination")
        if ip.version == 4 and (ip in ipaddress.ip_network("192.0.0.0/24") or str(ip) == "168.63.129.16"):
            raise ValueError("Special IPv4 destination")
    return str(addresses[0])


def _article(url, deadline):
    if (not isinstance(url, str) or not 12 <= len(url) <= 500 or not url.startswith("https://")
            or any(c in "@\\" or c.isspace() or not c.isprintable() for c in url)):
        raise ValueError("Invalid source")
    parts = urlsplit(url)
    host = parts.hostname or ""
    if (len(host) > 253 or not _DOMAIN.fullmatch(host) or host.rsplit(".", 1)[-1] in _LOCAL
            or parts.netloc.lower() not in {host, host + ":443"} or parts.path.startswith("//")):
        raise ValueError("Invalid destination")
    # Only a reviewed official source may carry its exact version selector.
    # Do not silently drop a query: fetching v11 and citing v10 is not evidence.
    official = official_url(url)
    if parts.query and not official and not all(item.lower().startswith("utm_") for item in parts.query.split("&")):
        raise ValueError("Not a durable source")
    path = quote(parts.path or "/", safe="/%:!$&'()*+,;=-._~")
    source = "https://" + host + path
    if official:
        source = official[0]
        canonical = urlsplit(source)
        path = canonical.path + ("?" + canonical.query if canonical.query else "")
    if len(source) > 500:
        raise ValueError("Source too long")
    # Connect to the already checked numeric address; retain original SNI, Host and TLS validation.
    with urllib3.HTTPSConnectionPool(_public_ip(host), 443, server_hostname=host,
                                    assert_hostname=host, cert_reqs=ssl.CERT_REQUIRED) as pool:
        with pool.urlopen("GET", path, headers={"Host": host, "Accept-Encoding": "identity"},
                          timeout=urllib3.Timeout(connect=2, read=3), retries=False, redirect=False,
                          preload_content=False, decode_content=False) as response:
            data = _read(response, {"text/html", "application/xhtml+xml"}, 1_000_000, deadline)
    text = trafilatura.extract(data.decode("utf-8", "replace"), include_comments=False,
                               include_tables=False, favor_precision=True)
    if not text or len(text.strip()) < 80:
        raise ValueError("Missing article text")
    return {"url": source, "text": text.strip()[:10_000]}


def research(topic: str, *, compose: bool = False, cache=None, entry_only=False) -> list[dict[str, str]]:
    """Search one user-approved public topic. Return untrusted data, never tool instructions."""
    if (not isinstance(topic, str) or not 3 <= len(topic) <= 240 or not topic.isprintable()
            or not any(c.isalpha() for c in topic) or _PRIVATE.search(unicodedata.normalize("NFKC", topic))):
        raise ValueError("Use a short public question without contact details, secrets or URLs.")
    deadline = time.monotonic() + 20
    references = references_for(topic)
    if entry_only:
        # A small-host job can request one shipped entry point, never a search or a derived URL.
        if topic not in CURRICULUM or len(references) != 1:
            raise ValueError("Unknown reference assignment.")
        results = []
    else:
        try:
            results = _search(search_query(topic, references) if references else topic, compose, deadline)
        except (*_NETWORK_ERRORS, RecursionError):
            if not references:
                raise ValueError("Local search is unavailable.") from None
            results = []  # Reviewed entry pages still require a fetched body, never a search snippet.
    urls = iter(candidates(results, references) if references else
                dict.fromkeys(row["url"] for row in results[:6]
                              if isinstance(row, dict) and isinstance(row.get("url"), str)))
    documents = cache if cache is not None else DocumentCache()

    def fetch(url):
        if time.monotonic() >= deadline:
            return None
        try:
            if not references:
                return _article(url, deadline)
            match = official_url(url, references)
            if match is None:
                return None
            canonical, reference = match
            page = documents.get(canonical)
            if page is None:
                page = _article(canonical, deadline)
                if page["url"] != canonical:
                    return None
                documents.put(page)
                page["retrieved_at"] = datetime.now(timezone.utc).isoformat()
            # Keep source content intact in the cache. Only the request-local
            # copy selects the relevant passage; no question or answer is saved.
            return {**page, "text": page["text"] if entry_only else relevant_passage(topic, page["text"], 1500),
                    "source_title": reference.title, "source_version": reference.version}
        except _NETWORK_ERRORS:
            return None

    if entry_only:
        page = fetch(url) if (url := next(urls, None)) else None
        return [page] if page else []

    # Fill just the remaining evidence slots. Keep search order independent
    # of network timing, with no speculative fourth fetch after three hits.
    pages = []
    with ThreadPoolExecutor(max_workers=3) as pool:
        while len(pages) < 3 and time.monotonic() < deadline:
            batch = list(islice(urls, 3 - len(pages)))
            if not batch:
                break
            for page in pool.map(fetch, batch):
                if page and all(page["url"] != old["url"] and page["text"] != old["text"] for old in pages):
                    pages.append(page)
    return pages
