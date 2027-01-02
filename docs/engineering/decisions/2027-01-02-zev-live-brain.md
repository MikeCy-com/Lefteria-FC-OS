# ZEV observed activity and bounded voice memory

## Scope, base and manager agreement

Mike requested lower voice memory during several hours of daily use, continuous
resource-aware self-improvement, updates after external human confirmation, and
clickable activity signals around the brain outside the chat transcript.

The new isolated branch is `feat/zev-live-brain-20270102`, based on the independently
reviewed PR #1089 candidate `0f24d32a6d01985f50211ae49e5451cf7e56468a`. PR #1089 remains
unchanged in its original checkout while its repository CI completes. This slice
includes current main `ac61c38d40c87d091861294559b56c71d548302c` as an ancestor.
It targets main as an explicitly dependent PR so every applicable workflow,
including the main-targeted disposable twin, runs on its exact head. Merge waits
for #1089, independent acceptance, current-main reconciliation and required CI.

Engineering Manager `engineering_voice` and Delivery & Quality Manager
`delivery_latency` independently inspected the implementation and directly
exchanged proposals, challenges and responses. Both returned **GO** before edits.
They identified that ordinary status polling can continually restart the existing
300-second quiet period, and that decorative canvas motion is not evidence of
model work. They agreed to reuse bounded metadata in the existing private activity
heartbeat acknowledgement and to remove optional repeated reads of full boards.

The Director additionally challenged pre-authentication passive-request handling.
Engineering accepted a provisional observation lease: count the request as active
until the exact authorized cached endpoint marks success; only then downgrade
without resetting quiet time. Failed, rejected, cancelled and unverified requests
remain ordinary activity. Never restore an old quiet timestamp over concurrent
real user activity. Interleaving and cancellation tests are required.

## Ownership

- Engineering owns the compact Python cycle activity projection and bridge
  acknowledgement, backend activity policy/cache/endpoint/registration and request
  accounting, matching Python/.NET tests, generated API contracts and OS map,
  and the exact authenticated GET entry in the existing preview route allowlist.
- Delivery owns the accessible activity component/validation/tests, foreground
  integration, brain animation lifecycle, removal of optional automatic refetch
  from the six canonical status boards, and real browser fixtures/evidence.
- The Director owns PCM allocation/serialization and its focused tests, this
  decision, source integration and publication.
- `knowledge_review` remains a read-only independent release reviewer. Manager
  agreement sets scope; it is not release acceptance or deployment permission.

## Activity and approval semantics

Use actual observed stage/check/proposal transitions with source identity,
revision and freshness. A cached observer must not call a model, search the web,
read the full task journal, or create a task. Missing or stale evidence is explicit.
Never reconstruct unobserved phases or expose hidden model reasoning. The view
can show concise explanations, actual actions, test results and approval needs.

Place up to four accessible activity controls around the full brain, outside the
transcript. Keep at most twenty recent observations, deduplicate identical
snapshots, pin focused/open details during fading, honor reduced motion, and stop
observation on hidden pages, revocation, session change or unmount. Foreground
signals describe the real local request/voice/review lifecycle and remain distinct
from confirmed background metadata. They contain no prompt or response bodies.

An activity click is read-only. Link to the existing proposal, exact-evidence
publication and release review forms outside chat. Preserve their authorization,
revision, test-attestation, plan-digest, expiry and confirmation requirements. A
proposal is not a tested release, and approval is not proof of installation.
Do not introduce a self-approval, automatic production rewrite or new provider.

Automatic evolution continues to obey fresh workload and memory admission at any
hour. State the actual installed source revision and checked targets. Existing
bounded code-patch families and source inspections must not be presented as a
complete audit of every repository file or as language-model weight training.

## Memory boundary

PR #1089 reduced the retained 20-second microphone PCM buffer from 3,840,000 bytes
at 48 kHz to 640,000 bytes at 16 kHz. Capture is cleared between turns and does not
accumulate across hours of conversation. This slice targets allocation on demand
and redundant serialization copies while preserving sample fidelity, the complete
utterance bound and cancellation behavior. Keep wire/model contracts unchanged.

The recording buffer can remain below 1 MB. Base64/JSON/fetch temporaries, decoded
playback, browser infrastructure and the speech/language models are separate;
do not claim the entire AI or browser fits below 1 MB.

Implemented PCM storage uses 12,288-byte pages allocated only as samples arrive:
zero PCM bytes before the first sample, 73,728 allocated bytes for two seconds
of retained audio, and at most 640,000 bytes for twenty seconds. Clearing a turn zeros and
releases every page. The encoder reads those stored little-endian bytes directly
in 3,072-byte blocks, eliminating the extra whole-clip PCM copy and binary string.
The existing JSON transport still needs a complete base64 string; its allocation
and JSON/fetch copies are not included in the PCM figure.

