"""Opt-in local Qwen2.5 experiment. Never loads an active adapter or contacts the app."""
import argparse
from contextlib import closing, contextmanager
from datetime import datetime, timedelta, timezone
import hashlib
import json
import math
import os
from pathlib import Path
import re
import sqlite3
import unicodedata

os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
                  TOKENIZERS_PARALLELISM="false")
FILES = ("adapter_config.json", "adapter_model.safetensors")
SOURCE = re.compile(r"https://(?:[a-z0-9-]{1,63}\.)+[a-z]{2,63}(?:/[^?#@\s]*)?")
UNSAFE = re.compile(r"[<>@]|://|www\.|\d{7}|[a-z0-9_-]{32}|\b(password|secret|token|otp|iban|api key)\b", re.I)


def fingerprint(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True).encode()).hexdigest()


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def normalized(text):
    return " ".join(unicodedata.normalize("NFKC", text).casefold().split())


def examples(memory):
    """Read approved public console outcomes only. Do not initialize Memory or use its mixed export."""
    now = datetime.now(timezone.utc)
    rows, seen = [], set()
    with closing(sqlite3.connect(memory.as_uri() + "?mode=ro", uri=True, timeout=2)) as db:
        db.execute("PRAGMA query_only=ON")
        db.execute("PRAGMA trusted_schema=OFF")
        for date, question, answer in db.execute("""
            SELECT created,prompt,answer FROM runs
            WHERE mode='research' AND actions='["research"]' AND reviewed=1 AND success=1
            AND length(created) BETWEEN 20 AND 40 AND length(prompt) BETWEEN 3 AND 500
            AND length(answer) BETWEEN 20 AND 2404 ORDER BY id DESC LIMIT 256"""):
            if not all(isinstance(v, str) for v in (date, question, answer)):
                continue
            try:
                instant = datetime.fromisoformat(date)
            except ValueError:
                continue
            if instant.utcoffset() != timedelta() or not timedelta() <= now - instant < timedelta(days=30):
                continue
            lines, sources = answer.splitlines(), []
            while lines and SOURCE.fullmatch(lines[-1]) and len(lines[-1]) <= 500:
                sources.append(lines.pop().casefold())
            text = "\n".join(lines).strip()
            if not 1 <= len(sources) <= 3 or not 10 <= len(text) <= 900:
                continue
            prompt, target = normalized(question), normalized(text)
            if (not question.isprintable() or min(len(prompt), len(target)) < 3
                    or UNSAFE.search(prompt) or UNSAFE.search(target)):
                continue
            keys = {prompt, target, *sources}
            if seen.isdisjoint(keys):
                seen.update(keys)
                rows.append((question, text, fingerprint(sorted(keys))))
                if len(rows) == 32:
                    break
    return rows


def signature(base, rows):
    # The base is a trusted immutable local directory. Bind the report to actual file contents.
    weights = sorted(base.glob("*.safetensors"))
    if not weights or not all(p.is_file() and not p.is_symlink() for p in weights):
        raise ValueError("Missing local model weights.")
    inputs = [base / "config.json", base / "tokenizer.json", *weights]
    index = base / "model.safetensors.index.json"
    if index.exists():
        if set(json.loads(index.read_bytes())["weight_map"].values()) != {p.name for p in weights}:
            raise ValueError("Unexpected weight shards.")
        inputs.append(index)
    return fingerprint([rows, [(p.name, digest(p)) for p in inputs],
                        digest(Path(__file__)), digest(Path(__file__).with_name("requirements.txt"))])


def batches(tokenizer, rows):
    import torch

    train, test = [], []
    start, end = (tokenizer.token_to_id(t) for t in ("<|im_start|>", "<|im_end|>"))
    if start is None or end is None:
        raise ValueError("Qwen chat tokens missing.")
    tokenizer.no_truncation()
    tokenizer.no_padding()
    for question, answer, key in rows:
        def encode(text):
            return tokenizer.encode(text, add_special_tokens=False).ids
        prompt = [start, *encode("user\n" + question), end, *encode("\n"), start, *encode("assistant\n")]
        target = [*encode(answer), end]
        if len(prompt) + len(target) > 256 or len(target) < 3:
            continue
        sample = (torch.tensor([prompt + target]), torch.tensor([[-100] * len(prompt) + target]))
        (test if int(key, 16) % 4 == 0 else train).append(sample)
    return train[:24], test[:8]


def measure(model, split):
    import torch

    model.eval()
    scores = []
    with torch.inference_mode():
        for ids, labels in split:
            result = model(input_ids=ids, labels=labels)
            expected = labels[:, 1:]
            matches = int((result.logits[:, :-1].argmax(-1) == expected).sum())
            scores.append((float(result.loss), matches))
    return scores


def verdict(before, after):
    if (len(before) != len(after) or len(before) < 4
            or any(not math.isfinite(loss) or loss < 0 for loss, _ in before + after)):
        raise ValueError("Invalid held-out evaluation.")
    passed = (sum(x for x, _ in after) < sum(x for x, _ in before)
              and all(y <= x and b >= a for (x, a), (y, b) in zip(before, after)))
    return {"status": "candidate" if passed else "rejected", "held_out": len(after),
            "base_loss": sum(x for x, _ in before) / len(before),
            "candidate_loss": sum(y for y, _ in after) / len(after),
            "base_hits": sum(a for _, a in before), "candidate_hits": sum(b for _, b in after)}


