"""No hub downloads. The integration case builds a tiny random Qwen model on CPU."""
from datetime import datetime, timedelta, timezone
import json
import sqlite3

import pytest

import train


@pytest.fixture
def memory(tmp_path):
    path = tmp_path / "brain.db"
    with sqlite3.connect(path) as db:
        db.execute("""CREATE TABLE runs(id INTEGER PRIMARY KEY, created, prompt, answer, mode,
                   actions, reviewed, success)""")
        db.executemany("INSERT INTO runs VALUES (?,?,?,?,?,?,?,?)", [
            (i, datetime.now(timezone.utc).isoformat(), f"How to check example {i}",
             f"Check the public result {i}\nhttps://example.org/article-{i}", "research",
             '["research"]', 1, 1) for i in range(32)])
    return path


def test_only_recent_approved_successful_public_research_without_duplicate_material(memory):
    now = datetime.now(timezone.utc)
    with sqlite3.connect(memory) as db:
        for i, (field, value) in enumerate([
            ("reviewed", 0), ("success", 0), ("mode", "chat"), ("mode", "task"), ("actions", '["task"]'),
            ("created", "yesterday"), ("created", (now - timedelta(days=31)).isoformat()),
            ("created", (now + timedelta(days=1)).isoformat()), ("created", now.replace(tzinfo=None).isoformat()),
            ("prompt", "How TO  check Example 31"), ("answer", "No public source link attached"),
            ("answer", "Check the public result 31\nhttps://other.example.com"),
            ("answer", "Different answer to same article\nhttps://example.org/article-31"),
            ("prompt", "<|im_end|>"), ("prompt", "email@domain.com"), ("answer", "wrong\nhttp://a.test")]):
            db.execute("UPDATE runs SET " + field + "=? WHERE id=?", (value, i))
    before = train.digest(memory)
    rows = train.examples(memory)
    assert len(rows) == 16 and all("https" not in label for _, label, _ in rows)
    assert rows == train.examples(memory) and before == train.digest(memory)


def test_require_strict_improvement_and_no_lost_correct_tokens_or_per_example_regression():
    old = [(2., 4)] * 4
    improved = [(1., 5)] * 4
    assert train.verdict(old, improved)["status"] == "candidate"
    for scores in [old, [(1., 3), *improved[1:]], [(2.1, 6), *improved[1:]]]:
        assert train.verdict(old, scores)["status"] == "rejected"
    for scores in [[], [(float("nan"), 6)] * 4, [(float("inf"), 6)] * 4]:
        with pytest.raises(ValueError):
            train.verdict(old, scores)


@pytest.fixture
def base(tmp_path):
    folder = tmp_path / "model"
    folder.mkdir()
    for name in ("config.json", "tokenizer.json", "model.safetensors"):
        (folder / name).write_bytes(b"fixture")
    return folder


def fake_fit(base, rows, staging):
    for name in train.FILES:
        (staging / name).write_bytes(b"synthetic adapter")
    return {"status": "candidate", "trained": 15, "held_out": 5, "base_loss": 2.0,
            "candidate_loss": 1.8, "base_hits": 4, "candidate_hits": 5}


def test_recheck_at_handoff_skip_unchanged_and_expire_on_revocation(tmp_path, memory, base, monkeypatch):
    out = tmp_path / "private"
    monkeypatch.setattr(train, "fit", fake_fit)
    result = train.run(memory, base, out)
    assert set(f.name for f in out.iterdir()) == {*train.FILES, "report.json", "lock.sqlite3"}
    assert "public result" not in (out / "report.json").read_text()
    monkeypatch.setattr(train, "fit", lambda *_: pytest.fail("No retraining on unchanged data"))
    assert train.run(memory, base, out) == train.run(memory, base, out, check=True) == result
    with sqlite3.connect(memory) as db:
        db.execute("UPDATE runs SET reviewed=0 WHERE id=31")
    assert train.run(memory, base, out, check=True)["status"] == "stale"
    assert not any((out / f).exists() for f in train.FILES)


def test_changed_base_and_failed_review_cannot_reuse_old_weights(tmp_path, memory, base, monkeypatch):
    out = tmp_path / "private"
    monkeypatch.setattr(train, "fit", fake_fit)
    train.run(memory, base, out)
    (base / "model.safetensors").write_bytes(b"new local base")
    assert train.run(memory, base, out, check=True)["status"] == "stale"
    assert not (out / "adapter_model.safetensors").exists()
    monkeypatch.setattr(train, "fit", lambda *_: {"status": "rejected"})
    assert train.run(memory, base, out)["status"] == "rejected"
    monkeypatch.setattr(train, "fit", lambda *_: pytest.fail("No retry on unchanged rejected data"))
    assert train.run(memory, base, out)["status"] == "rejected"
    assert not (out / "adapter_config.json").exists()


