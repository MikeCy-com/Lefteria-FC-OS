# ZEV private conversation for testing

Authorized admins open Zaevrox at `/admin`. Private voice sends individual questions over TLS to the club VPS. Stop or leave the page to end recording. Text input is always available. The sliders open voice settings, including one-session server listening and device mode. Device mode still requires offline speech packs. The welcome screen and Android permission prompt require user action.

The API verifies the admin session, role, organizations, origin, request bounds and rate limits. The worker on the internal voice network has no public port. It trusts that network, which must contain only the API and this worker. The language model has a separate internal network shared only with the worker. Neither service receives API keys, cookies or database access. No audio files, conversation database, cloud fallback or tool execution. The page can include one previous general exchange in a short follow-up. Voice output can contain private club results, so use headphones. Model output can be inaccurate and cannot trigger a club action, deploy code or access the web.

## Operator steps

On a phone, tap the microphone and **Ενεργοποίηση με «Zev»** on Zaevrox,
grant microphone permission and say “Zev” once. The device saves a local
wake pattern. Returning to the visible Zaevrox page restores listening only
with a current account and a verified grant. Say “Zev” and wait for the greeting.
**Συνέχεια χωρίς «Zev»** is a separate temporary opt-in for short replies.
See [voice and internet controls](../../../docs/implementation/zev.md#local-reasoning-web-research-and-reviewed-lessons)
for time limits, Stop and recovery. Confirm permission-denied and hidden
states on the intended device before release.

Install `speech_runtime.py` and `reasoning.py` alongside `worker.py` and `arithmetic.py` using the
read-only mounts in this folder. Ordinary questions use one completion;
an explicit request such as “verify this” or “έλεγξε την απάντηση” can request
a second review within the same time and context budget. Run
`python -B -m unittest discover -p 'test_*.py'` to check prompt selection,
lazy loading, process cleanup and the HTTP boundary without installing or
loading speech models. Public searches use the separately confirmed
[research path](../local-agent/README.md) in the same OS assistant. This
voice worker never forwards a conversation to a search engine.

Use a dedicated root-owned directory outside the checkout on the preview VPS. Copy this folder there, keeping weights outside Git. Verify that `lefteria-os-preview_zev_voice` is internal and enough memory and CPU remain for production. The two containers are CPU limited and run at low CPU priority. Review model sources and licenses in download.sh before installation. Only provisioning needs network access.

```sh
bash download.sh
docker build -t lf-private-voice:v1 build
docker compose up -d
docker compose exec -T zev-private python - --lifecycle < smoke.py
```

Wait for both services to start before the explicit smoke test. It sends fixed synthetic Greek and English speech, exercises local chat, checks warm language switching, waits for speech-child idle release and tests a fresh cold child. It reports per-request timing and Linux process RSS/high-water observations. Review the synthetic transcripts and listen to both voices on the intended device; a nonempty transcript alone is not an accuracy assessment. Set PREVIEW_ZEV_PRIVATE_VOICE_ENABLED=true only in the testing environment after these checks pass and recreate the preview API through the reviewed release procedure. Verify denied anonymous requests and authenticated desktop and phone turns. Test stop, background, denied microphone and interrupted service. For rollback disable the flag, recreate the preview API and run `docker compose down` in this directory. No migration is required.

The model is Qwen3.5 2B Q4_K_M served by llama.cpp. Speech uses faster-whisper small and Piper with Greek Rapunzelina and English LJSpeech. The configuration targets one conversational user. Longer inputs, model cold starts and concurrent load may cause timeouts. Avoid treating the generated answer as an authoritative source.

## Test model residency and an optional owned GPU

The shared KVM 1 reader works without a GPU. Leave these trials off for
ordinary background work. Model sleep frees memory only. It cannot stop
hourly billing for a rented machine. This tool never creates, rents, renews
or destroys infrastructure. Use an existing owner-controlled machine for a
trial and check the provider's billing separately.

The [model trial](model_trial.py) runs on demand in a fresh Docker project. It
starts a single native model and a text probe for the duration of the trial.
The first model load occurs at server startup. After 30 idle seconds the server
can release memory and reload on the next request. The probe uses the same
private `http://model:8080` token count and completion protocol as `worker.py`.
The [isolated network](compose.candidate.yaml) has no host ports, external
connections, browser, API, speech models or access to a club database.
The runner does not switch the active model or modify the KVM 1 reader.

Use an authorized, isolated Linux machine with Python 3.11+, Docker Compose v2,
readable cgroup v2 memory counters and swap accounting. Run from a protected
copy of this directory. Keep the approved GGUF in `models/chat.gguf` outside
Git. Preload both reviewed images and record the private worker image ID
independently. The trial refuses missing images, digest mismatches, missing
headroom and unreadable counters. No download or build runs during the trial.

The CPU trial defaults to the current Qwen3.5 2B GGUF and server digests.
The model cgroup permits **1,499,987,968 bytes**, rounded down from 1.5 GB
for page alignment. The text probe has its own 64 MiB limit. Neither can
add swap. The runner requires another 512 MiB available before startup and
rechecks headroom before each wake. The 1.5 GB ceiling applies to the model
only. Speech and other workloads use additional memory. Keep the trial off
a busy/shared VPS.

```sh
python3 -B model_trial.py --worker-image-id "$REVIEWED_WORKER_IMAGE_ID"
```

For a separate owner-controlled NVIDIA host, use a dedicated GPU UUID, a
reviewed CUDA server digest and a compatible quantized GGUF staged **on that
machine**. The [GPU overlay](compose.candidate-gpu.yaml) keeps the model and
probe together on its internal network. Choose the server RAM budget in MiB
from the GPU host's available memory, leaving room for the probe, other
workloads and headroom. It is independent of the card's VRAM. A Qwen4
candidate needs verified weights, template compatibility, license and server
support before it can be evaluated. An alias alone cannot change weights.

```sh
python3 -B model_trial.py --worker-image-id "$REVIEWED_WORKER_IMAGE_ID" \
  --server-image "$REVIEWED_CUDA_SERVER_DIGEST_REFERENCE" \
  --model-sha256 "$REVIEWED_GGUF_SHA256" --gpu "$DEDICATED_GPU_UUID" \
  --gpu-host-mib "$SERVER_RAM_MIB"
```

The server reference must use `ghcr.io/ggml-org/llama.cpp@sha256:` followed
by its 64 lowercase digest characters. Both paths require an image supporting
offline mode, exact chat token counts, a 1,536-token context, disabled prompt
cache, one slot and observable idle sleep. CPU trials of a different reviewed
small candidate can supply the two digest options without any GPU options.

Review the resulting JSON for successful synthetic Greek and English answers,
oversized prompt refusal, two measured idle releases, wake and warm timing,
model size and actual cgroup memory peaks. GPU acceptance additionally requires
full layer offload on startup and both wakes, and process-specific VRAM
readings from `nvidia-smi` on the selected UUID. The largest VRAM sample can
miss a transient peak. A visible card or an unverified CPU fallback fails the
trial. Only the isolated GPU trial retains bounded server logs until cleanup.

The runner tears down its randomly named `lf-zev-trial-*` project when it
exits. After a host or process interruption, verify the specific trial
project's identity and stop any remaining trial containers before retrying.
Never reuse the active private voice project or replace its model file during
a trial. A passing result covers the synthetic sample only. It does not
authorize deployment or establish real conversation quality, server capacity
under application load or a connection between two machines.

Run `python -B -m unittest test_model_trial` for offline fixtures.

### Keep the tested GPU available on its own host

On the dedicated owner-controlled Linux host, such as a 48 GB L40S, use the
GPU trial command above with `--serve` added. Only try a quantization that
fits the available VRAM together with KV cache, runtime buffers and other
overhead. Check the installed driver, NVIDIA Container Toolkit, image digest,
weight digest and the selected UUID independently. The operator must control
all local accounts. Any trusted local process can use the loopback interface.
Use synthetic requests only.

A fresh successful trial opens **127.0.0.1:18080** in the foreground for
15 minutes. It finishes the current request before cleanup. Status polls
and incoming requests cannot extend the window. An
unsuccessful trial leaves no listener. The runner keeps the same model
container, rechecks identities on each request and forwards only the two
private chat operations via the existing probe. It accepts a single user
message or a system and user pair, at most 180 output tokens and no streaming,
model selection, tools or prompt cache. It never publishes a Docker port,
creates a tunnel, changes the VPS or routes an application to this machine.

In another terminal on that machine, wait about 35 seconds after the last
response. Check for `is_sleeping` and compare the process VRAM and host
anonymous memory to an active reading. The status check does not wake the
model. Test the same request body against token counting and completion.

```sh
origin=http://127.0.0.1:18080
curl --noproxy '*' -fsS "$origin/props"
payload='{"messages":[{"role":"user","content":"What is the capital of Italy?"}],"max_tokens":32}'
for route in input_tokens completion; do
  endpoint="$origin/v1/chat/completions"
  if [ "$route" = input_tokens ]; then endpoint="$endpoint/input_tokens"; fi
  curl --noproxy '*' -fsS -H 'Content-Type: application/json' --data "$payload" "$endpoint"
done
curl --noproxy '*' -fsS "$origin/props"
```

Confirm the prompt token counts match and the answer finishes without
truncation. Wait again and verify memory release. Stop with Ctrl+C in the
owner terminal, or send SIGTERM to the verified operator process identified
by the printed `operator_pid`. Confirm the listener is closed and the trial
containers have exited. After a hard interruption, use `docker compose ls`
and inspect project labels and image IDs to identify only that trial.
Remove that project's containers and internal network with its exact
project name and matching Compose inputs. No volume removal is needed.

### Optional CPU overlay for the existing private service

Only after a successful CPU trial with the original digests and an authorized
maintenance window, verify a backup of the current private configuration,
image and model. Measure host headroom with speech and the application active.
The [overlay](compose.demand.yaml) applies the tested 30-second idle timer,
model-only cap, single slot and disabled extra cache to the existing CPU model
on its existing private network. It keeps the pinned image and GGUF path.
Check the Compose project and image identity against the previous record.
Run these commands from the protected private deployment directory only.

```sh
set -eu
printf '%s  %s\n' aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223 models/chat.gguf | sha256sum --strict -c -
docker compose -f compose.yaml -f compose.demand.yaml config -q
docker compose -f compose.yaml -f compose.demand.yaml up -d --no-deps --no-build --pull never model
docker inspect --format '{{.HostConfig.Memory}} {{.HostConfig.MemorySwap}} {{.State.OOMKilled}}' "$(docker compose ps -q model)"
docker compose exec -T zev-private python - --lifecycle < smoke.py
```

Require both limits to be `1499987968` and OOM status false. Run the
following private check after a synthetic question and again after 35 quiet
seconds. Compare the sleep flag and model memory use.

```sh
docker compose exec -T zev-private python - <<'PY'
import json
from urllib.request import build_opener, ProxyHandler
from worker import NoRedirects
with build_opener(ProxyHandler({}), NoRedirects()).open("http://model:8080/props", timeout=3) as r:
    print({"is_sleeping": json.loads(r.read(65537))["is_sleeping"]})
PY
docker stats --no-stream "$(docker compose ps -q model)"
```

If a model check, latency budget, memory release or application health check
fails, restore the original model service with
`docker compose -f compose.yaml up -d --no-deps --no-build --pull never model`.
Recheck the original image, private voice smoke and application health.
Retain the explicit overlay on subsequent model updates only if it passed.

## Speech memory lifecycle

The HTTP controller uses the Python standard library. Text answers and health
checks do not import NumPy, faster-whisper or Piper, or create a speech child.
The first transcription starts one child and loads the existing local INT8
Whisper model. The first synthesis loads only the requested Piper voice.
Greek and English voices are retained together after both have been used,
with a maximum of those two existing voices. A language switch within the
warm period does not discard and reload the other voice.

`ZEV_VOICE_IDLE_SECONDS` defaults to **180** and accepts integer values from
30 through 900. Speech completion resets this clock; polling and text answers
do not. The controller checks for idle expiry between HTTP requests and while
waiting for requests, and never expires a child that owns an active speech
job. The HTTP server remains serial: another request may wait until the
current answer completes. Idle expiry closes and reaps the child, returning
its native speech allocations to the operating system. The next speech
request starts cold. This is a process-lifetime guarantee, not a claim that
Python garbage collection releases native model memory.

Transcription has a 42-second worker deadline and synthesis 22 seconds,
including request-body time, child startup, native loading and IPC transfer.
These leave cleanup/response margin within the existing API's 45-second and
25-second limits. Cancellation from the private API, timeout, model error or
worker shutdown terminates and reaps the speech child. There is no automatic
retry or parallel model loader. A failed operation stays unavailable until a
later caller tries again. Text reasoning retains its existing 72-second
budget within the API's 80-second answer limit.

The speech controller and child share the existing **930m / 0.70 CPU** container
limits. The voice LLM is a separate **1670m / 0.70 CPU** service. Its pinned image,
model and flags are unchanged; releasing speech does **not** unload that LLM.
Verify actual cold latency, peak memory, Greek/English accuracy and recovery
on the intended host before activation. Do not infer native RAM savings or
available concurrency from the fake-model unit tests.

## Non-waking private status

`GET http://zev-private:8090/health` is available only on the existing private
network. It returns lifecycle information with `Cache-Control: no-store`:

```json
{
  "controller": "ok",
  "model_readiness": "unverified",
  "speech": {
    "state": "cold",
    "child_pid": null,
    "asr_loaded": false,
    "tts_languages": [],
    "idle_seconds": 180,
    "idle_remaining_seconds": null,
    "last_error": null
  }
}
```

`state` is `cold`, `starting`, `busy`, `warm` or `unavailable`. `last_error` is
null or one of `timeout`, `cancelled`, `worker_exit`, `model_error`. Loaded
fields reflect the last completed speech job's residency; they do not prove
model quality or deployment readiness. `model_readiness` deliberately remains
`unverified`, even after a successful operation. Deployment verification is
separate, explicit evidence tied to the installed release and model files.
Status may reap an already-dead or expired idle child, but never starts one or
refreshes its idle clock. No conversation, audio, user identity or exception
details are returned. The PID belongs to this container and is not a stable
deployment identity. A timeout while the serial worker is busy means status
is currently unavailable; it must not trigger an additional loader.

## Measured implementation evidence

The same isolated Python environment ran the original and updated controller
against fake native modules. No actual model was installed for this check:

| Work before a speech request | Original eager worker | Lazy controller |
| --- | ---: | ---: |
| NumPy imports | 1 | 0 |
| faster-whisper imports | 1 | 0 |
| Piper imports | 1 | 0 |
| Whisper constructors | 1 | 0 |
| Greek Piper constructors | 1 | 0 |
| English Piper constructors | 1 | 0 |

Both returned the same deterministic arithmetic answer. Further tests use
real short-lived child PIDs with fake models to verify one warm process,
idle expiry, cancellation, bounded partial IPC, timeout, failure recovery and
reaping. These counts establish removal of eager work. The explicit `smoke.py
--lifecycle` check must provide real-model timing and process-memory evidence
on the isolated deployment. It does not measure the separate voice LLM or
total host memory, and it is never run by routine health/status polling.

## Greek, complete inputs and bounded response work

The private answer and transcription contracts accept up to **2,000 UTF-16
code units**, matching JavaScript and .NET (a supplementary Unicode character
uses two units). Multiline text/code is preserved. Audio remains capped at
20 seconds of mono PCM16 at 16 kHz; this change does not enable unlimited
recording or an incomplete command at the capture deadline. Spoken output
remains at most 800 units. The frontend routes inputs longer than the old
500-unit command bound to read-only private answers; it does not split them
into finance, administration, engineering or public-search actions.

The voice model still has a **1,536-token** context. Before each completion,
the worker sends the complete messages and identical options to the private
llama.cpp `/v1/chat/completions/input_tokens` endpoint. Generation is admitted
only when the returned count plus the entire requested output allowance
(96 or 180 tokens) and a 32-token reserve fits that context. The same payload
then goes to `/v1/chat/completions`, with `n_keep=-1` and `cache_prompt=false`.
Its reported prompt count must match the preflight. No characters, code lines
or prompt tokens are discarded. A request that does not fit gets an explicit
Greek/English explanation asking for a shorter, self-contained question.
Missing or malformed counting support fails closed; there is no estimate or
fallback that sends a potentially oversized prompt.

This protocol was inspected in the exact existing **b13880** source, mapped by
the official package catalogue to the Compose image digest
`sha256:32ba20005892c83df1b9f609a27b5ccf58aa45e2f7539694a95c7dc971548461`.
The counting and chat routes use the same chat parser and tokenizer, including
template kwargs and BOS/EOS. Keeping that chat boundary matters: rendering a
raw template and tokenizing it separately can interpret special-token strings
inside pasted code as model control tokens.

- [Pinned server routes and counting implementation](https://github.com/ggml-org/llama.cpp/blob/b13880/tools/server/server-context.cpp)
- [Pinned chat parser and tokenization](https://github.com/ggml-org/llama.cpp/blob/b13880/tools/server/server-common.cpp)
- [Pinned endpoint documentation](https://github.com/ggml-org/llama.cpp/blob/b13880/tools/server/README.md)
- [Official image catalogue](https://github.com/ggml-org/llama.cpp/pkgs/container/llama.cpp/versions?filters%5Bversion_type%5D=tagged)

The preflight is tokenization, not a second inference. Both calls share the
72-second answer budget; response bodies use bounded single reads with a
fresh remaining timeout and absolute checks, so a trickled body cannot reset
that budget. This does not claim that a client disconnect immediately halts
native text generation; that behavior still needs actual-image observation.
Ordinary complex questions now make one completion
instead of the previous automatic draft plus rewrite. Requested verification
may make a second completion only when time and full context fit; if that
check cannot complete, the first answer remains. This policy does not prove
equal reasoning quality. The same isolated fake-provider comparison measured
two completions before and one after, returning the identical synthetic answer;
it is a call-count result, not a real-model latency benchmark.

Generated answers are never sliced at 700 characters and code operators such
as `**` are preserved. An unfinished token-limit response or output beyond the
800-unit reply bound receives an explicit bounded explanation instead of a
partial code sample. Greek response guidance requests correct accents,
orthography and grammatical agreement while preserving names, numbers and
technical identifiers. This is inference guidance, not new model weights or
a claim that the model has learned Greek grammar perfectly.

ASR keeps the same model, INT8 CPU execution, one thread, beam size one,
temperature zero and disabled previous-text conditioning. A small fixed
Greek/English vocabulary hints at public project and technology spellings.
Hints never include private records, user names or previous conversation.
The bundled faster-whisper Silero VAD uses conservative two-second silence
and 400 ms speech padding, without discarding short speech chunks. Exact
all-zero PCM returns an empty transcript before a child or any native model
starts; there is no amplitude threshold that would label a quiet voice silent.
Transcripts are Unicode NFC-normalized only, with no semantic correction or
replacement of names/numbers. Oversized transcripts are rejected in full.

The bundled VAD is loaded lazily inside the same speech child and is released
with it. Its pinned implementation uses one ONNX inter/intra thread and no
CPU memory arena, but its additional native memory and cold latency still need
measurement inside the unchanged 930m container. Review short, quiet, noisy,
Cypriot Greek and mixed Greek/English samples before activation; vocabulary
hints and VAD can change recognition errors. Synthetic smoke results are not
evidence of accuracy for the user's voice. No extra hosted recognition,
dictionary service, always-running model or automatic training is added.

- [Pinned faster-whisper options](https://github.com/SYSTRAN/faster-whisper/blob/v1.2.1/faster_whisper/transcribe.py)
- [Pinned VAD implementation](https://github.com/SYSTRAN/faster-whisper/blob/v1.2.1/faster_whisper/vad.py)

The live deployment remains unverified until the explicit synthetic smoke
passes against the installed pinned image and model files. Health polling
does not perform these checks or wake the models. Rollback restores the prior
worker sources and API/frontend image together; no database change is involved.
