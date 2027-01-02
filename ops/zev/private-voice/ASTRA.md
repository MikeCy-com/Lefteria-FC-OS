# Public questions and local memory for Zev

This optional backend is for a manually managed testing installation. The existing private voice API still authenticates and limits each request. Audio, transcription, speech, arithmetic, club tools, record lookups, approved club notes and code execution stay on their existing paths. A public answer has no permission to call a tool or publish anything.

## What changes

The private worker checks the whole question against a bilingual catalog in [public_questions.py](public_questions.py). With both overlays active, “What is the offside rule?”, “Πώς δημιουργείται το ουράνιο τόξο;” and “How do I improve passing?” can select public answers automatically. The 62 current topics and exercises include football, science, software and marketing. Broader questions still use the local model. There is no trigger word to override the privacy check.

For short follow-ups the application supplies a clipped previous exchange. The worker recognizes a new standalone public question only after another complete recognized public question and a matching display label. A label cannot grant access. A clipped or unknown question, ambiguous continuation, private name, added instruction, link or long paste stays local. A public question that matches an existing club action or approved lesson may already have been answered before reaching the model.

Only a version, language and fixed topic ID cross a local Unix socket. The relay reconstructs the question from its own catalog. Hostinger receives a fixed public prompt, response language, the dedicated key, network address and request timing. It can infer the topic. No raw user input, prior reply, employee ID, account identifier from the club, audio, log, database row or club file goes to the provider. The request asks for `store=false`. Provider retention rules still apply. Tell authorized users about the external service before activation. A request can incur a charge even if the user subsequently closes the page.

Responses are unverified model text. The relay rejects incomplete, wrong-model, tool-bearing or oversized messages and only accepts a short printable paragraph. It never interprets the text as instructions. Fresh replies carry the Astra label. Repeat replies say “Astra from memory” or “Astra από μνήμη”. These checks do not prove accuracy. Review facts before relying on them.

## Cost and failure handling

Use only a dedicated Hostinger Router key allowed to access `gpt-6.3-astra`, with the provider's hard monthly limit set to **2,500 credits or less**. If an operator exercise also uses Astra, share this same cap across those calls. Keep automatic top-ups off. Confirm the price, allowance and model restrictions in the provider account before enabling paid mode. An environment variable alone cannot enforce the provider cap.

The ledger reserves five credits before each attempt, at most 500 attempts in any rolling 32 days. For reference, the supplied rates of 960 and 4,800 credits per million input and output tokens would cost about 3.20 credits for 2,048 input and 256 output tokens. This is a conservative planning example. The local request body is capped at 1,024 bytes with 256 maximum output tokens. Provider token accounting and prices can change. Turn paid mode off if the envelope is inadequate. The local reservation is never refunded, including after a timeout. The same topic and language cannot spend again for 24 hours. Old debits are pruned on the next reservation. Offline hits cost nothing.

The relay has a 12-second deadline and the client waits at most 14 seconds within a shared 72-second answer budget. Missing credentials, unavailable relay, invalid responses, cap exhaustion and unsupported questions leave the remaining time for local inference. No provider retry or third-party fallback. If the caller disconnects during a paid request, its debit stays committed. The ledger contains timestamps, topic and language IDs, reservations and at most one short answer per topic and language. This is a disposable public answer cache and a durable spend record, separate from club data. Missing, unsafe or incompatible ledgers block paid work. Never automatically replace or restore the ledger to regain credits.

## Installation boundary

No activation, deployment or network change follows from merging this code. Use only a separately authorized manual testing rollout. Keep the existing private worker pins and rollback images. Do not mix the overlays with the full-local profile, automatic release preparation or local model trials. The standard hosted-model capability field describes the existing planning adapter. It does not certify this relay.

