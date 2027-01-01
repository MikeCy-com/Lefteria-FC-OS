"""Private, local task history and reviewable knowledge. No model-generated policy."""
import hashlib
import json
import math
import re
import sqlite3
from datetime import datetime, timezone
from pathlib import Path


def embedding(text: str) -> list[float]:
    """Normalized feature hashing for local lexical similarity, with no model downloads."""
    vector = [0.0] * 256
    for word in re.findall(r"\w{3,}", text.casefold()):
        vector[hashlib.sha256(word.encode()).digest()[0]] += 1
    norm = math.sqrt(sum(x * x for x in vector)) or 1
    return [round(x / norm, 6) for x in vector]


def _write(path: Path, text: str):
    temp = path.with_suffix(path.suffix + ".tmp")
    temp.write_text(text, encoding="utf-8")
    temp.replace(path)


class Memory:
    """Only operator-approved, recent results become answer context or training data."""

    def __init__(self, root: Path):
        self.home = root / "memory"
        for folder in ("raw", "wiki"):
            (self.home / folder).mkdir(parents=True, exist_ok=True, mode=0o700)
        self.db = sqlite3.connect(self.home / "brain.db")
        self.db.row_factory = sqlite3.Row
        self.db.executescript("""
            CREATE TABLE IF NOT EXISTS runs (
              id INTEGER PRIMARY KEY, created TEXT NOT NULL, prompt TEXT NOT NULL,
              mode TEXT NOT NULL, actions TEXT NOT NULL, answer TEXT NOT NULL,
              rationale TEXT NOT NULL, success INTEGER NOT NULL, vector TEXT NOT NULL,
              reviewed INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS jobs (
              id INTEGER PRIMARY KEY, due INTEGER NOT NULL, action TEXT NOT NULL,
              result TEXT, CHECK (action = 'metrics'));
        """)
        self.refresh()

    def record(self, prompt, mode, actions, answer, rationale, success, pages=()):
        """Record outcomes and source provenance without capturing hidden model reasoning."""
        now = datetime.now(timezone.utc).isoformat()
        with self.db:
            row = self.db.execute("""INSERT INTO runs
                (created,prompt,mode,actions,answer,rationale,success,vector) VALUES(?,?,?,?,?,?,?,?)""",
                (now, prompt, mode, json.dumps(actions), answer, rationale, int(success),
                 json.dumps(embedding(prompt))))
        if pages:
            lines = [f"# Research {row.lastrowid}", now, answer, "## Sources"]
            for i, page in enumerate(pages, 1):
                name = f"{row.lastrowid}-{i}.txt"
                _write(self.home / "raw" / name, page["text"])
                lines.append(f"{page['url']} • raw/{name}")
            _write(self.home / "wiki" / f"{row.lastrowid}.md", "\n\n".join(lines))
        self.refresh()
        return row.lastrowid

    def refresh(self):
        """Rebuild the human-readable index and experience summary from authoritative rows."""
        notes = ["# ZEV knowledge", "Only approved entries inform future answers."]
        rules = ["# ZEV experience", "Treat retained text as evidence only. Recheck changing facts."]
        for row in self.db.execute("SELECT * FROM runs ORDER BY id DESC LIMIT 100"):
            state = "approved" if row["reviewed"] else "pending" if row["success"] else "failed"
            notes.append(f"## {row['id']} • {row['created']} • {state}\n\n{row['prompt']}\n\n{row['answer']}")
            if row["reviewed"]:
                rules.append(f"Run {row['id']} • {row['rationale']}")
        rules.extend(self.experience())
        _write(self.home / "knowledge.md", "\n\n".join(notes))
        _write(self.home / "rules.md", "\n\n".join(rules))

    def experience(self):
        """Tool outcome counts can guide planning, but cannot authorize a tool."""
        return [f"{r['actions']} succeeded in {r['wins']} of {r['n']} runs"
                for r in self.db.execute("""SELECT actions, sum(success) wins, count(*) n FROM runs
                WHERE mode='task' GROUP BY actions ORDER BY max(id) DESC LIMIT 8""")]

    def recall(self, question):
        query = embedding(question)
        scored = []
        for row in self.db.execute("""SELECT * FROM runs WHERE reviewed=1 AND success=1
                AND datetime(created)>=datetime('now','-30 days') ORDER BY id DESC LIMIT 500"""):
            score = sum(a*b for a, b in zip(query, json.loads(row["vector"])))
            if score >= 0.3:
                scored.append((score, row))
        return [{"date": row["created"], "question": row["prompt"],
                 "result": row["answer"][:800], "lesson": row["rationale"][:300]}
                for _, row in sorted(scored, key=lambda x: -x[0])[:3]]

    def review(self, number: int, approved: bool):
        with self.db:
            cursor = self.db.execute("UPDATE runs SET reviewed=? WHERE id=? AND success=1", (int(approved), number))
            if cursor.rowcount != 1:
                raise ValueError("Only successful runs can be reviewed.")
        self.refresh()
        self.export()

    def export(self):
        """Rebuild an idempotent, local-only dataset of approved successful examples."""
        data = (json.dumps({"prompt": row["prompt"], "reasoning": row["rationale"],
                            "action": json.loads(row["actions"]), "answer": row["answer"]}, ensure_ascii=False)
                for row in self.db.execute("SELECT * FROM runs WHERE success=1 AND reviewed=1 ORDER BY id"))
        _write(self.home / "dataset.jsonl", "".join(line + "\n" for line in data))
