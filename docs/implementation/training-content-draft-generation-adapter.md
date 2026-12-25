# Automatic Training Hub content development — preparatory provider adapter

Owner priority, 25 December 2026: after completing the annual School draft curriculum, allow automatic inspection and creation of additional digital educational content and simulator scenarios. Football School is independent of Academy physical training, drills and coaching methodology. Extend existing systems; no second learning, scoring, publishing or game engine.

## Current source baseline

Main cf564dac0ec98520bbe72b1f3c08e5e70a82eca8; #1031 holds the independent 365-day 2027 curriculum. Existing School review/age policy, curriculum versions, capstone authority, education worker, provider transport and passing-scenario version review remain authoritative. Current worker accepts leased education article briefs; the cohort scheduler is a separate, restricted preview-only demand path. Neither is silently converted into a general content generator. Existing passing Rule V1 supports moving, passing and waiting, not shooting, tackles or arbitrary new gameplay.

## Proposed bounded first slice

- Application inspection consumes only explicitly projected catalogue coverage by domain, age band, locale, position and topic. Supported states: missing, review_pending, available, withdrawn, unavailable. Reject duplicate or malformed scopes; absence of a row is never a gap. Select at most one explicit missing scope per domain per invocation, deterministically. No learner identities, real scores, private observations, attendance or personal data.
- Existing education provider gains a separately default-off TrainingHub:DraftGenerationEnabled flag, also requiring the existing AI enable flag. Reuse its bounded HTTP transport, configured model, no tools, store=false and moderation. No new credentials, provider service or endpoint.
- School proposal contains an original conceptual lesson and one private proposed comprehension question; not an approved unit or capstone. No physical activity requirements, no drill linkage. Simulator proposal contains title, objective and existing Rule V1 definition only; shared server decoder and deterministic replay prove at least one initial clear received pass. Decision-focus scenarios additionally require a contrasting blocked lane. No AI-generated executable logic, modified scores, real results or run issuance. Strict output shape/size and moderation failure discard candidates. Review/age suitability and semantic correctness remain human decisions.
- Both return editorial-review-required proposals with delivery disabled. There is deliberately no runtime caller, persistence, scheduler registration, new grant or publication path in this source-only adapter. Per-invocation limit is not a durable quota. No provider calls are made in implementation/testing here.

## Remaining integration gates

1. Read-only canonical catalogue inventory adapter under a separately reviewed least-privileged authority; explicitly distinguish review-pending and withdrawn from genuinely absent content. Inspect actual current School and scenario reviews, not private learner data or stale draft counts. Add rollback/concurrency tests and safe projection schema.
2. Versioned administrator-controlled schedule, target coverage, budget, lease/idempotency and retry/backoff; persist only private proposals in existing editorial/scenario preparation flow with provenance. Do not generate duplicate proposals or overwrite reviewed content; use canonical version review rather than write directly to approved records. Keep existing manual education worker and cohort permissions separate. Default off.
3. Add review UI and approved import mapping through existing curriculum/quiz/scenario authorization, independent coaching/technical/editorial checks, 96-hour School assessment and server replay unchanged. Generated questions/answers never appear in a learner DTO before authorized feedback.
4. Only after isolated verification and explicit environment/provider budget authorization, consider preview activation. No production deployment, external provider activation, learner issuance or scheduled publication.

## Evidence and gate

Source-only preparatory adapter and fake-provider regression checks. No local .NET SDK, actual hosted CI, live catalogue inspection, independent manager exchange or release approval claimed at authoring. Owner requested scope; remaining new runtime integration is HOLD until the project manager/review gate is recorded. Keep the existing serial merge queue and preserve prior approved scope. Tests run inside existing Identity integration runner before any disposable DB fixture, using an HttpMessageHandler fake; no network or credentials used. Tests cover disabled paths, explicit gap selection, duplicate/invalid scopes, exact schema, playable/blocked-lane geometry, private draft state, moderation, refusals and request bounds. Full hosted compile and test evidence required.
