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
read-only mounts in this folder. The same local model handles a bounded
second review of complex answers when time remains. Run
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
