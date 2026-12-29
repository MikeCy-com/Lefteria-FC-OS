# Administrator session expiry and recovery

Administrator login grants 1, 30, 60 or 90 elapsed 24-hour days. PostgreSQL
calendar days can add or subtract an hour at a daylight saving transition.
Migration `20261227133000_WebAdminElapsedSessionExpiry` validates the same
positive, 2,160-hour maximum in every timezone. It leaves shorter legacy
sessions unchanged. No account, cookie, enrollment or grant is reissued.

## Operator preflight

Before an independently approved rollout, rehearse recovery on an isolated
copy. Check all sessions, including expired and revoked rows. Report counts
only. A nonzero result blocks the migration.

```sql
SELECT count(*) AS incompatible_sessions
FROM identity.admin_sessions
WHERE NOT isfinite(created_at) OR NOT isfinite(expires_at)
   OR (expires_at > created_at AND expires_at <= created_at + interval '2160 hours') IS NOT TRUE;
```

Quiesce session writers, including sign-in, verification, logout and cleanup.
Use bounded lock and statement waits. Run the migrations in order with EF
transactions enabled. The migration takes an exclusive table lock before
rechecking the rows and fully validating the replacement constraint. Keep
writers quiesced until the matching application version is ready.

On timeout, deadlock or `P0001 admin_session_elapsed_expiry_conflict`, abort
the transaction. Check migration history and preserve every row. Revocation
and natural expiry alone do not remove an incompatible duration. Escalate
for an independently reviewed forward recovery plan. Do not truncate,
shorten, delete or reissue sessions to get through the migration.

Downgrade restores the old calendar-day constraint only on an empty table.
`P0001 admin_session_elapsed_expiry_requires_empty_table` means stop and
recover forward. Compare the validated constraint, effective privileges,
migration history, session durations and revocations on an isolated restore
before resuming any separately approved rollout.
