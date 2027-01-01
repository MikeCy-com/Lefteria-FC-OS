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

Install `reasoning.py` alongside `worker.py` and `arithmetic.py` using the
read-only mounts in this folder. The same local model handles a bounded
second review of complex answers when time remains. Run
`python -B -m unittest test_reasoning.py` to check fallback and prompt selection
without loading models. Public searches use the separately confirmed
[research path](../local-agent/README.md) in the same OS assistant. This
voice worker never forwards a conversation to a search engine.

Use a dedicated root-owned directory outside the checkout on the preview VPS. Copy this folder there, keeping weights outside Git. Verify that `lefteria-os-preview_zev_voice` is internal and enough memory and CPU remain for production. The two containers are CPU limited and run at low CPU priority. Review model sources and licenses in download.sh before installation. Only provisioning needs network access.

```sh
bash download.sh
docker build -t lf-private-voice:v1 build
docker compose up -d
docker compose exec -T zev-private python - < smoke.py
```

Wait for both services to start before the smoke test. Verify the synthetic Greek transcript and spoken response. Set PREVIEW_ZEV_PRIVATE_VOICE_ENABLED=true only in the testing environment and recreate the preview API through the reviewed release procedure. Verify denied anonymous requests and authenticated desktop and phone turns. Test stop, background, denied microphone and interrupted service. For rollback disable the flag, recreate the preview API and run `docker compose down` in this directory. No migration is required.

The model is Qwen3.5 2B Q4_K_M served by llama.cpp. Speech uses faster-whisper small and Piper with Greek Rapunzelina and English LJSpeech. The configuration targets one conversational user. Longer inputs, model cold starts and concurrent load may cause timeouts. Avoid treating the generated answer as an authoritative source.
