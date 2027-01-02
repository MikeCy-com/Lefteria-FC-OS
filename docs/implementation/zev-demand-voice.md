# ZEV speech memory lifecycle and local deployment profile

## Scope and gate

The owner requested that ZEV remain lightweight, preserve its available capabilities,
and activate its configured features through deployment. This follow-up implements
the speech-lifetime package from the efficiency brief. It builds on the reviewed
idle-research/native-inference change in PR #1087.

Baseline: `5a46745b8593350fe1a52ddfcbfe9630b3277d2e`.
Working branch: `codex/zev-demand-voice`.

Engineering Manager and Delivery & Quality Manager both returned **GO** after
exchanging cold-start/deadline, readiness and native-memory concerns. The agreed
first slice preserves existing model identities and the API's 45-second
transcription, 25-second speech and 80-second answer limits. Cold initialization
consumes the relevant operation's budget. A timeout must not leave a native
loader running in the background.

The inference specialist owns the private voice worker, managed speech process,
focused tests, worker Compose mounts, operator smoke and voice README. The
Director owns CI integration, the exact voice-worker mount contract, frontend
readiness presentation and this implementation record. A separate read-only
reviewer must inspect the final exact head. The reader-mount correction in PR
#1087 is incorporated as this branch's baseline; speech/profile changes remain
in this separate follow-up.

## Speech behavior

The HTTP controller and text-answer path stay independent of heavy speech
imports. One managed child loads recognition only when transcription is
requested and loads each of the existing Greek/English voices only on demand.
Warm use can retain both voices. A configurable idle interval allows reuse during
a conversation and ends the child after inactivity, returning its native
allocations through process exit. Expiry never interrupts an active speech job;
operation timeout, cancellation and shutdown terminate and reap it.

Non-waking private status reports controller/lifecycle state without claiming
that model quality or deployment readiness has been verified. It cannot start a
child or keep an unused model warm. Prompts, audio and session data are not part
of lifecycle status.

The separate pinned voice language-model service has its own lifecycle. Speech
child exit does not unload that model, and this slice does not add unsupported
native-server flags.

## Evidence and deployment boundary

The baseline worker imports NumPy, faster-whisper and Piper and constructs the
recognizer plus both voices before its first request. Safe fake-loader
instrumentation recorded one import of each library and one construction of each
of those three models. The updated controller recorded zero of these imports or
constructors for startup and the same arithmetic answer. These are isolated
fake-loader observations, not native model benchmarks. Real short-lived child
PIDs verify process exit and reaping without downloading model weights or
sending data to a provider.

The speech suite currently contains 26 passing tests, including Greek/English
model reuse, expiry without polling, cancellation through a real HTTP connection,
timeout/shutdown cleanup, bounded partial IPC and a slowly arriving request body.
Independent review found the initial body reader used an inactivity timeout;
the corrected reader enforces an absolute deadline before model startup.
The preview suite contains 20 passing tests, including the complete reader
metrics pair and the exact read-only speech runtime module beside its controller.
Both mount regressions were reproduced against the preceding validator first.

Functional/lifecycle verification and measured native memory savings are separate
results. The selected image, installed models, cold-start times and process/RSS
release must be checked on the actual isolated host before claiming a RAM
reduction or enabling the deployed configuration. Existing CPU/RAM limits remain
in place until measurements justify a change. No production service or data is
changed by this source update.

## Local profile and capability evidence

Both managers also approved the next slice: an explicit `full-local` profile
with actual API/worker environment candidates and the existing Compose projects.
`backend_activity` owns the profile preparer, explicit bounded operator preflight,
focused tests and preview Compose/environment/runbook integration.
`zev_repo_review` owns the passive backend capability projection, its checks and
generated API contract. Root owns frontend presentation/browser coverage and CI.

The selection is `Zev:DeploymentProfile` (`manual` by default, or `full-local`).
The self-check remains a configuration-only read: selected and configured states
are separate from runtime verification. Missing required settings block a
requested capability; valid API settings leave runtime unverified. No observation
time, model identity or deployment proof is manufactured from the report time or
application revision. The worker's lifecycle observation has its own narrower
meaning and cannot prove speech quality or overall readiness.

The profile keeps local repair selected and preserves existing grants, reviewed
publication and isolated runners. Hosted models are unselected in the local
profile. Existing real-model smoke checks remain explicit operator actions;
ordinary status reads do not wake models, call external providers or start builds.
Model provisioning, measured host capacity and actual deployment remain separate
activation evidence. Hosted inference selection, new paid usage and external
private-data transmission require a resolved provider choice.

## Focused validation

The final source was checked with the following local evidence:

| Check | Result |
| --- | --- |
| Speech lifecycle and HTTP cancellation/deadline suite | 26 passing tests |
| Local profile preparation and preflight suite | 29 passing tests |
| Installation/capability and preview mount regression suites | 31 passing tests (11 + 20) |
| .NET Release build | Passed with zero warnings and zero errors |
| Web-admin configuration policy runner | Passed, including 25 DI cases and passive capability, speech, self-check, web and idle-admission groups |
| OpenAPI export and TypeScript API generation | Passed |
| Frontend type/Svelte check | Zero errors; 63 existing warnings in 28 files |
| Production frontend build | Passed |
| Existing isolated browser scenario | Passed on desktop and phone, including ordinary disclosure click and wheel-scroll visibility of blocked/unselected rows |

The existing isolated browser scenario covers desktop (1440 by 1000) and phone
(390 by 844) layouts using the production frontend build and synthetic API
responses. It checks repair consent, the idle policy, configured-only capability
wording, the blocked scheduled-research row and unselected hosted row, disclosure
scroll reachability, and absence of additional model/web/repair dispatches.
Browser artifacts identify the tested helper, integration and fixture hashes.

An initial local dependency-directory symlink produced generated route-type
errors; checkout-local generated dependencies corrected the test setup. A later
concurrent broad frontend test/check attempt exceeded the temporary environment's
resources and was stopped. It is not recorded as a full-suite pass. The final
frontend check and build ran sequentially and passed. Exact-head repository CI
is a separate required merge gate.

The disclosure's initial browser click encountered a local actionability/frame
delay with visible geometry and no CSS animations; a frame probe also stalled.
Normal clicks subsequently passed on both viewports. The final fixture focuses
the navigated page and retains ordinary visibility/stability/hit-target checks
with the same 30-second budget used for its screenshots. It does not force clicks,
toggle the disclosure through script, or change product styles to obtain a pass.

The profile report is not a host-wide capacity reservation, and this work does
not arbitrate every model/build/monitor job through a global semaphore. Actual
native speech/model behavior, combined peak memory, cold-start latency, answer
quality and deployment remain explicitly unverified until the documented host
checks run. No production service was changed by these local tests.
