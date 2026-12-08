# LOAD-01: isolated capacity acceptance and evidence

**Status: NOT RUN.** Scope: [#446](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/446) and [LOAD-01](../implementation/seo-performance-scalability-2026-11-28.md). This is an offline plan, not an execution script, hosting approval, or a statement of capacity. Do not generate load on the public site, the legacy system, or a shared or unverified preview.

## Before scheduling a run

| Required evidence | What to record privately and verify independently |
| --- | --- |
| Isolation | Dedicated target and database, app/edge/project/container identities, networks, separate writable volumes, media and backups. No writable dependency shared with production. Synthetic accounts and content only, outbound providers disabled or network-denied. No copied production database. |
| Revision | Exact green main SHA, immutable preview release manifest and archive checksums, and actual running image IDs, OCI revision labels, and architecture matching that bundle before and after the run. A SHA supplied as a collector argument is not runtime attestation. |
| Resource envelope | Measured CPU quotas, RAM, PostgreSQL and pool limits, storage class/IOPS, network limits, run-time configuration, dataset scale and separate generator headroom. Record the intended environment being represented and justify any mismatch. |
| Operator plan | Named infrastructure operator and independent reviewer, approved window, resource and error abort thresholds, maximum permitted spike dwell, pre/post integrity checks, cleanup owner and rollback plan. Freeze the workload and thresholds before seeing results. |

As a package reference only, [the `ad0f0023` preview publication](https://github.com/MikeCy-com/Lefteria-FC-OS/actions/runs/48008242077/job/147281194554) has a [SHA-pinned prerelease](https://github.com/MikeCy-com/Lefteria-FC-OS/releases/tag/preview-ad0f002343b9c557690daa2a642efbf90f4fa83f). Select and reverify the intended SHA at scheduling time. The checked-in default preview caps web/API/PostgreSQL at 0.15/0.35/0.20 CPU respectively; the documented production defaults are 1 CPU each. Neither is evidence of the actual VPS. The existing 30 sequential GET collector can establish basic preview health after isolation is verified, not load or resource equivalence.

## Draft workload for approval

These are proposed synthetic proportions, not measured traffic. Use independently authenticated synthetic sessions and varied, populated, exact-scope records, not one repeated token or a small list of cache keys. Use normal request paths through the authorized edge, not direct worker/database shortcuts. Establish sessions during preparation with fakes; measure any separate login or role-switch scenario explicitly. The normal mix does not send SMS, push, email, payments, posts to social providers, or requests to third-party embeds.

| Cohort | Steady VUs | Normal journey examples | Proposed minimum completed journeys/minute at 500 VUs |
| --- | ---: | --- | ---: |
| Public guest | 250 | Home, Academy, news list and exact article, fixtures or results | 125 |
| Signed Fan | 125 | Fan feed, exact match detail, existing predictions; scoped write only for an approved synthetic match | 60 |
| Academy/family/coach | 100 | Scoped calendar plus attendance or private progress; split Parent, Player and Coach and sample each separately | 45 |
| Staff | 25 | Scoped work queues and published-state reads; a small approved reversible synthetic write sample | 10 |

Each journey includes role-specific seeded think time between meaningful actions; vary records independently and avoid synchronized bursts except the deliberate spike. Before execution pin endpoint/method/class, role and cadence, per-critical-class request/sample floors, distinct active-account minima, distribution (including each role inside shared cohorts), payload volumes and permitted write budget. Record achieved API request rates and completed journeys per cohort, not just planned VUs. Counts above are provisional pacing floors, not performance results or permission to write. A default-off capability is either separately authorized for synthetic use or omitted and declared unmeasured, not silently counted as a fast denial.

## Sequence, acceptance and failure

1. **Preflight and baseline.** With approved isolation and revision, verify representative successful submissions/reads, exact authorization, expected denial controls, provider isolation and no-store behavior for private responses. Verify the generator can sustain the workload with headroom. Record a low-load baseline and keep warm-up/ramp results separate.
2. **Steady period.** Hold the agreed distribution at **at least 500 active VUs for 60 uninterrupted minutes**, with 60 complete contiguous UTC minute records. A VU is an assigned user running a journey including its think time, not an idle connection or account. Record attained minimum and maximum VUs and completed journeys per cohort. A transient peak, missing minute, missing critical samples, stalled users, capped generator or unmet throughput/coverage floor does not pass.
3. **Controlled spike and recovery.** Only after steady succeeds, ramp to **1,000 active VUs** for the independently approved minutes and within a hard maximum. Stop before exceeding limits or if integrity, isolation or provider-disable checks fail. Agree allowable degradation/error intervals, stop thresholds and time to recovery in advance; record the actual hold and verify ready status, error/latency recovery, connection headroom and draining queues after return to normal traffic. Never blend spike numbers into steady acceptance.
4. **Post-run.** Reconcile only synthetic attendance/ballots/workspace changes, expected idempotence, private-role boundaries, stale or duplicate jobs and untouched non-fixture data. Verify cleanup and absence of external deliveries, crashes and cross-environment side effects. Keep failure evidence, then reset isolated fixtures according to the pre-agreed plan.

Evaluate these on the **steady** window, with explicit sample counts and versions:

- **Normal API p95 <500 ms**, per pre-registered critical endpoint/class and for the whole normal API window. Use single-window samples or mergeable histograms with resolution to classify the 500 ms boundary, not the average of minute p95s. Only valid successes enter this latency figure. Reject a result that reaches 500 ms, masks an individual critical path in fast guest reads, or has too few samples.
- **HTTP 5xx <0.1%** of HTTP responses to ordinary workload attempts: exact nonzero denominator, include failures/retries, and no rounding before comparison (`1000 × 5xx < ordinary HTTP responses`). Record no-response timeouts, transport errors, unexpected 4xx, malformed successes, failed intended journeys, and dropped starts/iterations separately against agreed error limits. Expected authorization-denial probes use a separate cohort/denominator and must deny correctly; unexpected access is an immediate stop, not successful throughput.
- **Integrity and recovery:** zero corruption, crashes, unauthorized access or provider side effects; required recovery and cleanup completed. Report web loading and interaction measurements separately from API p95. Do not infer field Core Web Vitals from API numbers.

## Sanitized evidence record

Record UTC/operator, pinned plan and candidate SHA, package and restricted evidence references, approved resource envelope, synthetic record counts and feature scope; then provide the window times, per-minute cohort VUs and throughput, per-class successful sample count/p95, HTTP attempts and responses by class, errors by category, generator/service saturation, and isolated spike/recovery and integrity results. Reconcile counters so denominators cannot drift. Keep hostnames, raw logs, credentials, private IDs, session data and evidence containing real records in access-controlled operator storage, not GitHub or public artifacts.

Keep independent **isolation/image/resource** evidence separate from calculated workload results. Mark **NOT RUN**, **BLOCKED**, **FAIL** or **PASS for this named workload and envelope only**. Never use a preview smoke, package publication, idle connections or synthetic counters alone as evidence of 500-user production capacity.
