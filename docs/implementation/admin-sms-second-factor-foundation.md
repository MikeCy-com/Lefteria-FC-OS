# Administrator SMS second-factor — held implementation foundation

Owner direction, 27 December 2026: use the existing Twilio SMS sender instead of authenticator-app codes. This is the first isolated backend slice of the audit finding. The deployed login and imported legacy two-factor restrictions are unchanged.

## Boundary

- First required roles: super_admin, manager, accountant. No role grants are widened.
- Independently verify the identity and staff phone before approval. An imported contact number, a password-only session, or a phone supplied by an anonymous caller is not sufficient. Changing a destination must revoke the old enrollment and create a new enrollment ID.
- Verify password first; the dedicated admin challenge uses an opaque random token, six ASCII digits, a domain-separated HMAC using the independent web-admin key, an approved destination, client binding, a five-minute deadline, five verification attempts, and a per-account 60-second issuance cooldown. No raw OTP or pre-auth/session token in database or logs.
- The existing Twilio adapter uses a bounded HTTPS request, no redirect, no provider logging. Provider acceptance alone never creates a session. Exact delivery, account state, role, credential snapshot and enrollment are rechecked before a successful code atomically creates a normal session and separate SMS assurance record.
- All new tables and functions remain without runtime grants. No DI registration, login route, cookie issuance, existing-session authorization changes or production SMS activation in this slice. In particular, accounts already marked legacy otp2fa_enabled remain fail-closed; do not flip that flag simply to permit login.
- Current 1/30/60/90-day session duration choices are preserved by the storage contract, subject to security review before rollout.

## Remaining integration and acceptance (HOLD)

1. Review legacy-flag checks, founding-admin protections, privileged SQL boundaries, managed role changes, password reset and all web-admin authentication callers. Preserve legacy account requirements or implement an explicitly approved migration; never weaken SQL authorization to enable SMS.
2. Build privileged, audited enrollment/revocation/recovery workflow with independently verified identity, no password-only enrollment/reset, no fallback on provider failure, and a safe founding-owner recovery plan. Do not copy imported phones into approvals automatically. Consider a stronger backup factor later; SMS is vulnerable to SIM swap and number reassignment.
3. Add explicit rollout configuration with startup/provider validation, dedicated least-privilege EXECUTE grants and negative grant tests. Add server-authoritative session assurance checks for mandatory roles (including pre-existing sessions, role promotion, phone/enrollment change and revocation). Include safe recovery and session revocation.
4. Implement password-then-SMS endpoints, same-origin guards, no auth cookie before successful SMS, Greek branded UI, accessibility, resend/cancel/rate-limit and error handling. Regenerate API contract, test role journeys and every affected protected workflow. Avoid SMS or code values in logs, URLs, telemetry and local storage.
5. Exact-head tests: provider fake and actual isolated PostgreSQL boundary, transactional races, rollback/reapply and negative privileges; then full HTTP and browser tests and controlled staging delivery only with separate authorization. No production deployment or real SMS from CI.

Recovery: the migration's Down refuses deletion of enrolled staff or authentication evidence; apply forward recovery and preserve audit evidence. Empty isolated databases can downgrade. No launch gate is closed by this foundation.
