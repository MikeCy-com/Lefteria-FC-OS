# Four-week Academy learning journey

This disposable PostgreSQL test follows one synthetic Academy learner through four individually reviewed weekly units in Greek. It uses the authenticated mobile enrollment and delivery APIs, checks lesson completion and Day 4 quiz access, submits actual answers, and uses Day 7 to advance to the next approved unit. Retries must keep the original enrollment and previously completed weeks. With no fifth approved unit, advancement must not change the four completed weeks. After logout, the tracked session cannot read the private learning journey.

The fixture verifies the isolated test database before writing. It advances only the current fixture unit's release clock instead of waiting for real days, keeps all earlier learning records unchanged, then cleans up the fixture. The catalog preflight validates configured content separately. This proves neither a real four-week pilot nor paid Fan coverage. No live curriculum was released.
