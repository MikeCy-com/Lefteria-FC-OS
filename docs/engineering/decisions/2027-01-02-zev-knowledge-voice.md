# ZEV official references, Greek voice and response latency

## Scope and manager gate

User priority: improve ZEV inside `MikeCy-com/Lefteria-FC-OS` with official coding
references, Greek grammar and recognition, and faster longer text/speech. Retain
the prior removal of Ollama and workload-based idle research. No separate ZEV
repository, model-provider switch, live deployment, new permission or weight
training is part of this slice.

Baseline: GitHub main `ac61c38d40c87d091861294559b56c71d548302c`, verified on
2 January 2027; no open PRs at scope reconciliation. Dedicated branch:
`feat/zev-knowledge-greek-speed-20270102`.

The Director invoked the repository team-cycle, engineering-cycle and performance
skills. Engineering Manager `engineering_voice` and Delivery & Quality Manager
`delivery_latency` independently inspected the source and exchanged proposals and
challenges directly before edits. Both returned **GO**. Delivery challenged hint
hallucinations, loss of answer verification and partial-command handling. Engineering
responded with unchanged ASR model/INT8/thread/decoding baseline, conservative VAD,
exact-silence handling, explicit-request-only additional answer review, and complete
input or explicit refusal. The 1,536-token private model context must be checked;
raising a character cap alone is not safe long-context support.

Ownership: Director owns official-source router/cache, research/curriculum
integration, their tests and this decision. `engineering_voice` owns private voice
runtime/reasoning/worker/smoke and backend voice policies/tests. `delivery_latency`
owns the ZEV chat/capture/playback client, matching tests and browser evidence.
`knowledge_review` remains read-only and independently reviews the exact candidate.
Manager agreement sets scope; it is not deployment or release approval.

## Attachment decision

The 106.67-second first attachment visibly explains feedforward, convolutional,
recurrent, autoencoder, GAN and transformer networks. The 11.49-second second
attachment visibly presents agent loops, MCP, specialist roles, a gateway, inference
costs, evaluation, guardrails, observability and an agent harness. Frames across both
clips were inspected with Video Understanding. Audio was unavailable to the active
model, so no spoken-content claims are made.

The second is the practical application blueprint for this work. The videos describe
different levels of a system, not two interchangeable trained models. ZEV already has
a private model, fixed tool registry, role boundaries, an idle research cycle, review,
bounded memory and a release workflow. Extend those parts instead of adding another
orchestrator or loading six network types. An MCP adapter or extra agent process is
not needed merely because it appears in the diagram.

## Implementation decisions

- Official references are selected deterministically after existing public-question
  validation. Fetch only exact reviewed host/path/version candidates, retain source
  provenance and treat content as untrusted evidence. Existing source extraction,
  DNS pinning, TLS, response caps, timeouts and cancellation remain in force.
- Cache fetched public documentation only, with fixed count/byte/age/revision limits.
  Do not cache prompts, recordings, private code, personal records or answers.
- Use fixed public curriculum topics in the existing idle cycle. Weight training,
  arbitrary self-written instructions and production source rewriting remain outside
  that cycle. Research methods require existing evaluation and rollback controls.
- Keep Greek spelling/grammar guidance separate from transcription. Do not repair a
  transcript by guessing changed names, numbers, negatives or commands. Actual ASR
  quality requires a consented, representative Greek/English audio evaluation.
- Accept a bounded complete private chat input up to 2,000 UTF-16 units. Above the
  old 500-unit action scope it is read-only and cannot trigger automatic web search,
  stored-memory lookup or a club action. The private model receives a fitting complete
  prompt or returns a clear split/shorten response; it must not shift away the start.
- Retain the 20-second complete-utterance bound. Capture into bounded 16 kHz PCM and
  reject an incomplete command at the limit. Sentence playback has one lookahead,
  immediate cancellation and renewed session/visibility checks.

## Acceptance and release evidence

Required: official-source spoof/wrong-version/expiry tests; real bridge and child-entry
source extraction with fake network; full existing idle/research regressions; private
voice no-model startup/silence/timeout/cancel/context tests; backend authorization and
adapter checks; full frontend tests/check/build; desktop and phone long-input interaction
and playback/capture lifecycle regressions. Use synthetic data and fake providers.

Record exact results and final candidate/tree/CI in the PR before merge. Independent
release acceptance and current-main integration are separate gates. No live model,
native microphone, noisy Greek accuracy or VPS capacity is claimed from fake-provider
tests. Deployment remains unverified until the actual pinned image, models, permissions
and host capacity are checked.

### Completed local verification

- Local-agent Python suite: **393 passed**. The official-document bridge test
  fetches the source once for two same-document requests, preserves citations,
  and proves the cache contains the public page rather than either question.
- Private-voice Python suite: **42 passed**, including a real loopback server
  that trickles response bytes and must stop at the absolute model deadline.
- Backend Release integration build: **0 warnings, 0 errors**. All **95 policy
  checks** and the web-admin configuration integration group passed, including
  complete multiline input, escaped Unicode transcripts, permission and rate
  boundaries, passive readiness, and existing background activity controls.
- OpenAPI export/startup smoke and exact-lockfile client generation passed;
  `contracts/openapi.json` and the generated TypeScript schema are unchanged.
- Frontend: **3,152 passed, 1 existing explicit skip, 0 failures**; Svelte check
  has **0 errors** and **63 existing warnings in 28 files**; the production
  adapter-node build passed. Focused audio/input/lifecycle checks: **43 passed**.
- Real Chromium interactions passed at desktop 1440 × 1000 and phone 390 × 844:
  multiline input including a trailing newline reaches only the private answer
  endpoint; 2,001 UTF-16 units remain in the editor and are explicitly rejected;
  voice/wake/follow-up, public-source review and repeated report polling retain
  their existing lifecycle. Fixtures use synthetic data and fake service replies.
- `agent.os_map --check` and `git diff --check` passed.

The microphone capture buffer is now 640,000 bytes instead of 3,840,000 bytes at
48 kHz (5/6 less retained capture memory). This is a deterministic allocation
comparison, not a whole-application or VPS memory benchmark. Ordinary private
answers use one completion; explicit verification can request a second within
the same time/context limits. No wall-clock response improvement or Greek
recognition accuracy percentage is asserted without the actual models and host.

The existing shared-knowledge editor rejects query-bearing citation URLs. Keep
the pinned Microsoft `view=aspnetcore-10.0` URL in research results and receipts;
do not remove its version to force it through that separate publication policy.
All other catalog versions are repository targets, not a claim about deployment.