While waiting for the existing speech gate, keep the last 500 ms and its oldest
partial page, rather than retaining preceding silence. This uses at most 36,864
PCM bytes with the actual 2,048-sample callbacks across the supported rates.
Only complete earlier pages are zeroed/released; global source offsets and the
fractional resampling state stay intact. The existing 80 ms voice gate and
300 ms transmitted lead-in are unchanged. Once that gate opens, no more pages
are discarded until the complete turn is processed or cancelled. Engineering
explicitly accepted this bounded pre-roll change before implementation.

Seven focused audio/input tests pass, including exact PCM equality at 16,000,
44,100, 48,000 and 192,000 Hz, arbitrary starting offsets across page boundaries,
the complete twenty-second bound, bounded encoding blocks and release across
200 repeated short turns. The combined audio/private-voice suite has **34 passing
tests**, including a real host-callback fixture that feeds 5.7 seconds of initial
silence followed by a complete utterance and verifies identical uploaded PCM at
all four microphone rates. The repetition test is not a measured four-hour
browser or native-model soak test.

## Required acceptance

Verify actual transition provenance, cache revision/freshness/bounds, failed-auth
and request-accounting interleavings, ordinary-request admission, and zero work
activation by observation. Verify PCM equality across supported microphone rates,
bounded allocation, offset encoding, cancellation clearing and repeated turns.
Exercise the rendered activity view on desktop and phone, including duplicates,
stale/malformed data, focus/fading, reduced motion, session/visibility cancellation
and zero writes from activity controls. Preserve pending canonical review forms
when stopping optional polling. Complete independent exact-head review and
repository CI before merge; record actual results in the PR.

## Local verification and remaining release gates

- The complete local-agent suite passed **399 tests**. The private speech model
  code is unchanged by this follow-up; its preceding #1089 suite passed 42 tests.
- The backend Release build completed with **zero warnings and zero errors**.
  The web-admin configuration group passed observation scope, source freshness,
  pending-auth cancellation, concurrent-request interleavings, ordinary request
  accounting and backwards-compatible optional heartbeat handling. Policy checks
  passed **95/95**.
- API export startup returned liveness 200 and the intentionally unavailable
  database returned 503. The generated OpenAPI and TypeScript contracts match the
  new authenticated GET. The preview proxy initially rejected that unreviewed
  route; the final fix permits its exact method/path only. **85** focused generator
  and route tests passed, including denial of sibling paths, mutations and weaker
  authorization.
- The documented OS-map generator added the one new operation, handler,
  registration and frontend call link; tables, relationships, modules, pages and
  findings are unchanged. The regenerated-map check and **17** focused map/activity
  tests passed. Its existing inclusion in the source-bundle fingerprint correctly
  invalidates checks from the preceding bundle.
- The final frontend suite passed **3,163 tests**, with **one existing explicit
  skip** and no failures. Type checking reported zero errors and 63 existing
  warnings across 28 files. The adapter-node production build passed.
- Desktop and phone browser fixtures exercised real component rendering and
  request handling using synthetic providers. They cover observed transitions,
  duplicate suppression, focus retention through 24 updates with a 20-item cap,
  reduced motion, stale/malformed snapshots, hidden-page cancellation, zero writes
  from activity controls, paused idle canvas drawing and manual review forms.
  Six full status boards made no automatic reads during the 65-second observation.
  A manual refresh preserved a pending draft and review form.
- The independent reviewer additionally ran the final audio/private-voice/activity
  tests: **41 passed**. Review remains tied to the eventual exact commit and tree.

These are source and synthetic integration checks. They do not establish measured
four-hour browser RSS, recognition accuracy on human Greek speech, real-model
latency, VPS capacity or production installation. No model weights, provider,
deployment credentials or production data were changed. Repository CI and
independent exact-head acceptance remain release gates; merging alone does not
activate the installed service.

## PR 1090 integration with KVM 1

The owner requested repair and merge of #1090. The coordinator resumed
`a66a1dee17` on main `e479c10521`, which includes #1089 and #1091.
The only other open PR was #1092 at `5bce042fea`. Its review and optional
inference changes remain separate. No rollout is part of this repair.

The engineering and delivery managers both approved the integration after
checking the failed browser job and challenging the timing of the final
worker result. The coordinator owns the browser fixture, the cycle and
fingerprint reconciliation, the reader build context and the KVM 1 regressions.

- Job 164975308644 matched two recent local processing observations. The same
  failure reproduced in Chromium with the original fixture. Keep recent events
  visible and require a newer processing observation than the review the user
  just confirmed. Both report scenarios passed on desktop and phone after
  the change. The 41 audio, private voice and activity checks also passed.
- Package and fingerprint the activity and KVM 1 modules together. The reader
  still checks both code paths on its first idle step. Publish success only
  after the final resource check and the journal transaction. A paused or
  uncommitted check cannot become a pass. A fresh process cannot claim a
  check it did not observe. The private heartbeat reports the small reader's
  admission decision without authorizing unrelated background jobs.

Independent release review and CI apply to the reconciled commit. The tests
use synthetic fixtures and do not deploy the proposed update.
