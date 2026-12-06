# Training Hub AI cohort release: protected admin HTTP acceptance

This test covers the actual Academy Super Admin approval endpoint in the disposable web-admin and PostgreSQL fixture. It complements default-off, wrong-role and request-origin denials, and existing scheduler, retention and draft-only SQL checks. The configured fixture cannot approve without the existing safeguarding and delivery evidence.

With fixture-only evidence and a recorded attestation, a tracked Academy Super Admin can enable and read the private revisioned control. A stale revision or reused approval reference cannot change it. An explicit emergency stop remains available through the normal default-off test host after safeguarding evidence has been withdrawn. Responses are private and non-cacheable and expose only status, revision and enabled state, not account or approval details.

The isolated test records and removes its owned approval events and restores immutable trigger enforcement. It does not run a scheduler, request or publish content, send notifications, use an external provider, change real settings, or deploy.
