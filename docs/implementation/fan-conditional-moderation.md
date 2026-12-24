# Fan posts: conditional content review

## Owner direction and scope

The owner requested normal fan posting without blanket administrator approval on
20 December 2026. A positive word/rule or semantic-content flag is the reason to
request human review. Following, bilateral messaging consent, reviewed adult
profile eligibility and comment moderation retain their existing separate rules.
Standing owner authorization covers source fixes, tests and eligible merges;
security checks, CI and an independent exact-commit review remain mandatory.
This document is not evidence of an installed worker or a live deployment.

Baseline: `3e706d83f8516c48506936b563179ef2be3ab39e` (PR #987).

## Initial release boundary — text only

Proposed restricted rollout for #988: newly submitted photos and videos remain
private, including ordinary moderator approval, until qualified visual child-safety
handling has been implemented and accepted. Media never reaches the generic
analysis worker in this rollout. Existing published history retains its visibility,
revocation and withdrawal rules; this is not retrospective safety certification.

A positive mandatory child-safety category is held outside ordinary approval.
The ledger retains the protected safety signal, and future submissions of the
same post remain unavailable. A local literal match cannot bypass the required
semantic text check, even when the provider is unavailable. The UI distinguishes
permanent rollout/safety holds from a retriable technical failure. Qualified
handling, false-positive resolution, reporting and operational activation require
separate review; no automatic media publication or live worker activation is authorized.

## Publication authority

An explicit nonprivate publication request keeps the existing session, ownership,
expected-revision, audience, eligible-profile, nonempty-content and processed-video
checks. It increments the revision and creates a `checking` assessment. Saving or
editing a private draft never requests publication.

The production worker claims text-only submissions with the versioned policy.
New visual submissions remain unavailable without a provider request. The database binds the lease
to the post revision and a digest of its text, audience and complete media bytes.
External analysis runs outside the database transaction. Completion locks policy
then post, verifies current revision, snapshot, lease and author/media eligibility,
and commits one of these outcomes:

| Outcome | Post behavior |
| --- | --- |
| Required text checks completed without a selected flag | `published`, with `published_revision = revision`; no administrator action |
| A fully checked text submission matched an ordinary literal or semantic flag | `pending`, with bounded reason codes; the existing human queue can review that exact revision |
| New photo/video submission or mandatory child-safety hold | `checking` / `unavailable`; no ordinary approval, no visual provider request; a mandatory hold survives same-post resubmission |
| A transient provider failure | `checking` with delayed automatic retry, up to three attempts |
| Missing configuration, malformed/incomplete analysis or exhausted retries | `checking` / `unavailable`; remains nonpublic; ordinary technical failures can be explicitly retried |
| Content, audience, media or author eligibility changed | Discard the stale result; never restore withdrawn content |
| Policy changed while analysis was running | Requeue under the current policy before any automatic publication |

Existing shared-feed and protected-media visibility continues to require the exact
published revision, current author eligibility and the selected follow/friend/block
boundaries. A clean result is not a lasting permission to read content after a block,
profile withdrawal or edit. Neither the fan API nor the normal app/admin database
roles may submit a trusted worker verdict.

Only owner/admin projections include assessment status and reason codes. Other
readers receive `moderation: null`. No raw transcript or provider response is stored
in the assessment ledger. A human approval remains an explicit current-revision
decision after an actual flag; administrators cannot approve `checking` items.

## Late mandatory-signal correlation (technical candidate)

A delayed mandatory text result is distinct from authority to publish. Every
issued text claim stores a private hash of its random lease token, snapshot
digest, original policy version and timestamps. The proposed correlation window
is the original ten-minute lease plus one hour. Completion consumes matching
proof once; wrong tokens, malformed signals, consumed receipts and results
outside that window cannot create a late safety record. The next claim removes
expired correlation receipts. This is a technical candidate window, not an
approved safeguarding retention policy or a guaranteed wall-clock purge when
the worker is stopped.

An authenticated late mandatory signal records only the old job reference,
original policy version and receipt timestamp in a separate private table. It
never publishes or restores any post. An edited, withdrawn or deleted post is
left unchanged. If the identical submitted revision and snapshot still exist,
the existing private safety hold contains that exact content, invalidates the
current lease, and removes any published revision marker; an ordinary moderator
or a later clean verdict cannot clear it. A late signal on a different revision
does not impose a new account-wide penalty or automatically alter the newer post.
Neither table is accessible through the app/admin APIs or direct worker table
grants. There is no stored body, media, raw lease token or provider payload in
the new records, and no new external report or notification is sent.

The correlation tests cover old revision, withdrawal/deletion, wrong token,
malformed result, replay, lease rollover, already-published identical snapshot,
expiry and policy change. Qualified escalation, evidence retention/deletion,
false-positive resolution and any live-provider release still need explicit
safeguarding approval; the code and these synthetic tests do not establish that
operational decision. Keep live provider activation prohibited.

## Administrator policy

`GET/PUT /api/admin/social/fan-content/policy` uses the existing First Team
SuperAdmin cookie, Origin/header and database authorization boundary. Writes are
optimistic (`expected_version`) and audited. Policy fields are a maximum of 100
literal words/phrases of 80 Unicode scalars and an allowlisted category selection;
`sexual/minors` remains required. Literal terms must contain a letter or digit.
There are no administrator-supplied regular expressions.

The comparison form uses NFKC, Unicode case folding, accent/default-ignorable
removal and token/phrase matching. Display text is preserved. This handles common
Greek case/tonos/final-sigma variations without treating an ordinary substring as
a banned word. Greeklish and deliberate spelling variants may need explicit terms
or semantic detection; normalization does not guarantee their detection.

The policy response includes last worker contact and counts of current queued or
unavailable assessments. Last contact does not prove provider health. Completed
published posts and already flagged human-review decisions are not retroactively
reclassified by a settings edit. New submissions and unfinished automatic checks
use the current policy.

## Retained visual analyzer — isolated synthetic tests only

The following describes the existing codec and adapter test capabilities, not production publication clearance. `run_once` refuses visual claims and the canonical SQL admission, claim, completion and ordinary approval paths independently enforce the restriction.

`ops/fan-moderation` is a separate trusted host worker with a dedicated database
role. The existing video transcoder remains responsible for creating playable,
bounded media. Semantic analysis uses the actual sanitized attachments, not file
names or a browser-supplied verdict.

The moderation adapter uses the established OpenAI moderation API for text and
images. Some categories are text-only in that API. The adapter checks supported
input-type coverage and does not claim that every configured text category is
visually detectable. Provider requests, responses and logs are bounded, and tests
use fake providers rather than real user content or live API calls.

Video profile `fan-content-v1` extracts the first frame at/after each second plus
the final decoded frame, at most 61 frames for the existing 60-second limit. It
also extracts bounded audio, verifies absent/digital-silent audio or transcribes
speech, and checks that transcript for literal rules and semantic flags. Recorded
coverage and timestamps describe samples and speech transcription. This is not
exhaustive video certification or recognition of every nonspeech sound. Brief
between-sample content, transcription errors and classifier errors remain possible.

Decoding stays in a rootless, read-only, resource-limited, networkless container.
The decoder receives no API key, database credentials or container-management
socket. The trusted orchestrator validates its bounded output before provider
calls. Extraction failure, missing audio analysis, incomplete batches and malformed
provider results cannot become a clean decision. The isolated visual analyzer can stop on a positive signal. This does not grant ordinary approval or visual clearance in the restricted rollout.

## Migration and recovery

Append-only migration `20261220120000_FanConditionalModeration` adds policy and
assessment tables, `checking`, and narrowly authorized functions. Existing pending
text-only submissions are queued; pending visual submissions become unavailable and stay private. Existing private drafts and
published history stay unchanged. No normal API startup performs migration.

Deployment prerequisites are the compatible API/client, applied migration and
runtime grants, and an installed/configured moderation worker. Its separate
credential receives only `claim_fan_content_check` and `finish_fan_content_check`
through `ops/postgres/fan-content-worker-grants.sql`. API/admin roles receive no
direct assessment-table or worker authority. Provider credentials belong only in
the worker's protected environment. Existing fan video upload still requires its
separate processing capability and installed codec worker.

Use forward recovery. The migration deliberately refuses a destructive `Down` so
private history and moderation evidence cannot be erased by rollback. On worker
failure, pause the worker and keep the compatible schema/API/client: unfinished
posts stay nonpublic. Correct configuration/code, then retry eligible text technical failures
through the author's explicit publication action. Do not retry or remove the separate safety/visual holds through ordinary moderation. Do not mark checks clean with a
SQL update or switch unavailable items to routine human approval. A policy edit
invalidates in-flight results automatically.

## Verification surfaces

- PostgreSQL `fan-content-checks.sql`: clean publication, flags, unavailable/retry,
  policy version conflict, role boundaries, incomplete text coverage, wrong lease,
  edit/snapshot/withdrawal/deletion/eligibility races, visual admission/claim/forged-verdict/ordinary-approval denials, same-post mandatory hold and assessment privacy.
- Existing `fan-social-checks.sql`: visual hold and historical synthetic published-media fixtures for audience, media, profile,
  following, engagement and codec queue boundaries.
- Identity HTTP suite: real authenticated publication/lease/completion path using
  a fake text semantic verdict, private visual holds and separately identified historical media delivery fixtures, and cookie-authenticated
  policy reads/writes, invalid input, unauthorized roles and stale versions.
- Worker tests: Unicode phrase matching, required text provider check before ordinary word flags, production media hold with zero provider/codec calls, mandatory safety signal preservation, provider format/coverage failures, and retained synthetic visual analyzer/codec tests without live provider calls.
- Frontend tests/browser fixture: clean/checking/flagged receipt handling, finite
  refresh, unavailable retry, versioned administrator controls, separate flagged
  review, desktop/phone playback and existing following/messaging flows.
- Required release gates remain Rewrite CI, browser CI, policy checks and an
  independent review of the exact candidate commit. Local extraction or a green
  source test does not establish a deployed provider or worker.
