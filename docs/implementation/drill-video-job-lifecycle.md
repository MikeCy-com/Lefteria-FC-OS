# Private drill video job lifecycle

The isolated codec has no database credentials. A future trusted orchestrator
uses the dedicated worker role to claim one source, verify SHA-256, run the
offline codec and finish with the issued lease. A lease expires after five
minutes; an expired or incorrect token cannot publish. Three attempts maximum.
A successful or terminal job deletes its original source transactionally.
A stale drill version is discarded before claim or finish. Ready MP4 and JPEG
are private and inaccessible to both runtime roles. Admission is authorized
at enqueue time; logout alone does not cancel already accepted jobs.

The worker grant script is deliberately opt-in and not executed by deployment.
SQL CI exercises state transitions as owner and checks denied runtime grants.
The dedicated worker login still requires isolated provisioning verification.
Current quarantine caps count all retained job records, including completed
ones, until a reviewed retention and storage quota policy replaces them.
No consumer, upload endpoint, playback or live deployment is enabled.
