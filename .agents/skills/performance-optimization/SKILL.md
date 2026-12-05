---
name: performance-optimization
description: Measure and improve a slow Lefteria FC OS page, API call, or PostgreSQL query. Use when load time, repeated requests, or a query plan is the problem. Do not start a load test against production.
---

# Performance optimization

## Required inputs

- The route or endpoint.
- A baseline measurement from the same environment you will remeasure.
- Confirmation the target is isolated. The preview baseline script is read-only and is not a concurrency test.

## Specialists

`performance-engineer` measures and changes one bottleneck. `backend-engineer` owns an index or query migration. `frontend-engineer` owns a request waterfall. `security-engineer` checks that a faster query did not drop a scope filter.

## Steps

1. Record the current timing, query, or request count. Read `scripts/performance/preview-baseline.py` before measuring the isolated preview. It refuses authentication, writes, redirects, and production targets.
2. Change one cause. Prefer an existing index or a removed duplicate request over a new cache.
3. Do not put an authorized or youth response in a shared public cache.
4. Re-measure with the same command and report both numbers.
5. There is no in-repo 500-user load harness. Do not invent one, and do not send concurrent traffic to the live site or the preview unless the operator has authorized that isolated run.

## Testing

- `python3 -B -m unittest discover -s scripts/performance -p 'test_*.py'` after changing the baseline script.
- The page or endpoint's existing functional test, so the optimization did not change results.
- `EXPLAIN` on the disposable database for a query change. Keep the plan with the before and after note.

## Acceptance

- The same measurement improved, or the change was reverted because it did not.
- Authorization and the returned records stayed the same.
- No production host was used as a load target.

## Failure recovery

- If latency gets worse, revert the single change and keep the baseline.
- If a query plan suggests a sequential scan but the filter is the tenant scope, keep the filter and narrow the index instead.
- If the preview baseline cannot verify isolation, do not run it.
