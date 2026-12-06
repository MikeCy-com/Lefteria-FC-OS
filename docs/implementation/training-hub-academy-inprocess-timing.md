# Academy Training Hub: disposable timing smoke

This diagnostic is part of the four-week Academy HTTP integration fixture. It runs only in the in-process ASP.NET test server backed by the verified disposable PostgreSQL fixture. It uses one already authenticated synthetic Academy session and the existing completion state. It has no target URL, account list, rate knobs or deployment step.

The diagnostic records two sequential warm-up reads, then three batches of four concurrent requests to the version-zero Training Hub read operation. It verifies private non-cacheable responses for the exact existing unit and checks that assignments, lesson completions, grades, enrollments, and notice rows do not change. The test log reports descriptive milliseconds for this run only, without credentials, learner identifiers or response bodies.

Four overlapping requests from one session are not four active users. Timings include in-process request handling and the disposable database, not browser, proxy or network latency. Do not compare them directly with hosted data or treat them as p95, a throughput limit, a latency threshold, or proof of the 500-user objective. The hosted release test remains blocked on the isolated environment and resource evidence in #446 and separate authorization.
