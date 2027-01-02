"""Small expendable cache of fetched public manuals, never conversations or queries."""
from contextlib import contextmanager
from datetime import datetime, timezone
from pathlib import Path
import sqlite3
import tempfile
import time

from tools.documentation import REVISION, official_url

MAX_ENTRIES = 24
MAX_TEXT = 10_000
TTL_SECONDS = 6 * 60 * 60


class DocumentCache:
    def __init__(self, path=None, clock=time.time):
        self.path = Path(path) if path is not None else Path(tempfile.gettempdir()) / "zev-official-docs-v1.sqlite3"
        self.clock = clock

    @contextmanager
    def _connect(self):
        # Each operation has its own connection: the three bounded fetch threads
        # share no connection, WAL or growing in-memory state.
        connection = sqlite3.connect(self.path, timeout=0.1)
        try:
            connection.execute("PRAGMA page_size=4096")
            connection.execute("PRAGMA max_page_count=256")  # 1 MiB database; bounded rollback journal.
            connection.execute("PRAGMA cache_size=-128")
            connection.execute("CREATE TABLE IF NOT EXISTS documents (url TEXT PRIMARY KEY, "
                               "revision TEXT NOT NULL, fetched REAL NOT NULL, body TEXT NOT NULL)")
            now = self.clock()
            connection.execute("DELETE FROM documents WHERE revision != ? OR fetched <= ? OR fetched > ?",
                               (REVISION, now - TTL_SECONDS, now))
            with connection:
                yield connection
        finally:
            connection.close()

    @staticmethod
    def _valid(url, text):
        match = official_url(url)
        return (match is not None and match[0] == url and isinstance(text, str)
                and 80 <= len(text) <= MAX_TEXT
                and not any(ord(c) < 32 and c not in "\r\n\t" for c in text))

    def get(self, url):
        if not official_url(url):
            return None
        try:
            with self._connect() as connection:
                row = connection.execute("SELECT body, fetched FROM documents WHERE url=?", (url,)).fetchone()
            if row and self._valid(url, row[0]):
                return {"url": url, "text": row[0], "retrieved_at":
                        datetime.fromtimestamp(row[1], timezone.utc).isoformat()}
        except (OSError, sqlite3.Error, ValueError, OverflowError):
            pass
        return None

    def put(self, page):
        url, text = page.get("url"), page.get("text")
        if not self._valid(url, text):
            return
        try:
            with self._connect() as connection:
                # Evict before inserting so a full cache can always admit a page.
                connection.execute("DELETE FROM documents WHERE url IN (SELECT url FROM documents "
                                   "WHERE url != ? ORDER BY fetched DESC, url LIMIT -1 OFFSET ?)",
                                   (url, MAX_ENTRIES - 1))
                connection.execute("INSERT OR REPLACE INTO documents VALUES (?,?,?,?)",
                                   (url, REVISION, self.clock(), text))
        except (OSError, sqlite3.Error):
            pass  # An unwritable/full cache never prevents a live bounded read.
