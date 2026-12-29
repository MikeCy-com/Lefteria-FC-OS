# Administrator SMS second-factor — optional staff preference

Owner direction, 27 December 2026: use the existing Twilio SMS sender. Staff (including technical staff/coaches) choose whether to enable it for their own web-admin account. It is **OFF by default for every role**. There is no mandatory role-wide rollout. This supersedes the earlier audit proposal to require it for particular roles.

## User experience

- Profile → Ασφάλεια & σύνδεση → Επαλήθευση δύο παραγόντων (SMS).
- The staff member sees the actual server preference, initially OFF even after a phone is approved.
- Enable/disable requires the current authenticated session, current password and SMS to the independently approved staff number. Only the matching one-time challenge may change that preference. All sessions are revoked when the change succeeds; sign in again.
- Admin and cashier POS send one password request to `POST /api/admin/auth/login` with `sms_capable: true`. This advertises client support only. After one password check an enrolled account receives 202 with a challenge token for `/api/admin/auth/sms/verify`. Omitted or false capability keeps the legacy 403 without sending SMS or creating a session. The standalone `/api/admin/auth/sms/login` remains available to dedicated clients. Never replay a password on a 403.
- OFF uses the existing username/password login. ON requires password followed by SMS, without an authenticated cookie before the OTP has been verified. Re-entry of the password starts a replacement challenge after the per-account cooldown. Twilio failure never bypasses ON.
- The Greek login and profile screens use existing branded components/styles. Pre-auth tokens are kept transiently, not in application stores or browser storage.

## Security and operations

- All recognized existing web-admin roles are eligible. No role grants are widened.
- Independently verify the identity and staff phone before approval. An imported contact number, a password-only session, or a phone supplied by an anonymous caller is not sufficient. Approval is separate from the user's opt-in. The initial approval process uses the dedicated owner-only, case-audited procedure documented in [the operator runbook](admin-sms-enrollment-recovery.md). It requires independently verified human evidence and never opts a staff member in.
- Changing a destination must revoke the old enrollment and create a new enrollment ID; revocation preserves an enabled preference and revokes sessions. An enabled account with a lost number stays locked until a separately reviewed recovery process verifies the owner. Never restore password-only login as an automatic recovery fallback.
- Six ASCII digits, opaque pre-auth token, admin-key domain-separated HMAC, bound client/purpose/current session, five-minute expiry, five attempts, per-account 60-second issuance cooldown. OTP delivery acceptance alone never creates a session. No raw OTP, pre-auth token or session token is persisted. Recheck account/password/role/enrollment and atomically consume challenge and create session evidence or change preference.
- A deferred PostgreSQL constraint checks that sessions created after opt-in have verified evidence. The existing password-only insert also excludes opted-in accounts; current-session reads enforce evidence. Existing legacy otp2fa_enabled restrictions remain unchanged. Do not clear the legacy flag to make an account work.
- Only bounded routines are granted to the separate web-admin role. No direct runtime SMS table access, no mobile role grants, no new provider credentials. New first-party auth and preference routes have exact preview and API inventory entries.
- Existing remember-duration choices are preserved, subject to security review. SMS is susceptible to SIM swap and number reassignment.

## Acceptance and release hold

Keep this PR draft, do not merge or deploy. Exact-head tests must cover default OFF, explicit enable, separate login and settings purposes, password-only refusal, old-session revocation, provider failure, expiry/attempts/replay, disable, role/credential changes and enrollment revocation. Test negative SQL privileges and real HTTP/browser flows with fake providers. Owner-only enrollment approval and lost-phone recovery now have transactional SQL, single-use independent review references and disposable regression checks. Actual use remains blocked pending independent review; do not auto-import phone approvals or activate production SMS. The migration Down refuses deletion of enrolled staff or authentication evidence; empty isolated databases can downgrade. No audit launch gate is closed until evidence and independent review exist.