1. Copy the reviewed voice files and both overlays into the protected manual voice directory. Keep the existing pinned local `lf-private-voice:v1` image. The relay runs only Python's standard library. The voice worker needs no internet, Hostinger credentials or state volume.
2. On the first installation only, provision two empty, private, local Docker volumes. Set the root of `lf-zev-private_astra_socket` to UID 65533, GID 65534 and mode 0750. Set the root of `lf-zev-private_astra_state` to UID 65533, GID 65534 and mode 0700. The relay must be the sole writer. Only the voice worker can also mount the socket volume, read-only. Verify membership, socket mode 0660, both peer UIDs and host ownership before enabling. Never expose a port, Docker socket or repository.
3. With the base and memory files, run the initialization command below **only for a new ledger**. Back up the state volume while the relay is stopped. Keep it outside application rollback. A missing ledger on an existing installation requires operator reconciliation with provider billing. Never initialize over it.
4. Start memory mode with the existing private model service. Verify that only the relay mounts state, it has no network and the voice worker has its original private networks. Pin the new voice container ID independently. Check the existing preview preflight, local voice smoke and both environments' health. The preview validator checks the voice-side mounts. The operator must separately verify the relay and volume members.

```sh
memory() { docker compose -f compose.yaml -f compose.astra-memory.yaml "$@"; }
memory run --rm --no-deps zev-astra python -B /opt/astra_relay.py --initialize
memory up -d --no-deps zev-astra zev-private
memory exec -T zev-astra python -B /opt/astra_relay.py --status
```

Paid mode additionally requires an isolated, pre-provisioned outbound bridge `lf-zev-private_astra_outbound` with only the relay attached. Restrict its egress to DNS and TLS to `router.hostinger.com`. It must have no access to the app, database, inference, production or other worker networks. Set `ZEV_ASTRA_KEY_FILE` to the absolute path of a protected regular file owned by UID 65533, with mode 0400. Never put key contents in environment variables, arguments or output. After confirming the account cap, set `ZEV_ASTRA_CAPPED_KEY=2500`. Add the paid overlay only after checking memory mode.

```sh
paid() { docker compose -f compose.yaml -f compose.astra-memory.yaml -f compose.astra-paid.yaml "$@"; }
paid up -d --no-deps zev-astra
paid exec -T zev-astra python -B /opt/astra_relay.py --status
```

Use one approved synthetic question in a fresh conversation, then its paraphrase. Check the source labels, a single additional reservation, provider usage and the private local fallback. No smoke, startup or health check should spend credits. Compare response times, resource use, restarts and health before and after. Revert on any regression.

## Keep, disconnect or revoke

Use the active Compose function, `memory` or `paid`. Review the actual text and evidence first. The review digest binds model, version, topic, prompt, language, timestamp and answer. Keep accepts only that exact current item. Normal entries expire after 90 days. Kept entries survive disconnection and restart until revoked or invalidated by a catalog revision. Revocation blocks that topic and language, including late in-flight writes and later paid retries. No automatic promotion to shared club knowledge or model-weight training occurs.

```sh
memory exec -T zev-astra python -B /opt/astra_relay.py --inspect offside en
memory exec -T zev-astra python -B /opt/astra_relay.py --keep offside en "$reviewed_digest"
memory exec -T zev-astra python -B /opt/astra_relay.py --revoke offside en
```

To stop spending, recreate only the relay with `memory up -d --no-deps --force-recreate zev-astra`. Verify network mode none and no key mount. Revoke the dedicated key when authorized. To remove the whole feature, stop the relay and recreate the original voice worker with the base file only, restore the reviewed pins, then recheck voice and both health endpoints. Keep both volumes. Do not use a volume-removing teardown.

## Offline verification

Run `python3 -B -m unittest discover -p 'test_*.py'` here on Linux. From the repository root run `node --test frontend/tests/zev-preview-release.test.mjs ops/zev/tests/local-profile.test.mjs`. CI checks normalized overlay configuration with placeholders. These checks use synthetic responses and never authorize live charges.
