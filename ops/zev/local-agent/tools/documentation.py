"""Reviewed public references, not model-generated instructions or a training corpus.

Routing uses only an already approved public question. Installed versions are a
source baseline, not evidence of what is deployed. Rolling manuals must still be
checked against the project's lockfiles before applying an example.
"""
from dataclasses import dataclass
import re
import unicodedata
from urllib.parse import parse_qsl, quote, unquote, urlsplit

REVISION = "2027-01-02.1"


@dataclass(frozen=True)
class Reference:
    key: str
    title: str
    version: str
    root: str
    entry: str
    aliases: tuple[str, ...]
    view: str = ""


REFERENCES = (
    Reference("aspnet", "Microsoft ASP NET Core", "10.0", "https://learn.microsoft.com/en-us/aspnet/core/",
              "fundamentals/", ("asp net", "asp.net", ".net", "dotnet"), "aspnetcore-10.0"),
    Reference("csharp", "Microsoft C#", "rolling; repository SDK 10.0.402",
              "https://learn.microsoft.com/en-us/dotnet/csharp/", "",
              ("c#", "csharp", "c sharp")),
    Reference("sveltekit", "SvelteKit", "rolling; repository 3.7.0", "https://svelte.dev/docs/kit/",
              "load", ("sveltekit", "svelte kit")),
    Reference("svelte", "Svelte", "rolling; repository 5.57.2", "https://svelte.dev/docs/svelte/",
              "overview", ("svelte",)),
    Reference("typescript", "TypeScript Handbook", "rolling; project major 6",
              "https://www.typescriptlang.org/docs/", "handbook/2/narrowing", ("typescript", "type script")),
    Reference("python", "Python", "3.12", "https://docs.python.org/3.12/",
              "library/asyncio.html", ("python", "asyncio")),
    Reference("postgresql", "PostgreSQL", "18", "https://www.postgresql.org/docs/18/",
              "using-explain.html", ("postgresql", "postgres", "sql")),
    Reference("unity", "Unity", "6000.3", "https://docs.unity.com/en-us/engine/6000.3/",
              "manual", ("unity",)),
    Reference("web", "MDN Web Docs", "web standards; rolling", "https://developer.mozilla.org/en-US/docs/Web/",
              "JavaScript/Guide", ("javascript", "html", "css", "web api", "web audio")),
    Reference("greek", "Greek school grammar", "Modern Greek reference",
              "https://ebooks.edu.gr/ebooks/v/html/8547/2009/Grammatiki_E-STDimotikou_html-apli/",
              "index_F2.html", ("greek grammar", "greek spelling", "greek orthography", "greek punctuation",
                                "ελληνικη γραμματικη", "γραμματικη", "ορθογραφια", "τονισμος", "στιξη")),
)

# Fixed public vocabulary only. Never derive an outbound curriculum from code,
# exception messages, user history, private records, or model-written lessons.
CURRICULUM = (
    "Python 3.12 asyncio task cancellation timeouts official documentation",
    "ASP NET Core 10 dependency injection background services official documentation",
    "PostgreSQL 18 query planning EXPLAIN indexes official documentation",
    "Svelte 5 state derived effects official documentation",
    "SvelteKit loading data performance official documentation",
    "TypeScript narrowing discriminated unions official documentation",
    "Unity 6000.3 profiling performance official documentation",
    "Greek grammar orthography punctuation agreement official reference",
)


def normalized(value):
    return "".join(c for c in unicodedata.normalize("NFD", value.casefold())
                   if not unicodedata.combining(c)).replace("ς", "σ")


def references_for(topic):
    """At most two matching families. A subject match never grants public consent."""
    words = normalized(topic)
    found = [ref for ref in REFERENCES if any(
        re.search(r"(?<!\w)" + re.escape(normalized(alias)) + r"(?!\w)", words) for alias in ref.aliases)]
    # Kit is the more precise family when both spellings appear.
    if any(ref.key == "sveltekit" for ref in found):
        found = [ref for ref in found if ref.key != "svelte"]
    return tuple(found[:2])


def official_url(value, references=REFERENCES):
    """Canonicalize only exact reviewed hosts/paths and the pinned Microsoft view.

    Search results can suggest locations but cannot extend this allowlist. Reject
    dot segments and encoded separators before checking the versioned path.
    """
    if (not isinstance(value, str) or not 12 <= len(value) <= 500 or not value.startswith("https://")
            or any(c in "@\\" or c.isspace() or not c.isprintable() for c in value)):
        return None
    try:
        parts = urlsplit(value)
        decoded = unquote(parts.path, errors="strict")
        if (parts.netloc != parts.hostname or parts.fragment and len(parts.fragment) > 160
                or "\\" in decoded or "%" in decoded or "//" in decoded
                or any(c.isspace() or not c.isprintable() for c in decoded)
                or any(segment in {".", ".."} for segment in decoded.split("/"))):
            return None
        # Encoded path delimiters cannot smuggle a different routing boundary.
        if decoded.count("/") != parts.path.count("/"):
            return None
        path = quote(decoded, safe="/:!$&'()*+,;=-._~")
        for ref in references:
            root = urlsplit(ref.root)
            if parts.hostname != root.hostname or not path.startswith(root.path):
                continue
            meaningful = [(key, val) for key, val in parse_qsl(parts.query, keep_blank_values=True)
                          if not key.lower().startswith("utm_")]
            expected = [("view", ref.view)] if ref.view else []
            if meaningful and meaningful != expected:
                return None
            query = "?view=" + ref.view if ref.view else ""
            return "https://" + root.hostname + path + query, ref
    except (ValueError, UnicodeError):
        pass
    return None


def search_query(topic, references):
    sites = " OR ".join("site:" + ref.root.removeprefix("https://") for ref in references)
    return "(" + sites + ") " + topic


def candidates(rows, references):
    """Keep search order, then use a reviewed entry page if search found no evidence."""
    urls = []
    for row in rows[:6]:
        match = official_url(row.get("url"), references) if isinstance(row, dict) else None
        if match and match[0] not in urls:
            urls.append(match[0])
    for ref in references:
        match = official_url(ref.root + ref.entry, (ref,))
        if match and match[0] not in urls:
            urls.append(match[0])
    return urls[:6]


def relevant_passage(topic, text, limit=9000):
    """An extractive window retains exact source text, including code punctuation."""
    if len(text) <= limit:
        return text
    terms = {term for term in re.findall(r"\w+", normalized(topic)) if len(term) >= 3}
    starts = list(range(0, len(text) - limit, limit // 2)) + [len(text) - limit]
    return max((text[start:start + limit] for start in starts),
               key=lambda window: sum(term in normalized(window) for term in terms))