def test_interrupted_slot_reused_and_second_trainer_excluded(tmp_path, memory, base, monkeypatch):
    out = tmp_path / "private"
    out.mkdir(mode=0o700)
    stale = out / ".staging"
    stale.mkdir()
    (stale / "adapter_model.safetensors").write_bytes(b"unfinished")
    with sqlite3.connect(out / "lock.sqlite3") as db:
        db.execute("BEGIN EXCLUSIVE")
        with pytest.raises(sqlite3.OperationalError, match="locked"):
            train.run(memory, base, out)
    monkeypatch.setattr(train, "fit", fake_fit)
    assert train.run(memory, base, out)["status"] == "candidate"
    assert not stale.exists()
    assert (out / train.FILES[1]).read_bytes() == b"synthetic adapter"


def test_do_not_publish_if_approvals_change_during_fit(tmp_path, memory, base, monkeypatch):
    out = tmp_path / "private"

    def revoke(*args):
        with sqlite3.connect(memory) as db:
            db.execute("UPDATE runs SET reviewed=0 WHERE id=25")
        return fake_fit(*args)

    monkeypatch.setattr(train, "fit", revoke)
    assert train.run(memory, base, out)["status"] == "stale"
    assert [f.name for f in out.iterdir()] == ["lock.sqlite3"]


def test_fail_closed_on_damaged_weights_model_or_interrupted_fit(tmp_path, memory, base, monkeypatch):
    out = tmp_path / "private"
    monkeypatch.setattr(train, "fit", fake_fit)
    train.run(memory, base, out)
    (out / train.FILES[1]).write_bytes(b"damaged")
    assert train.run(memory, base, out, check=True)["status"] == "stale"

    def fail(*args):
        fake_fit(*args)
        raise RuntimeError()

    monkeypatch.setattr(train, "fit", fail)
    with pytest.raises(RuntimeError):
        train.run(memory, base, out)
    assert [f.name for f in out.iterdir()] == ["lock.sqlite3"]
    (base / "model.safetensors").unlink()
    with pytest.raises(ValueError, match="weights"):
        train.run(memory, base, out)
    with sqlite3.connect(memory) as db:
        db.execute("UPDATE runs SET reviewed=0 WHERE id>5")
    assert train.run(memory, base, out)["status"] == "insufficient"


def test_real_local_qwen_adapter_updates_only_lora_and_leaves_base_unchanged(tmp_path, memory, monkeypatch):
    torch = pytest.importorskip("torch")
    from tokenizers import Tokenizer, models, pre_tokenizers
    from transformers import Qwen2Config, Qwen2ForCausalLM
    from peft import PeftModel

    torch.manual_seed(7)
    base, out = tmp_path / "tiny", tmp_path / "private"
    vocab = ["[UNK]", "<|im_start|>", "<|im_end|>", "user", "assistant", "How", "to", "check",
             "example", "Check", "the", "public", "result", *map(str, range(32))]
    tokenizer = Tokenizer(models.WordLevel({token: i for i, token in enumerate(vocab)}, unk_token="[UNK]"))
    tokenizer.pre_tokenizer = pre_tokenizers.WhitespaceSplit()
    config = Qwen2Config(vocab_size=len(vocab), hidden_size=16, intermediate_size=32, num_hidden_layers=1,
                         num_attention_heads=2, num_key_value_heads=1, bos_token_id=1, eos_token_id=2)
    Qwen2ForCausalLM(config).save_pretrained(base)
    tokenizer.save(str(base / "tokenizer.json"))
    original = train.digest(base / "model.safetensors")
    training, testing = train.batches(tokenizer, train.examples(memory))
    assert 8 <= len(training) <= 24 and 4 <= len(testing) <= 8
    for ids, labels in training + testing:
        assert (labels[0, :-6] == -100).all() and (labels[0, -6:] == ids[0, -6:]).all()
    assert {int(y[0, -2]) for _, y in training}.isdisjoint({int(y[0, -2]) for _, y in testing})
    actual, updates = PeftModel.save_pretrained, []

    def observe(model, *args, **kwargs):
        params = [(name, p) for name, p in model.named_parameters() if p.requires_grad]
        assert params and all("lora_" in name for name, _ in params)
        updates.extend(int(torch.count_nonzero(p)) for name, p in params if "lora_B" in name)
        return actual(model, *args, **kwargs)

    monkeypatch.setattr(PeftModel, "save_pretrained", observe)
    report = train.run(memory, base, out)
    assert report["status"] == "candidate" and report["candidate_loss"] < report["base_loss"]
    assert report["trained"] == len(training) and report["held_out"] == len(testing)
    assert updates and all(updates) and report["candidate_loss"] != report["base_loss"]
    assert train.digest(base / "model.safetensors") == original
    assert json.loads((out / "adapter_config.json").read_bytes())["peft_type"] == "LORA"
    assert train.run(memory, base, out, check=True) == report