def fit(base, rows, staging):
    import torch
    from peft import LoraConfig, get_peft_model
    from tokenizers import Tokenizer
    from transformers import Qwen2ForCausalLM

    torch.set_num_threads(2)
    torch.manual_seed(17)
    train, test = batches(Tokenizer.from_file(str(base / "tokenizer.json")), rows)
    if len(train) < 8 or len(test) < 4:
        return {"status": "insufficient"}
    config = json.loads((base / "config.json").read_bytes())
    if config.get("model_type") != "qwen2" or "quantization_config" in config:
        raise ValueError("Expected unquantized Qwen2.5.")
    model = Qwen2ForCausalLM.from_pretrained(str(base), local_files_only=True, use_safetensors=True,
                                            dtype=torch.float32, attn_implementation="eager")
    model.config.use_cache = False
    before = measure(model, test)
    adapter = get_peft_model(model, LoraConfig(
        task_type="CAUSAL_LM", r=4, lora_alpha=8, target_modules=["q_proj", "v_proj"],
        layers_to_transform=[model.config.num_hidden_layers - 1], bias="none"))
    parameters = [p for p in adapter.parameters() if p.requires_grad]
    optimizer = torch.optim.AdamW(parameters, lr=0.001)
    adapter.train()
    for ids, labels in train:
        optimizer.zero_grad(set_to_none=True)
        loss = adapter(input_ids=ids, labels=labels).loss
        if not torch.isfinite(loss):
            raise ValueError("Non-finite training loss.")
        loss.backward()
        torch.nn.utils.clip_grad_norm_(parameters, 1.0, error_if_nonfinite=True)
        optimizer.step()
    report = verdict(before, measure(adapter, test))
    if report["status"] == "candidate":
        adapter.save_pretrained(staging, safe_serialization=True, save_embedding_layers=False)
    return {**report, "trained": len(train)}


@contextmanager
def temporary_slot(out):
    # A killed job leaves at most this one slot. Only remove known trainer files.
    slot = out / ".staging"
    if slot.is_symlink():
        raise ValueError("Invalid staging directory.")
    slot.mkdir(mode=0o700, exist_ok=True)

    def clear():
        for name in (*FILES, "README.md", "result"):
            (slot / name).unlink(missing_ok=True)
        if any(slot.iterdir()):
            raise ValueError("Unexpected staging file.")

    clear()
    try:
        yield slot
    finally:
        clear()
        slot.rmdir()


def run(memory, base, out, check=False):
    """One dedicated private directory. The report is the commit marker and is published last."""
    if not all(p.is_absolute() for p in (memory, base, out)) or out.is_symlink():
        raise ValueError("Require absolute trusted paths.")
    if (out.resolve().is_relative_to(base.resolve()) or base.resolve().is_relative_to(out.resolve())
            or memory.resolve().is_relative_to(out.resolve()) or memory.resolve().is_relative_to(base.resolve())):
        raise ValueError("Keep model, memory and candidate separate.")
    out.mkdir(mode=0o700, exist_ok=True)
    if os.name == "posix" and (out.stat().st_uid != os.getuid() or out.stat().st_mode & 0o077):
        raise ValueError("Require private staging directory.")
    with closing(sqlite3.connect(out / "lock.sqlite3", timeout=0)) as lock:
        lock.execute("BEGIN EXCLUSIVE")
        marker = out / "report.json"
        previous = json.loads(marker.read_bytes()) if marker.is_file() else {}
        rows = examples(memory)
        key = signature(base, rows) if len(rows) >= 12 else None
        if key and previous.get("key") == key and examples(memory) == rows:
            if previous.get("status") == "candidate":
                if (previous.get("held_out", 0) >= 4 and previous.get("trained", 0) >= 8
                        and previous["candidate_loss"] < previous["base_loss"]
                        and previous["candidate_hits"] >= previous["base_hits"]
                        and all((out / f).is_file() and not (out / f).is_symlink()
                                and digest(out / f) == previous["files"][f] for f in FILES)):
                    return previous
            elif previous.get("status") in ("insufficient", "rejected"):
                return previous
        for name in ("report.json", *FILES):
            (out / name).unlink(missing_ok=True)
        if not key or check:
            return {"status": "stale" if check else "insufficient"}
        with temporary_slot(out) as staging:
            report = fit(base, rows, staging)
            if signature(base, rows) != key or examples(memory) != rows:
                return {"status": "stale"}
            if report["status"] == "candidate":
                if sum((staging / f).stat().st_size for f in FILES) > 4 * 1024 * 1024:
                    raise ValueError("Oversized adapter.")
                report["files"] = {f: digest(staging / f) for f in FILES}
                for name in FILES:
                    (staging / name).replace(out / name)
            report["key"] = key
            temp = staging / "result"
            temp.write_text(json.dumps(report), encoding="utf-8")
            temp.replace(marker)
            return report


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--memory", type=Path, required=True)
    cli.add_argument("--base", type=Path, required=True)
    cli.add_argument("--out", type=Path, required=True)
    mode = cli.add_mutually_exclusive_group(required=True)
    mode.add_argument("--train-approved-research", action="store_true")
    mode.add_argument("--check", action="store_true")
    args = cli.parse_args()
    os.umask(0o077)
    try:
        outcome = run(args.memory, args.base, args.out, args.check)
    except Exception:
        raise SystemExit("Local training unavailable. No candidate authorized.") from None
    print(json.dumps({k: v for k, v in outcome.items() if k not in ("key", "files")}))
    if args.check and outcome["status"] != "candidate":
        raise SystemExit(1)
