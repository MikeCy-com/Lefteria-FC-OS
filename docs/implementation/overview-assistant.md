# Overview assistant and pending work

## Scope and gate

#996 • The reviewed base was `a8aa13ab5d4d290e84e61100cb3368b900d5efde` on GitHub main and the dedicated `codex/admin-workflows` checkout with earlier local edits. No open PRs were returned. The three push workflows on the base were successful. The earlier redesign is preserved in `2cb08b36`. The user authorized a review branch and draft PR. No merge or deployment was requested for this change.

Engineering and Delivery each returned GO after reviewing the existing authorization and cancellation paths. Their agreement requires nonpersonal provider input, explicit human confirmation, a current session and exact assignment checks for every write, no new grants and no automatic notices. The scheduling specialist owned the two scheduling files and action tests. Delivery owned the provider, vocabulary and synthetic provider tests. The inbox specialist owned the pending tiles and their tests. The coordinator integrated the dashboard, current club information, API wiring, contracts, preview allowlist and browser evidence. A separate read-only review of the assistant led to tighter group suffix handling, coach week limits, verified draft readback and clearer partial-result recovery.

## Using the assistant

The date tile shows Cyprus time. The assistant understands Greek and English requests. Its short history and follow-up context live only in the current page and reset with the admin identity. The pending tiles link to current scoped reviews. The latest 50 messages per organization or sales per site still bound the counts. Public checkout remains unavailable.

| Example | What the staff member can do |
| --- | --- |
| Τι έχω σήμερα για Κ12; | Read current calendar entries for authorized groups. A follow-up about tomorrow can reuse the group. |
| Πότε είναι ο επόμενος αγώνας; | Look through the current and next month, excluding cancelled entries. |
| Δημιούργησε αγώνα | Choose an authorized group, opponent, playing field and kickoff. Review and save a private match draft. |
| Νέα προπόνηση αύριο στις 18:00 | Review and create an Academy training draft. Coaches can use assigned groups within the current seven-day window. |
| Cancel today's training for U12 | Managers and super admins can select eligible published Academy sessions, enter a reason and confirm exact targets. Imported sessions cannot be cancelled by this operation. |
| Μηνύματα Ακαδημίας | See the authorized pending count and open the scoped inbox. No sender or message text enters the model. |
| Πες μου για τον σύλλογο | Read the authorized club identity. Other supported questions cover group counts, news and new Academy enquiries. |

The assistant can also find destinations in the signed-in user's workspace directory. It cannot perform arbitrary database operations, publish a match, send notifications or replace a missing grant. Every write goes through the existing WebAdmin API. Multi-session cancellations use one operation per selected session. The assistant stops on an uncertain or rejected result and shows the confirmed count. Verify the affected group and date before retrying. Completed operations remain subject to the original workflow and audit trail.

## Optional language provider

Local recognition and authorized data reads work without credentials. A separate server-side OpenAI Responses classifier can help interpret indirect phrasing. To opt in on an approved deployment, set `AdminAssistant__Enabled`, `AdminAssistant__Model` and `AdminAssistant__ApiKey` in the API environment through the secret manager. The default is disabled. The Training Hub provider is independent. No live request or change to a deployed provider was made.

The authenticated POST at `/api/admin/assistant/intent` allows 24 canonical vocabulary terms and a language identifier. The browser does not submit free text, chat history, record IDs, actual club rows, credentials or message bodies to that route. The server validates the vocabulary and constrains model output to one intent. It uses no model tools, disables storage and limits traffic per actor and process. A reply is never authorization or an executable command. Use the updated preview edge route alongside the API. Disabling the optional classifier leaves local commands available.

## Verification and release

- The Release API and integration projects built with zero warnings and errors. The isolated `--admin-assistant-policy` checks passed with a fake provider. The export smoke check returned HTTP 200 on liveness and 503 with an unavailable database. OpenAPI and TypeScript were regenerated.
- The broad frontend run initially showed 2,247 passing cases, eight failures and one skipped test. Three failures required updating the SSR navigation fixtures and the header expectation. The affected suites passed in a 91-test rerun. The other failures came from Windows checkout line endings and Git Bash availability. A clean checkout of the relevant Git blobs passed all 59 cases in those three files. The full suite was not rerun as one green batch.
- The final frontend build passed. Svelte reported zero errors and the same 70 warnings as the preceding redesign. Local Chrome checked the eight staff dashboards with synthetic responses at desktop and mobile widths. The assistant checks exercised the dated panel, team response, match setup, pre-confirmation write guard, confirmation and coach denial. No real cancellation, public notification or provider request was performed.
- PostgreSQL-backed tests, Hostinger data checks and genuine external AI responses remain unverified. The calendar migration, runtime grants and edge changes described in [the overview notes](staff-overview-access.md) are still required for deployment. No credentials or generated browser artifacts belong in the PR.
