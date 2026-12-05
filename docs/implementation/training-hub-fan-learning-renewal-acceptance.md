# Paid Fan learning continuity after renewal

This test covers LEARN-05 from [#626](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/626). It exercises a real signed-in Fan through the app's private HTTP routes after the learner has completed the first lesson and submitted its assessment. The fixture uses disposable PostgreSQL and synthetic payment records; it never contacts a payment provider.

A refund removes Player-track access. A separate captured Parent-only purchase and a pending Player purchase do not restore educational Player access. Only the distinct captured Player-track payment restores the same learner, assignment, unit version, release clock, completed lesson, and recorded grade. Explicit Start and assessment retries are checked without creating another learner, assignment, or grade. The older end-to-end refund-denial test remains separate.

This is not a payment deployment, a change to pricing or entitlement rules, or production activation.
