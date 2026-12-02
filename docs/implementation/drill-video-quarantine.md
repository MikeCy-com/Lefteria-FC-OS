# Private drill video quarantine (database foundation)

A super-admin with a fresh academy session can enqueue one exact current
draft or approved drill version through a restricted database function.
The function records size, SHA-256, actor, immutable drill version and audit
evidence in the same transaction as the private raw source. Neither mobile
nor admin runtime has direct table or column access. Raw bytes are untrusted;
MIME and envelope checks are not a processing verdict.

This first slice intentionally uses bounded PostgreSQL quarantine storage:
maximum 50 MiB per source, 3 jobs per drill and 20 jobs globally. Admission
is serialized and fail-closed. No HTTP upload route, job consumer, read
endpoint, playback URL, retention policy or production deployment is enabled.
A follow-up must implement dedicated worker lease/fencing authority,
source cleanup, durable outcomes and safe publication of transcoded outputs;
only then may upload be enabled. The rollback refuses to destroy queued data.
