# Offline Qwen2.5 adapter trials

This optional, operator-owned task trains a candidate for the existing ZEV installation. It is separate from the automatic passage scorer. It has no connection to the app database, inference service, Git, deployment controller or public internet. The timer and trainer are disabled unless an operator provisions them. A candidate is never loaded automatically.

## Data boundary

Use a dedicated **public research only** maintenance console. Before enabling training, review existing approvals and confirm that all retained public questions and answers are appropriate for local model training. The console's `review <number>` action grants local reuse and dataset export. Training additionally requires explicit operator opt-in. Avoid names, club records, private instructions, credentials or copyrighted text without permission. The text filters cannot identify every sensitive detail. Disable training if these conditions are uncertain.

The trainer reads `memory/brain.db` in read-only mode. It checks up to 256 recent rows, requiring successful reviewed research with the research action, a valid UTC time less than 30 days old and one to three HTTPS citations. It strips citations and excludes failed or revoked results, private conversations, tool traces, rationale, raw articles, the mixed dataset export and the automatic board. It keeps at most 32 distinct examples in RAM, excluding repeated normalized questions, answers and source URLs.

A stable hash partitions the examples. The trainer needs at least eight fitting examples and four held-out examples after tokenization. It skips examples longer than 256 tokens and runs one pass on at most 24 examples. Only the last layer's query and value LoRA weights are trained. Both models receive the same held-out items. The report compares answer-only cross-entropy and correct next-token counts over up to eight items. A candidate requires lower mean loss, no increase on any held-out example and no drop in correct tokens per example. This small test does not establish factual correctness, generalization, safety or serving speed.

## Operator installation

Use an isolated CPU host with sufficient spare memory, separate from the production workload. The sample service caps RAM at 6 GiB and disables swap for the job. A full-size seven-billion-parameter model in float32 will exceed this limit. Size the host and limits for the exact base before enabling it. A serving-model alias or GGUF file alone cannot be used.

1. Stage trusted, immutable local Qwen2.5 weights in safetensors format, `config.json`, any matching shard index and `tokenizer.json` in `/srv/zev-model`. Use the exact base intended for later review. The script does not fetch models or run repository-supplied model code.
2. Install the reviewed `train.py` and `requirements.txt` read-only under `/opt/zev-train`. Prepare a separate Python 3.12 virtual environment there using an approved CPU wheelhouse. Use `python -m pip install --no-index --find-links /path/to/wheels -r requirements.txt` inside it. Keep these dependencies out of the web reader image.
3. Give the unprivileged `zev-train` account read-only access to the console DB at `/srv/zev-research/memory/brain.db` and the model. Keep the candidate directory private, outside source control, with no other data. Never grant the trainer access to Docker, credentials, the live model directory for writing or the automatic research volume.
4. After confirming training consent and capacity, install the example service and timer, provision the root-owned `/etc/lefteria/zev-training-enabled` marker, then enable the timer. It checks every six hours, skips unchanged inputs and stops after 45 minutes. Removing the marker prevents new service starts. Stop both units to halt an active job. There is no application startup hook.

## Verification and recovery

The job fingerprints the current examples, recipe and model files. The single candidate slot is invalidated on a changed snapshot. Training writes no checkpoints or dataset files. It stages only a small adapter and configuration (4 MiB maximum for the pair), then publishes a report last. A failed or interrupted job never authorizes use. Before considering a candidate, run the following under the same isolated identity and network restrictions.

```sh
/opt/zev-train/venv/bin/python -I -B /opt/zev-train/train.py --check \
  --memory /srv/zev-research/memory/brain.db --base /srv/zev-model \
  --out /var/lib/lefteria-zev-train/candidate
```

Only exit status zero with `candidate` verifies current eligibility and adapter digests. A missing approval, changed base, damaged adapter, expired sample or failed check disqualifies the output. After `revoke <number>`, run the check immediately. Revocation cannot erase learned information in copies already made. Keep all weights private. Require a separate reviewed compatibility, behavior, resource and rollback rehearsal against the exact serving model before any deployment. The existing base remains available throughout.

Run `python -B -m pytest -q -p no:cacheprovider -rs test_train.py` in this directory with pytest installed. The CPU integration test builds a tiny random Qwen model and tokenizer in a temporary directory, verifies updates and checks the untouched base. The normal worker CI environment skips that test when PyTorch is absent. The policy tests use disposable local data.
