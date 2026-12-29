# Staff SMS 2FA enrollment and recovery — operator runbook

Status: draft; not authorized for a deployed database or real staff records.

## Policy

All staff accounts remain OFF by default. Only a staff member's own password-and-SMS confirmation can change that preference. An approved phone alone does not activate SMS 2FA. Recovery replaces or revokes the phone, never disables an enabled factor. No recovery session or temporary password-only access is issued.

## Human approval (required before any database operation)

1. Identify the exact staff account, current role and owning organization(s) using the existing restricted directory and independent club records. Meet or use a previously verified contact channel to confirm identity. Do not rely on an email, claimed identity, password, imported phone or unverified caller alone.
2. Independently confirm control of the proposed new number, including international dialing format. Use a protected, approved verification procedure, not a request that the user forward an authentication code. A second authorized reviewer must separately confirm identity, account scope, evidence and destination.
3. Record an opaque case UUID and two distinct, single-use review UUIDs in the protected security case register. Record reviewer identities, scope, decision, time and evidence there; never store OTPs, passwords, phone screenshots, identity documents or real contact data in Git. These UUIDs are references to actual decisions, not generated substitutes for those decisions.
4. For a lost/stolen phone, revoke the existing enrollment after verified authorization. The account stays locked if SMS is ON. Approve a replacement only after new identity and phone-possession checks, with fresh case and review references. Inform the staff member through an independently verified channel and ask them to sign in again.
5. For founding owner/Super Admin recovery, apply the same independent verification and retain separate owner authorization. Do not weaken the existing founding-owner or legacy 2FA flags.

## Restricted implementation

The migration owner, directly connected to the dedicated database, can read `identity.operator_admin_sms_status(uuid)`. It returns only the account ID, role, eligibility, current preference, latest enrollment ID, phone approval status and legacy factor flag. It never returns a phone number or password.

The owner-only operation `identity.operator_change_admin_sms_enrollment(uuid,text,uuid,boolean,text,text,uuid,uuid,uuid,boolean)` takes the following ordered parameters via a protected parameterized database client:

1. Exact account UUID.
2. Expected current role.
3. Expected latest enrollment UUID, or SQL NULL for first approval.
4. Expected current enabled preference (boolean).
5. Action: approve, replace, revoke.
6. Independently verified international phone for approve/replace, or SQL NULL for revoke.
7. Approved case UUID.
8. Identity review UUID.
9. Independent review UUID.
10. Confirmed phone possession: true for approve/replace, false for revoke.

Use an explicit transaction and abort on stale state or any failure. Do not put real numbers in shell history, SQL logs, tickets or CI. Ensure the database/client logging configuration protects sensitive parameter values. No runtime role receives access to these functions or tables. The migration-owner connection is privileged and must remain separately protected; the procedure is not a substitute for controlling that credential.

First approval preserves OFF; replacement preserves the previous setting and changes the enrollment ID. Replacement/revocation atomically cancels outstanding challenges, revokes sessions, preserves the case history, and consumes each review reference exactly once. A duplicate active destination or stale expected state fails atomically. Revocation of an ON account does not restore password-only login. New login must verify SMS to the newly approved destination. Existing legacy 2FA accounts are ineligible for approval/replacement until a separate reviewed migration resolves them.

## Release evidence

Run the disposable operator SQL regression, negative runtime grant tests, full authentication HTTP checks and exact-head CI. Validate concurrent recovery/login, secure operational logging, human review records, and controlled staging before any real enrollment. No live SMS, deployment, actual phone approval, or legacy bypass is authorized by this source change.

## Empty database downgrade

Quiesce sign-in, session creation, preference changes, operator actions and background writers before recovery. Drain in-flight transactions and verify a restorable backup. Use the normal transactional EF downgrade at READ COMMITTED with bounded waits on the migration connection (for example, PostgreSQL options `-c lock_timeout=5s -c statement_timeout=30s`). Each Down takes exclusive table locks before the evidence query so that a writer committing during the wait is visible to the next statement. Keep locks, guard and DDL in the same transaction. On timeout or deadlock abort and roll back the entire transaction, inspect blockers and recheck migration history before retrying with writers stopped. On P0001 retain the evidence and use forward recovery. Never clear evidence to permit a downgrade.

For the race regression use a fresh, empty disposable identity fixture at each revision (operator and foundation separately). Run `dotnet run --project backend/tests/LefteriaFc.Identity.IntegrationTests -c Release -- --sms-down-fixture "$LEFTERIA_TEST_FIXTURE"`. The writer commits a fictional account and evidence. The test rolls back all downgrade DDL and leaves that evidence for inspection. Discard each fixture after verification. Exercise empty Down/Up and reapply and verify the restricted grants on another clean fixture.
