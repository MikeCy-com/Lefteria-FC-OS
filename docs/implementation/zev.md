# ZÆVROX — central intelligence

Owner-approved direction: one private central intelligence workspace for ΛΕΥΤΕΡΙΑ FC OS, PlayerX and FootVers, hosted alongside the existing platform. Preserve each product's separate identity, APIs, data authority and manager permissions.

## Using Zev across the admin

Zaevrox is the home screen for an authorized super admin with both club grants. The small brain in the other admin headers opens the same conversation. It shows activity during a request, review or spoken response. In-app navigation can finish a pending read without sending it twice. Opening the small panel can resume local wake recognition after device enrollment on Zaevrox. Closing the panel, leaving the page or hiding the tab stops capture. Login, the separate terminal and redirect pages have no assistant. A full reload or session change clears in-memory conversation state. The installed research worker has its own lifecycle and can continue while all browsers are closed.

- Ask “Can you find me Carlos?” to search the two active rosters in parallel. Specify the academy or first team to narrow the search. Names stay in private request bodies and authorized result links. The spoken reply gives a count. Results never train the research worker.
- Ask “Have you checked your code?” to see the installed self-check, recent worker results and available tested proposals. A server access question checks available VPS services. There is no general shell or VPN control.
- Ask “Monitor all 3 projects” to check API readiness, the academy PlayerX agent board and club FootVers settings together. A verified response covers only that operation. Scheduled schema checks, static workflow links and real user performance are separate signals.
- Ask “Write a website article about passing” or “Γράψε ένα άρθρο για πάσες”. Review the public search text before sending. The automatic cycle also prepares short articles on fixed public topics. For either path, review the cited draft, select the first team or academy and save to its private news workspace. Only the headline and paragraph are copied. The editor keeps control over publication.

The [worker guide](../../ops/zev/local-agent/README.md) covers the map, research rotation, storage, self-tests and recovery. The [training guide](../../ops/zev/training/README.md) describes the separate local model candidate. Install the compatible API and client before the reader. Roll back the reader first. Never substitute a CI rehearsal for the release controller's host-specific evidence.

## Increment 1: a connected control center

Route: `/admin/zev`. The current session must be a super admin with wildcard authority and both organization grants. The link appears on the main dashboard and in workspace search. Existing API policies remain authoritative, including record-level checks and revocation. The shared assistant retains its existing read and scheduling/confirmation flows. The page never invokes arbitrary commands, sends a new category of data to an AI service, or stores its conversation in browser storage.

Checks are bounded, on demand, use the generated client and report exactly what answered:

- Club OS: the existing authenticated readiness endpoint, not a VPS-wide availability claim.
- PlayerX: the Academy agent board, with existing structural validation and aggregate counts.
- FootVers: the club feature-control read, with a validated aggregate count (not proof of native app availability or commercial delivery).

There is no new database migration, background worker, new API contract, external provider, deployment, or automatic GitHub write in this increment. Existing assistant conversation history is ephemeral. The first release needs independent review and exact-head CI. Sidebar work is deferred to avoid overlapping the active AdminFrame change in #1075.

## Increment 2: durable first monitor

Migration `20261231131500_ZevMonitorFoundation` adds a private PostgreSQL schema with persistent request IDs, a bounded queue (32 outstanding), completed/cancelled/expired history (25,000 total), a revisioned pause/cadence and control history. The fixed first action observes the presence of the reviewed schema objects for all three products. It is not end-to-end availability, provider status or VPS uptime.

The `ZevMonitorWorker` is a logically separate, disabled-by-default .NET hosted service in the existing API process for this increment; no new dependencies or public ports. It wakes at most once per minute, uses independently configured restricted database credentials and invokes only `zev.monitor_tick()`. The database starts paused even if the worker is enabled. Scheduling, enqueue, cancellation and atomic execution take the same row lock; one tick handles at most one job. There are no external side effects or leases in this fixed SQL transaction: a crash rolls the entire transaction back. A future adapter that calls an external service will require durable leases and idempotent execution before activation.

## Increment 3: audited administrator commands

Migration `20261231133000_ZevMonitorAdmin` adds a bounded 50-job snapshot (all pending jobs first), audited operator changes and a live database session guard requiring both organization grants and the super-admin role. A successful database tick records a timestamp and outcome even when paused or idle; it does not prove process or service uptime. The first monitor also now checks the actual FootVers storage schema after its operational-storage migration.

The staff API under `/api/admin/zev/monitor` has four named operations: read, revision-checked settings, idempotent enqueue and cancellation. The existing authenticated staff policy, exact scope and database grant checks apply to every operation. Turning on scheduling also requires explicit host opt-in. The default remains off; the operator can still pause or cancel queued work when the host is disabled. Ordinary staff, PlayerX and FootVers managers, mobile runtime and the monitor worker cannot exercise these commands.

The standard web-admin grant entry point installs only the four reviewed functions, with no direct ZEV table grants and no worker authority. The API returns no credentials, arbitrary commands, personal data or SQL. Only actual changes are audited; retries do not duplicate jobs or audit events. The OpenAPI and TypeScript contracts were regenerated by the existing contract CI job and committed with the Control Center client. The panel validates snapshots, distinguishes host configuration from a recorded tick, reads all pending jobs plus recent history, saves revisioned settings, allows pause and cancellation, and retains the same request ID on an ambiguous enqueue retry. It never labels a schema observation as full service uptime. No production migration, grant or activation has occurred.

### Disposable rollout and recovery

1. Apply the migration on a disposable database first. Provision a separate NOINHERIT LOGIN with no memberships, CREATE/TEMP or existing product privileges; then run `psql -v zev_worker_role=<restricted_role> -f ops/postgres/zev-monitor-grants.sql` as the migration owner. Never reuse API, admin or migration credentials. The grants and worker each verify effective privileges.
2. Keep `Zev__MonitorEnabled` unset or false and the DB paused until independent exact-head CI, grant review and resource checks. Set `Zev__MonitorConnection` privately only for an approved environment. Do not copy credentials into files, logs or fixtures.
3. For disposable tests only, the migration owner may call `SELECT zev.enqueue_monitor(gen_random_uuid());`, `SELECT zev.configure_monitor(true,15,0);` and `SELECT zev.monitor_tick();`. Check the fixed three boolean observations, queue deduplication and cadence in `zev.monitor_jobs`. The current revision is read from `zev.monitor_control`; pass it explicitly to `configure_monitor(false,15,<revision>)` to pause. Repeated request IDs return the same job; pending manual requests expire after 24 hours or can be cancelled. Pause prevents queued and scheduled work; an already locked atomic transaction may complete first. No backlog of missed schedule slots is replayed.
4. Rollback: stop the worker and pause the database. The migration refuses downgrade once control or job history exists; recover forward and review archival before capacity is exhausted. No automatic history deletion or arbitrary commands. No production migration, grants or service activation have been performed by this PR.

The disposable identity fixture checks default pause, request retries, cancellation, expiry, scheduling, persisted observations, control events and denial for the existing mobile role. No providers or production data are used.

## Increment 4: ZEV Brain and curated memory

Migration `20261231140000_ZevBrainFoundation` adds private reviewed/draft/archived knowledge (500 notes, up to 1,200 characters each), revision audit metadata, 5,000 persistent non-executing plans and links to up to three relevant, reviewed, unexpired knowledge revisions. Search is bounded (50 notes, 20 recent plans). Edited, archived or expired sources are marked stale; plan references do not retain copied private content. Archive is not deletion. Do not enter credentials, youth data, financial or personal records. Source URLs are public HTTPS references only and are never fetched in this increment.

The three new staff endpoints read the brain, save a knowledge revision, and create a typed plan. They recheck the same live super-admin and two-organization grants; SQL functions expose no direct table authority. A fixed versioned catalogue derives all steps, links and approval boundaries. The model cannot select an arbitrary tool, run a plan, change permissions, or publish/modify business records. Some steps link to existing authorized workflows; engineering and research execution adapters are not connected.

Local planning is free of provider calls. If the owner explicitly requests assisted planning for eligible tasks, the opt-in model adapter may select only focused/thorough. The server chooses economy by default and the advanced tier only for an explicitly quality-prioritized engineering or football research plan. Configure `Zev__Brain__Enabled`, `Zev__Brain__ApiKey`, `Zev__Brain__EconomyModel` and optionally `Zev__Brain__AdvancedModel` privately in an approved environment. The default is disabled; no service is purchased or activated. The adapter sends only fixed public goal/priority codes, never notes, names, records, IDs or arbitrary prompts, and has no tools. The database atomically reserves at most 20 calls per UTC day (8 per actor) before dispatch, including failures; one request ID can claim only once. A crash or uncertain provider outcome leaves a valid local plan, with no paid retry. Two in-flight calls per process, bounded response and timeout; invalid or unavailable output preserves the local approach. Actual billing depends on configured model and provider; this is a call cap, not a euro budget. No model retraining or autonomous internet learning is enabled. The generated-contract Control Center panel has a persistent plan history, filtered knowledge library, revision editing and explicit local/assisted choice. Frontend validation rejects unknown action codes, external links or missing mandatory review steps. Integration checks use a synthetic provider and a disposable transaction to verify scope, stale references, revisions, deduplication and both model reservation limits. No live provider is called by tests.

## Increment 5: first business execution adapters

The typed action catalogue executes three bounded, current-session operations for the owner with both organization grants: `academy_fee_report`, `footvers_safety_report` and `playerx_draft`. The two reports reuse the authoritative accounting overview and FootVers safety inbox and retain only monthly financial aggregates or case counts. Financial review amounts are separate from open amounts; general charges are separate from Academy training fees; the result is not a statutory statement or a list of debtors. No learner, guardian or case identities, contacts, posts or provider records are stored in the receipt. Each report is a timestamped historical observation, not a live balance.

PlayerX draft enqueue requires an explicit confirmation, an already enabled existing agent and its exact revision. The existing education queue and publication-review rules remain authoritative. It records acceptance only, not completion, lesson publication, or provider activation. No arbitrary action strings, model calls, raw instructions, external recipients or new business writes are accepted. An optional plan link must match the action's goal; the receipt does not mark the entire plan complete.

The database locks admission and atomically persists the underlying transaction and one receipt per request ID. Retrying identical input by the same actor returns the original receipt, not a new job or newer report. Reusing the ID for other parameters or another actor conflicts. API result validation occurs before transaction commit. The actor-scoped history exposes 30 recent receipts and is bounded by 10,000 global records; no automatic deletion. Only the two reviewed admin SQL functions are granted to the existing web-admin database role. Mobile, dedicated managers and worker credentials cannot execute them. The migration is guarded against dropping retained execution history.

The two new WebAdmin HTTP operations are `GET /api/admin/zev/actions` and `POST /api/admin/zev/actions`. The generated contracts were reproduced from the real contract CI output and verified, with exact preview ingress. The Control Center has an action panel connected from supported saved plans, explicit PlayerX confirmation, canonical receipt validation and idempotent retry recovery. It reads the current PlayerX agent revision through the existing API. The new disposable transaction tests compare the financial and safety totals with their authoritative functions and verify one pending educational draft, duplicate requests, plan mismatch and actor scope. No provider, deployment, production migration or unattended business execution is enabled.

## Increment 6: live Academy fee review and scheduling tools

A read-only `GET /api/admin/zev/actions/debtors?month=YYYY-MM&offset=0` report lists Academy players with actual issued or review-required training fees for the selected month. It uses the canonical fee ledger and live super-admin/two-grant authority. Paid and cancelled records are excluded; open and review-required amounts are separate. Names, invoice IDs and due dates are returned only to the authorized interactive user, never stored in ZEV knowledge, action history, AI provider prompts or a new ledger. The report is paginated at 100 rows, includes whole-month totals and observation time, and rejects invalid scope or missing player relations rather than silently dropping a record. Pages are live observations, not a frozen export. No new billing or collection operation is created.

The scheduling workspace reuses the existing reviewed assistant scheduler to create private match and training drafts or explicitly cancel selected published training sessions. It rechecks current session, group, catalog, conflicts and versions. Draft publication and notifications remain separate operations. Existing canonical business records are the source of truth; these scheduling workflows do not create a second ZEV action receipt. Unknown network outcomes require calendar verification, not blind retries. Saved match plans open the same scheduler. No unattended scheduling or autonomous message delivery is enabled. The generated API contracts are verified from CI output, and exact preview ingress allows the report GET only. The new panel hides the report on tab visibility loss, month change, failure or access revocation, with no browser persistence. Disposable fixture tests exercise 103 synthetic fees, separate open/review counts, paid and cancelled exclusion, pagination and access denial.

## Increment 7: natural-language tool routing

The existing staff assistant gains a ZEV-only extension, available only with the full Super Admin and both organization grants. It keeps existing inbox, calendar and navigation replies and the reviewed scheduling component. A bounded Greek/English local parser recognizes the monthly Academy aggregate and private debtor tools, FootVers safety totals, PlayerX educational draft intake, and match/training/cancellation reviews. It resolves explicit and relative months and unambiguous weekdays using Cyprus time. Missing or competing values require user selection; cross-product, negated or unsupported writes do not reach the tools.

Recognized financial and safety reports use the actual typed action endpoint and validated receipts. A clear request with its month can execute the aggregate report directly; missing months use the inline month selector. Private named fee details use the existing private report panel, with no names in the assistant answer or model prompt and the same visibility cleanup. PlayerX reads the existing agent board, checks current eligible revision and requested age, requires explicit confirmation, and never substitutes an unavailable topic automatically. Scheduling uses the existing reviewed form and draft/cancellation boundaries. The chat is ephemeral; it does not persist credentials or personal data, and no new provider call or HTTP contract is introduced. Receipts and underlying business records remain authoritative. Ambiguous writes reuse the same request ID; no claim of completion after an uncertain response. This is a bounded local command router, not a general autonomous agent or a voice service.

## Increment 8: verified conversational context and bounded composition

The ZEV-only conversation retains only the month and view type of its last verified Academy report, not player names, financial rows, IDs, provider data or a write approval. Explicit follow-ups such as "and the previous month", "show names", or "and totals" reuse this short-lived context. Relative previous/next month references in a follow-up are anchored to the previously verified month; explicit current-month references still use Cyprus time. The context is cleared by unrelated requests, session denial and chat reset. Unresolved references ask for a new month. A private debtor result only establishes context after a valid response; its names stay inside the visibility-cleared panel.

Two distinct, individually resolved aggregate reports can be composed in one Greek/English instruction, for example a monthly Academy summary followed by FootVers safety totals. An inline review requires the operator to start the two reports. Each is a separate typed action and durable receipt; they run sequentially, stop after the first uncertain or denied result, and retry only the same unconfirmed request ID. Already verified receipts are not dispatched again. Partial completion is shown explicitly. A combined result establishes finance context only if it includes one monthly finance report. Named reports, draft creation, scheduling and other changes cannot be batched. There are no additional external model calls, new APIs or durable chat storage.

## Zaevrox home and wake word

For accounts with ZEV access, the default `/admin` landing page opens Zaevrox. The left menu opens Overview separately at `/admin?view=overview`. Existing calendar, action and metrics bookmarks still open the dashboard. The gear opens `/admin/zev` for management. Other accounts retain their existing landing page. Keeping the microphone on `/admin` preserves the Android bridge restriction.

The blue brain stays fixed on the black and gold page. Voice waves indicate listening and speaking. Travelling lights indicate a submitted web search, and square pulses indicate task activity. A connection check or an editable search draft does not display a web search. The status text and conversation remain available with reduced motion. The sliders beside the status open voice preferences.

Zaevrox supports one-session listening and an explicit automatic option for the signed-in account on this device. When enabling automatic listening, say “Zev” once in a quiet room. The device saves a derived acoustic pattern under `zev.wake.v1.<userId>` and immediately greets the user after enrollment. The enrollment audio and subsequent waiting audio stay on the device. Only the pattern and language preference are retained in browser storage. A matching sound can trigger a false wake, so the pattern cannot authenticate the speaker or approve an action.

Say “Zev” alone and wait for the English greeting using the signed-in first name when available. Finish one request within 20 seconds after playback. The authenticated club server processes that request and produces the spoken reply. Each new spoken request requires another wake word. Review still requires the screen. To stop and delete the pattern, uncheck automatic listening, use the Stop button, or say “Zev” and then “stop” or “σταμάτα” after the greeting.

Automatic listening resumes only with an existing valid pattern, saved language, current access and microphone permission. If the pattern is missing or invalid, disable automatic listening and enable it again to enroll. It never switches to server wake detection on failure. Hiding or leaving Zaevrox, session expiry and loss of permission stop the microphone and cancel pending audio.

With automatic listening off, “Μόνο για αυτή τη συνεδρία” in voice settings uses the private server to transcribe short clips, including possible nearby speech before activation. It accepts a standalone “Zev” or “Ζεβ” transcript. The separate device speech option performs transcription locally and requires local recognition and a local English greeting voice in addition to the selected language. Recognition errors can cause missed or false wakes in all modes.

## Increment 9: opt-in, local-only voice turns

The ZEV-only assistant can start a five-minute hands-free voice session after an explicit user gesture. The browser adapter requires HTTPS/secure context, an implementation of SpeechRecognition with the real processLocally property and its availability/install methods, an installed on-device language pack and a matching localService speech-synthesis voice. Greek (el-GR) and English (en-US) are selectable. Missing packs can be explicitly installed using the browser; unsupported languages/devices remain text-only. No cloud recognition or remote synthesis fallback, new provider credential, audio upload, recording or background listening.

A session accepts one bounded final utterance, waits for the recognizer end event before dispatch to the same existing text assistant, and pauses recognition while processing, speaking or awaiting review. Speech resumes automatically after a response and unblocked turn. The spoken reply is a short status by default; the operator can opt in to reading the answer aloud on the device, with a privacy warning. The UI never reads the private named-debtor table aloud. No voice-only approval, arbitrary tool dispatch, or relaxed API permissions. Stop command/button, visibility loss, page exit, denial, clear and component destruction terminate the session; generation guards ignore stale callbacks. Failure to confirm microphone shutdown or synthesis terminates the voice session. Existing API calls and optional sanitized intent classification remain unchanged. Voice compatibility and local language availability depend on the browser and OS; this is turn-taking on the client, not a fully duplex server speech-to-speech or native mobile voice service. Unit tests use fake recognition and synthesis drivers only, without accessing a microphone or external provider. 

## Increment 10: public bibliographic research

The first research adapter uses the documented Europe PMC REST search API (https://europepmc.org/RestfulWebService), fixed public topic queries restricted to PubMed-indexed records, and resultType=lite. No user text, private knowledge, IDs, cookies, model prompt or arbitrary URL leaves the platform. This is source discovery, not full-text study analysis, proof of peer review, medical advice or independent verification of findings. No LLM is required. `Zev__Research__Enabled` is disabled by default; enable only in an approved environment with outbound access to the fixed Europe PMC endpoint. No new dependency or paid API credentials. Bounded response, no redirect, ten-second timeout, at most two in-flight requests per process. SQL reserves before dispatch, limits 12 searches per UTC day globally and 4 per actor, includes failures and abandoned reservations, and retains at most 2,000 search records. An identical request ID never triggers a second provider call. Actor-specific history shows 20 recent searches with up to five normalized metadata candidates (PMID, title, journal and publication year). A failed or abandoned search is distinct from a successful empty result.

An explicit import from the actor's completed search creates a draft football knowledge record using the exact stored citation and a canonical Europe PMC URL. One PMID is imported at most once across ZEV; importing it again returns the original knowledge ID and never overwrites an edited note. The library stores a bibliographic candidate and a review warning, not generated study claims or a full article. Imported drafts are excluded from reviewed-plan retrieval until the existing owner review workflow approves them. Research metadata is untrusted text, never an instruction or authorization. The private schema, current two-grant owner guard, narrow SQL grants, bounded history and rollback protections apply. The Control Center research panel displays source metadata, timestamps, distinct failed/reserved states and source links computed from validated PMIDs; imports refresh the existing library when it is safe to do so. Tests use synthetic provider replies and disposable database transactions to check scope, reservation caps, idempotency, exact source import, draft-only storage and denial. No scheduled research worker or model retraining is enabled. No deployment or live outbound activation has occurred.

## Increment 11: explicitly delegated periodic research

The research scheduler is disabled in both host configuration and database by default. An authenticated full-scope Super Admin can enable one fixed topic at a cadence of 24, 48, 72 or 168 hours; the first search is due after the interval. The worker uses the existing bounded Europe PMC adapter, a separate restricted database LOGIN, and only the claim/finish functions granted by `ops/postgres/zev-research-worker-grants.sql`. Configure `Zev__Research__Enabled=true`, `Zev__Research__WorkerEnabled=true`, and the dedicated `Zev__Research__WorkerConnection` privately after grant verification. Do not reuse the app, administrator, migration-owner or monitor credential.

The database revalidates the delegating administrator's active role, password presence and both organization grants for claim and finish, without persisting any session digest or token. It serializes admission with manual research, shares the existing 4/actor and 12/global UTC daily limits and total history cap, and leases one search for two minutes. No duplicate dispatch, replay of expired reservations or catch-up burst; a crash leaves a terminal failed search after expiry. Pause or configuration changes invalidate the active lease. Loss of account/grant authority pauses the schedule; an authorized operator must re-enable it explicitly. An already dispatched public request cannot be recalled, but its result is not accepted after pause/revocation. Every accepted configuration change is revisioned and audited. Sources remain bibliographic candidates in research history and require the existing explicit draft import and review before inclusion in reviewed knowledge. The Research Engine now includes a settings panel for topic, cadence, explicit delegation, pause, last search and next due time. It uses the two authenticated schedule API operations and distinguishes host configuration from verified completion. Disposable fixture checks exercise pause, stale revision, one-time leases, manual-session denial, expiry, revocation and shared budget; browser validation rejects malformed snapshots. No full article analysis, autonomous publication, repository writes, model retraining or production activation.

## Increment 12: read-only GitHub engineering inspection

The first Engineering Engine adapter is a bounded repository metadata observation, not a coding agent. It is disabled by default; host configuration requires `Zev__Engineering__Enabled=true` and an explicitly provisioned fine-grained personal access token in `Zev__Engineering__Token` with read-only Contents, Pull requests and Checks access limited to MikeCy-com/Lefteria-FC-OS. Token syntax is checked but does not prove its granted scopes: provision and verify the actual token permissions before activation. Never reuse a broader token. The code only performs HTTPS GET requests to the fixed repository on api.github.com, disables redirects, cookies, proxy and request loggers, and never follows upstream URLs. No token, PR body, source file, workflow log, private application data or provider prompt is stored or emitted. Titles are untrusted inert text.

Each inspection reserves a unique request ID before outbound calls, records the main ref SHA, up to five oldest open PRs targeting main, and observes up to twenty latest check runs per exact PR head SHA. Duplicate SHAs share the same check lookup in a request. Missing or unverified checks remain null rather than zero. Counts are categorized as success, failure, pending and other (including cancelled/skipped/neutral). More than twenty checks means a partial observation. A zero check count, all observed successes, or a draft status is never merge authorization; branch protection, required reviews, external statuses, current base/head and all checks still require independent release validation. Up to seven fixed GET requests per inspection, eighteen-second total deadline, at most one concurrent provider call per process, 1 MiB per response, four reservations per actor and twelve globally per UTC day. History cap 1,000, recent 20 per actor. Replaying a reservation does not send another request. A failed or abandoned inspection is not a successful empty repository.

The existing full-scope WebAdmin and live two-organization SQL authorization protect reserve, finish and read operations. Records have a narrow, bounded schema and no direct table grants. Only an authorized administrator can initiate inspection. The Engineering panel shows the verified main SHA, oldest PRs, per-head observations, history, fixed GitHub links and request recovery; the existing engineering plan links to this panel. Synthetic provider and disposable database tests cover fixed destinations, exact SHA, partial/unknown observations, duplicate receipts, current role checks and daily limits. No clone, diff evaluation, autonomous edits, PR creation, workflow reruns, merge, deployment, scheduled engineering worker or production activation occurs in this increment.

## Increment 13: check-level diagnostic evidence

Engineering triage derives a next step from validated counts without asserting release readiness. The provider also retains up to five failed check IDs, normalized optional names and failure conclusions for each exact observed head SHA. After collecting all count observations, it makes at most two additional fixed annotation GETs per inspection, with two seconds each within the existing overall deadline. Each response contributes at most five unique relative repository locations (path, start/end line and annotation level). Absolute paths, traversal, unsafe characters, invalid ranges, and unexpected fields are not accepted into the stored diagnostic shape. Raw annotation messages, source files, workflow logs, arbitrary URLs and credentials are not retained, executed or sent to a model. Missing detail on an older receipt or failed annotation retrieval is distinguishable from a successful bounded response with no valid locations. The same authorization, idempotency, history and daily limits apply; nine outbound GETs at most. Links in the owner panel are constructed from the fixed repository, observed SHA and validated relative location, never upstream URLs. The new data shapes are validated in the provider, database and browser. Synthetic fixtures cover invalid paths, unavailable annotations and evidence integrity. This draft migration has not been rolled out to production. No automated patch, code execution or merge authority is introduced.

## Increment 14: bounded, ephemeral source inspection

A separate disabled-by-default host flag `Zev__Engineering__SourceEnabled=true` permits explicit owner-triggered code previews; the existing read-only GitHub token is still required. A command identifies only an inspection ID, PR number, failed check ID and recorded annotation index. The server resolves these against the caller's current authorized SQL history (the twenty most recent receipts), not user-supplied paths or refs; it rechecks the live session and grants after outbound work. The provider reads the parent directory and regular-file metadata at the exact recorded commit, rejects non-file entries, checks path, blob identifier, encoding and byte size, then returns at most 31 source lines of at most 500 characters each around the observed line. Only allowlisted application/test source roots and text extensions are eligible, with conservative exclusions for hidden or sensitive-named files. No symlink, config file, arbitrary path, mutable ref, external destination, model call, execution or repository write is allowed. Code is untrusted text and may itself contain sensitive information; the feature is not a comprehensive secret scanner.

The preview is limited to 128 KiB per file, two fixed GitHub GETs, eight seconds total, one concurrent engineering provider operation, and a per-process budget of 24 source attempts per UTC day with a three-second cooldown. Unlike durable inspection reservations, this lightweight preview budget resets on restart. The result is not persisted in PostgreSQL, prompts or logs. The owner UI validates the returned commit, path and bounds; it clears the preview on close, refresh, visibility loss, page exit and authorization denial. An unavailable preview is never a successful diagnosis. API contracts, exact ingress and provider/frontend tests cover the new operation, scope, invalid paths, symlink rejection, blob mismatch, and bounds. Root-cause reasoning, CI log retrieval, automated patch generation and sandbox execution remain separate future capabilities.

## Increment 15: structured GitHub Actions diagnostics

A separate disabled-by-default host flag `Zev__Engineering__DiagnosticsEnabled=true` permits explicit owner-triggered CI diagnosis. In addition to existing read-only repository permissions, the fine-grained GitHub token must have Actions read and Checks read. The request names only an authorized inspection, PR and recorded failed check ID. The server verifies the check ID, exact head SHA, completed failure conclusion and GitHub Actions app; extracts only numeric run/job identifiers from a fixed-repository GitHub URL; then checks the actual job ID, run ID, head SHA, check-run URL, status and conclusion. No upstream URL is followed. Non-Actions checks or inconsistent metadata return unavailable. Up to ten ordered failed step names and numbers are returned, not full job logs. Optional bounded annotation inspection extracts at most ten distinct recognized C#, TypeScript, MSBuild, .NET SDK or NuGet diagnostic codes; arbitrary message contents are never returned or persisted. The UI shows evidence-bound troubleshooting hints and an exact job link to full logs on GitHub, without claiming verified root cause. Missing annotation data is distinct from an empty recognized-code list.

Diagnosis shares the ephemeral source-read budget and concurrency gate: 24 preview attempts per process per UTC day and three-second cooldown, at most three fixed GETs and eight seconds total, optional annotation timeout two seconds. The API revalidates the current owner session and scope after outbound work. The UI clears the preview on close, refresh, visibility loss, exit and access denial. No raw log download, model execution, AI root-cause inference, patch, repository write or deployment is introduced. Provider, frontend and exact ingress tests cover binding, foreign URLs, unavailable annotations, fixed diagnostic codes and limits.

## Increment 16: evidence-based repair playbooks and optional AI prioritization

The engineering panel has local repair playbooks for 21 curated C#, TypeScript, MSBuild, .NET SDK and NuGet diagnostic codes. Each describes a possible cause, what to inspect, a bounded correction approach and verification. Unknown recognized-format codes retain a generic investigation plan; no code or error alone establishes root cause. The UI can request diagnosis with optional AI review; the existing default diagnosis performs no model call. Enable `Zev__Engineering__AiReviewEnabled=true` only with diagnostics enabled and the existing configured economy Brain model. The same authenticated diagnosis operation first obtains current verified GitHub evidence. A review dispatch is possible only for two or more distinct curated codes and a bounded failed-step count. It sends only those public code identifiers, a failure conclusion and step count; no source, logs, annotation prose, repository/path/commit identifiers, job names, user input, credentials or tools are sent. The model may return one of the observed curated codes or none via a strict schema. Output is revalidated against evidence and authorization. The UI distinguishes local, AI-prioritized, inconclusive and unavailable results and never describes a selected code as a confirmed root cause.

The economy adapter has a seven-second timeout, 128 maximum output tokens, six reserved attempts per UTC day per process, one in-flight request, and reuse of identical sanitized evidence within the process/day (including failures). This budget is not durable across restarts or replicas and is separate from the existing Brain plan quota. Full root-cause analysis with source and log context, patch generation and sandbox execution are not yet provided. No new endpoint, DB migration, tool or repository-write permission is introduced. Provider and browser tests cover opt-in, evidence allowlist, output validation, duplicate requests, failure and budget. Model review remains off until explicitly configured.

## Increment 17: explicitly consented AI repair drafts

The disabled-by-default `Zev__Engineering__RepairEnabled=true` setting requires a configured repair model, enabled read-only source preview and the existing explicit Actions diagnostics capability. A separate exact authenticated POST accepts only an inspection ID, PR number, failed check ID, recorded annotation index and affirmative consent. The server resolves the caller's authorized history, verifies the exact completed failing GitHub Actions check and matching file/range/failure annotation, and accepts only known C# or TypeScript codes relevant to that file. It reads the source at the recorded immutable commit using the same regular-file metadata and byte limits. The selected range is at most five lines in one file. This is a conservative application/test source allowlist, excluding sensitive-named, authorization, security, payment, migration, generated, schema and ZEV files. The heuristic text filter rejects common credential forms and control characters but is not comprehensive secret detection.

The UI explicitly explains that up to 31 lines of private source (at most 8,000 characters), recognized codes, language and relative edit indices will be sent to the selected model, local llama.cpp or legacy OpenAI. The user must check consent and submit. The server rejects missing or false consent. Paths, repository identifiers, full files, raw logs, annotation prose, credentials and execution tools are not included in the prompt. Source is untrusted data. The structured response may replace only the selected lines with at most ten bounded lines or return inconclusive. The server supplies the original lines from verified evidence and validates the response, target and live authorization again. The UI shows original and proposed text separately and labels it untested. No change is applied. No source or draft is persisted by this application. The preview clears on close, refresh, visibility loss, exit and denial. On the legacy OpenAI path, store=false does not promise zero retention.

The private preview configuration pins `Zev__Engineering__RepairProvider=local` and uses an independent `Zev__Engineering__RepairBridgeToken` with the internal `zev-code` service. Local repairs never fall back to another provider. The board and cycle list disclose `repair_provider` when available. Repair, dispatch and follow-up bind the operator's consent through `X-ZEV-Repair-Provider`. Missing provider headers are accepted only for legacy OpenAI requests. A direct local draft and its fresh review share a 100-second deadline. Queued local repairs and follow-ups get at most 80 seconds, reduced by time already used on their 90-second reservation. This leaves ten seconds for final checks and completion. Review can reject a draft but cannot approve a build, merge or deployment. See [local setup and constraints](../../ops/zev/local-agent/README.md#local-repairs-for-the-os-engineering-queue).

GitHub evidence retrieval uses the shared preview budget, at most four fixed GETs and ten seconds. The model uses a separate per-process four-attempt UTC daily limit and one in-flight request. Legacy OpenAI requests retain their twelve-second timeout and 1,500 maximum output tokens. A digest reserves identical payloads once per process/day, including failed attempts. No durable quota across replicas/restarts and no patch, branch, sandbox, autonomous execution, merge or deployment authority is introduced. Human review and isolated testing are required even when shape checks pass. Integration, frontend and exact ingress tests cover evidence binding, path restrictions, consent payload, sensitive text, malformed replacements, limits and failure.

## Increment 18: offline patch staging and byte verification

The owner can explicitly export a validated proposal as a versioned JSON bundle containing the fixed repository, immutable head SHA, check ID, allowed path, original line range, replacement lines and curated diagnostic codes. The export contains private code: the UI warns before export. It is not a signature, approval, authenticated receipt, or trusted execution input. Inconclusive or invalid drafts cannot be exported. No new API or model call is required.

A separate trusted-operator Node tool, `ops/zev/prepare-patch.mjs`, accepts the bundle and a trusted local clone. Run on a non-production Linux/Unix engineering environment using a complete local clone and trusted Git installation, not an attacker-controlled repository/configuration:

```sh
node ops/zev/prepare-patch.mjs /path/to/local-clone /path/to/exported-bundle.json
```

The tool revalidates the strict bundle, path, language, code identifiers, text bounds and conservative secret heuristics. It resolves the exact commit object, reads a single regular tracked non-executable blob (maximum 128 KiB) and verifies its Git SHA. It never checks out a branch or uses a mutable working copy as the original. It rejects missing objects, symlinks, submodules, executable modes, stale lines, unsupported UTF-8/line endings, missing final newline and patches without context. It deterministically generates a single-file unified diff with context, copies only that file into a fresh private temporary directory, invokes fixed Git apply check and apply operations there, and verifies that the output bytes equal the computed candidate. The original checkout, index and refs remain unchanged. The output contains `candidate.patch`, the staged source under `workspace/`, and `receipt.json` with exact commit, base/candidate blob and SHA-256 digests, patch digest, and explicit `patch_applied_untested` status. The receipt is local evidence, not cryptographic authorization; output paths and code must remain private and be removed by the operator after use.

The tool disables network protocols, prompts, inherited credentials and global/system Git config; the trusted local clone and host are prerequisites, and this is not an OS-level execution sandbox. It does not execute candidate code, build, run tests on the candidate, commit, push, create a PR or authorize release. Synthetic Git repositories test actual patch application and rejection cases in the existing frontend CI test suite. An isolated build worker with independently reviewed fixed test profiles, durable approval/dispatch and separate repository-write authority is still required.

## Increment 19: offline isolated candidate build/test profiles

The operator runner `ops/zev/run-candidate.mjs` extends the existing patch staging flow without adding production execution rights. Run only on a dedicated, disposable Linux engineering VM with a trusted Git clone, a separately reviewed **rootless** Docker daemon and a reviewed immutable local image. It refuses root execution, remote Docker contexts, engines lacking rootless/seccomp/cgroup-v2 resource controls, and mutable image tags. The two fixed profiles derive from the validated bundle path; no model or browser input can provide arbitrary commands, environment variables, mounts, images or network destinations. Docker requires the local user-owned rootless socket at `/run/user/<uid>/docker.sock`. Never expose this socket to the OS web application, ZEV model, or production worker.

Prebuild dependencies from an independently reviewed checkout, not the untested candidate. The two multi-stage recipes in `ops/zev/Dockerfile.backend` and `ops/zev/Dockerfile.frontend` use a digest-pinned base supplied by the operator. They copy only the offline package feed/cache into the final image. The separate networked builder must be trusted, contain no production credentials, and use approved package sources. Use the same architecture and compatible locked dependency versions as the candidate; prewarming is not full supply-chain review, and builder caches may retain private source. Inspect the final image and ensure its configuration has no secrets, extra volumes or unapproved binaries. Export the reviewed commit into a clean build context (no .git, untracked data or local credentials). For example, from that reviewed snapshot root (replace the digest placeholders with approved values):

```sh
docker build -f ops/zev/Dockerfile.backend --build-arg SDK_BASE=mcr.microsoft.com/dotnet/sdk:10.0@sha256:APPROVED_DIGEST -t zev-reviewed-backend .
docker build -f ops/zev/Dockerfile.frontend --build-arg NODE_BASE=node:24-bookworm@sha256:APPROVED_DIGEST -t zev-reviewed-frontend .
docker image inspect zev-reviewed-backend --format '{{.Id}}'
node ops/zev/run-candidate.mjs --execute /path/to/trusted-clone /path/to/bundle.json sha256:APPROVED_LOCAL_IMAGE_ID
```

The runner repeats exact-commit patch staging and creates a bounded Git archive of fixed profile roots (not the working directory or .git). Tree preflight rejects links, submodules, unsafe names, unexpected entry types, large snapshots and export-transform attributes. The Git archive is a scoped snapshot rather than a full clone. Two private input files are mounted read-only. The container runs as UID/GID 65532, with a read-only root filesystem, bounded tmpfs, no network, no capabilities, no new privileges, a private cgroup/IPC namespace, 2 CPUs, 6 GiB memory with no added swap, 256 PIDs and a 12/15-minute wall-clock limit. No Docker socket, host credentials, deployment data, host workspace or port is exposed. Verify image/daemon/VM trust and resource limits independently; rootless containers share a kernel and are not an absolute sandbox boundary.

The fixed backend profile restores locked packages from the offline feed, builds the API and integration-test assembly, and runs the existing policy checks. It does **not** run the PostgreSQL integration suite. The frontend profile uses offline npm caches, runs the existing type check, unit test suite and build. Missing dependencies, omitted snapshot prerequisites, Git-dependent tests, resource exhaustion or nonzero exits fail/are unconfirmed rather than falling back to online or unrestricted execution. Before the profile starts, original and candidate bytes are checked against the staging receipt. Candidate output is discarded, no raw source/logs are returned, and the container must be removed before a receipt is issued. A cleanup failure is surfaced to the operator; remove the named container before deleting private inputs. The build receipt binds the source archive digest, head, patch digest, blob identities, profile and local image ID, distinguishes passed/failed/timed-out/unconfirmed and never authorizes release. A profile exit code is not independent proof of correctness: untrusted candidate code may influence tests. Full CI and review remain mandatory.

Synthetic tests exercise fixed argument construction, tree and image validation, result classification and real Git archive creation. The actual container runtime needs a prepared rootless VM/image and has not been activated by this change. There is no automatic server dispatch, durable worker queue, branch push, PR creation or deployment in this increment.

## Increment 20: independently approved repair branch and draft PR publisher

A separate trusted-operator CLI, `ops/zev/publish-repair.mjs`, connects a reviewed successful offline build receipt to an actual GitHub draft PR. It is not available to the model, web API, candidate container or production worker. Run it on a separate trusted publication host, with a trusted local clone. Review the exact candidate, receipt provenance, target PR and all applicable GitHub workflow privileges before providing a write credential. A same-repository draft PR can start CI immediately, so this review must establish that candidate-triggered workflows have no deployment, secret exposure, elevated token or privileged runner paths. This cannot be inferred merely from draft status. The operator must also use a repository-restricted, short-lived fine-grained PAT with only the required Contents write, Pull requests write and Checks read scopes, stored outside Git and supplied through the approved secret store as `ZEV_REPAIR_PUBLISH_TOKEN`. Enforce branch restrictions on GitHub independently; a token alone does not enforce the branch prefix. Never share this token with the build VM or existing ZEV read-only adapters.

Use only a receipt transferred from the trusted runner after review. Independently acknowledge its exact SHA-256 digest; the digest is a binding to the reviewed bytes, **not** a signature, proof of runner identity or automatic authorization. The current runner's unsigned receipt requires that manual trust and approval.

```sh
sha256sum /private/build-receipt.json
node ops/zev/publish-repair.mjs --publish-reviewed /path/to/trusted-clone /private/bundle.json /private/build-receipt.json ORIGINAL_PR APPROVED_RECEIPT_SHA256
```

The publisher re-stages the patch against immutable local Git objects without modifying the clone; compares the successful profile receipt, exact original and candidate blob IDs, patch digest, recomputed candidate bytes, cleanup state and reviewed receipt hash; then verifies the original open PR toward main in this fixed repository, its same-repository supported head branch and unchanged SHA, the exact recorded failing GitHub Actions check and annotation range/codes, and the original remote blob. It rejects stale, fork, unsupported, or ambiguous inputs. The fixed-origin HTTPS adapter never follows redirects or invokes arbitrary commands. It uses bounded requests, deadlines and response sizes.

It writes one blob and one tree entry against the original head tree, creates a single-parent commit, creates only a deterministic new `fix/zev-repair/pr-...` branch, and creates a **stacked draft PR targeting the original PR's head branch**, not main. The PR body explicitly records the limited profile and lack of full CI/release authorization. Repeating the approved command reuses a matching existing branch and open draft, not a duplicate; an existing branch must match the exact expected tree, parent and commit message. No existing branch is updated, no PR is reopened or retargeted, and no merge, workflow rerun or deployment is allowed. Re-checks before and after the write reduce races; GitHub writes are not transactional, so interruption or a concurrent change may leave unattached objects, a branch, or a stale draft. Inspect the deterministic branch/PR before retrying; do not silently delete or overwrite them.

Synthetic API tests exercise candidate/receipt binding, successful branch/PR creation, reuse, stale heads, fork isolation, wrong check or source evidence, provider mismatches and races. Actual GitHub publication by this new CLI has not been activated or verified using a real publishing token. Full exact-head CI and independent release review remain required. This is an operator-triggered publication step, not an unattended autonomous engineering loop; a durable authorized dispatch queue, stronger signed attestations, cancellation/recovery and separate release controls remain future work.

## Increment 21: durable engineering repair queue and bounded dispatch

The Engineering Control Center now has a PostgreSQL-backed, owner-scoped repair queue. Select a recorded eligible failure location, set normal or high priority, and enqueue it using an idempotent request ID. The SQL function independently resolves the actor's recent completed inspection, exact head, check and annotation, and applies the same conservative protected-path and range restrictions as the repair policy. Duplicate IDs with changed inputs and duplicate target locations are rejected. There are at most 50 historical jobs per actor, 500 total, two attempts per job, two reserved dispatches per actor and four globally per UTC day for this queue. Existing immediate repair previews retain their existing separate per-process budget. No code, prompts, model output, GitHub token or build receipt is stored in this queue.

The separate disabled-by-default `Zev__Engineering__CyclesEnabled=true` host switch additionally requires the existing source and economy repair adapters. A dispatch is explicitly consented to for the displayed highest-priority job (FIFO within a priority), binds the exact job ID and revision, and reserves a durable unique attempt before any external work. Only one live queue dispatch can be claimed globally. The 90-second reservation is never silently replayed. An interrupted or expired attempt becomes failed when the queue is next checked; explicit retry is bounded, and the same dispatch ID cannot start another attempt. The repair adapter also rejects duplicate evidence within the process/UTC day, so retrying the same input immediately is not guaranteed to produce a new draft. The API revalidates the session, grants, current job/revision/lease and host setting before proceeding to the model and before committing the result. A cancelled or superseded attempt cannot deliver a late draft. Cancellation does not undo a request already sent to a provider, revoke an exported bundle, or stop an independently launched runner.

A valid repair draft moves the job to `awaiting_build`. The server returns the exact transient patch-bundle JSON and retains its SHA-256 digest; the browser independently validates the draft, bundle fields and digest before allowing private export. The source and draft are not persisted, so closing the preview, losing the response or refreshing means the actual bundle must already have been exported or a new explicit attempt is required. Inconclusive, failed and cancelled states are distinct. Retry invalidates the previous queue digest, but it does not delete copies already exported. No successful test, branch, PR or deployment state is inferred from drafting. The offline staging/runner/publisher tools remain separate operator steps, and the queue does not yet ingest signed build/publication evidence.

New exact authenticated ingress and narrowly granted security-definer functions follow the existing ZEV session/organization policy. The mobile app role has no queue access; direct table and internal helper access is denied. Migration downgrade refuses to erase nonempty history; review schema rollout and grants in isolated PostgreSQL before activation. Tests cover ownership, duplicate requests, stale revisions, priority, lease expiry, cancellation and retry, and client-side bundle validation. A separate worker lease/attestation protocol and independently verified external build/publish transitions remain future work; no autonomous Git writes or code execution are enabled here.

## Increment 22: signed isolated build evidence

A verified draft can now be exported as a versioned runner handoff containing the exact private bundle JSON, its SHA-256, cycle ID and revision. The original bundle export remains available for the publisher. Keep both private. A separate operator-triggered runner entry point, `ops/zev/run-cycle.mjs`, validates the bundle hash, runs the existing isolated candidate profile with the operator-selected reviewed image, and signs the bounded outcome only after the actual runner returns and confirms cleanup. It does not expose a generic CLI for signing an existing receipt. The P-256 private key must be owner-only, outside the trusted clone and never mounted in a candidate container. Keep it on a dedicated, reviewed runner host; rootless containers are not a complete host compromise boundary. The signature uses SHA-256, fixed 64-byte IEEE P1363 encoding, and domain separation `ZEV_BUILD_ATTESTATION_V1\\n` over the exact UTF-8 payload.

Example on a trusted non-production runner (generate the signing key separately, protect it, and independently review the public-key fingerprint):

```sh
umask 077
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:prime256v1 -out /private/zev-runner.pem
openssl pkey -in /private/zev-runner.pem -pubout -outform DER | base64 -w0
node ops/zev/run-cycle.mjs --execute /trusted/clone /private/cycle-handoff.json sha256:APPROVED_LOCAL_IMAGE_ID /private/zev-runner.pem
```

Only the reviewed public DER/SPKI base64 is configured in the API as `Zev__Engineering__BuildVerifierPublicKey`, together with the separate disabled-by-default `Zev__Engineering__BuildEvidenceEnabled=true` setting. The owner imports the runner's `build-attestation.json` into the Engineering queue. The API verifies the exact signature with the pinned P-256 key, strict payload shape, outcome/exit code, fixed profile, no release authorization, freshness, current actor, current job/revision, original head/check/path and exact bundle digest. The SQL routine independently checks scope and current revision and retains one immutable signed payload per revision, with signer and receipt digests. The SQL role is a trusted API boundary, not a second cryptographic verifier. A byte-identical replay is idempotent while current/fresh; conflicting evidence is rejected. Cancel/retry hides the old result without erasing its audit evidence. Old keys are not accepted for new imports after configuration changes; previously recorded evidence remains historical evidence and displays its signer fingerprint. Review key rotation and revocation separately.

The UI distinguishes passed, failed, timed out and unconfirmed isolated profiles; no state claims full CI, independent approval or deployment. The queue retains its awaiting-build revision and presents matching verified evidence alongside it. The user must still initiate the isolated runner and import the signed report; this is not an unattended remote dispatch service. No worker credential, production mount, repository write or automatic publication is added. Real runner provisioning and end-to-end Docker validation remain outstanding.

## Increment 23: signed build evidence at the publication boundary

The trusted publication CLI supports a signed, independently reviewed mode. Transfer the exact handoff, runner receipt and runner-generated attestation privately. Provision the independently pinned runner public key as binary DER/SPKI on the publication host. Review the exact candidate and workflow privileges before providing the separate publication credential. Independently confirm both SHA-256 values.

```sh
sha256sum /private/build-attestation.json /private/runner-public.der
node ops/zev/publish-repair.mjs --publish-signed-reviewed /trusted/clone /private/cycle-handoff.json /private/build-receipt.json /private/build-attestation.json /private/runner-public.der ORIGINAL_PR APPROVED_ATTESTATION_SHA256 APPROVED_SIGNER_SHA256
```

Before any GitHub request, the CLI checks the approved file digest, canonical envelope, pinned P-256 public-key fingerprint, signature, UTC freshness (24 hours, five-minute future tolerance), all signed fields, cycle/revision, bundle hash and exact receipt bytes. Only a successful isolated profile is eligible. The existing publisher then re-stages the candidate and rechecks the exact original head, failing check, remote blob and branch. The stacked draft body and success report contain the cycle/revision and evidence digests, not the signature, source, credential or receipt content. Reuse requires an identical evidence line; an existing unsigned or differently attested draft is refused rather than silently relabeled or overwritten. The old --publish-reviewed command remains an explicitly manual, unsigned-receipt workflow; it is not suitable for automatic dispatch. No automatic publication, merge, CI approval or deployment is enabled. The next increment is a durable job transition and independently verified publication receipt, followed by bounded worker orchestration.

## Increment 24: durable, independently observed draft publication

The engineering queue accepts the number of the externally published stacked draft PR only for its current successful signed-build revision. The separate default-off host flag `Zev__Engineering__PublicationEvidenceEnabled=true` requires the existing read-only GitHub adapter and a configured build verifier. The signer must still be the pinned runner key. The adapter verifies the original same-repository open PR and exact head, deterministic repair branch, open draft state, base branch and exact base SHA, single-parent candidate commit, and one modified file with the exact signed candidate blob. The signed evidence line must match the stored cycle, revision, bundle, signer, payload and receipt hashes; the file hash is only metadata. The provider re-observes both PRs before recording, uses a bounded fixed-origin GET budget, and never receives a write token or returns source or patch text.

PostgreSQL rechecks the owner, current revision, successful immutable build and matching deterministic branch under the same queue lock. One observation per revision is immutable and idempotent; another draft cannot overwrite it. A published revision cannot be retried, but cancelling the job retains its publication history and does not close the remote PR. The UI displays the verified draft and exact head as a historical observation, not as live CI or release authorization. No automatic dispatch, publication, merge or deployment is enabled. The next increment is a bounded durable dispatcher with separately scoped runner/publisher identities and reconciliation of current remote CI. Isolated PostgreSQL, exact-head CI and real provider/runner deployment checks remain required.

## Increment 25: bounded automatic CI reconciliation worker

After an owner independently verifies the stacked draft, a default-off hosted .NET worker can automatically observe its exact-head GitHub checks. It is not a generic execution engine or a separate deployed process yet. It requires a dedicated restricted PostgreSQL LOGIN role, explicit provisioning via `ops/postgres/zev-ci-worker-grants.sql` (variable `zev_ci_role`), a separate repository-restricted fine-grained read-only GitHub token and host settings `Zev__Engineering__CiWorkerEnabled=true`, `Zev__Engineering__CiWorkerConnection` and `Zev__Engineering__CiWorkerToken`. Do not reuse the admin, migration, research or publishing credentials. The connection is checked before every claim and finish against the existing strict role proof. No public routes or deployment credentials are added. Validate the role and credentials independently before activating.

The worker makes bounded fixed-origin GET requests and rechecks the original open PR, same-repository draft, base and head before and after the check list. At most one durable two-minute lease may be active globally. PostgreSQL checks the owner's active super-admin account and both grants before claim and finish, expires interrupted leases as unconfirmed, stops accepting results after cancellation/revocation, limits observations to 12 per publication with at least 15 minutes between attempts, 24 per UTC day globally, and a seven-day eligibility window. A verified failed check, all nonzero observed checks passing, or stale draft identity stops automatic polling. Empty/other/pending observations never count as a successful release. Each reservation and outcome stays in the database; the admin panel displays the latest recorded observation, its exact-head context and counts. No code, raw log text, provider URL, session token, or credentials are persisted. Host disable stops dispatch; a call already in flight may finish within its lease. Cancellation does not close the remote PR.

Observed check counts are not the required-check policy, branch protection, review or release approval. A stack can change after observation, and API responses and clocks may be imperfect; recheck current GitHub state independently before any action. This increment does not yet dispatch model repairs, isolated builds, or publication automatically. Next implement separately scoped runner/publisher dispatch with durable artifact handoffs and an explicit release policy. New migration, grants, worker and UI require exact-head CI and dedicated host validation before activation.

## Increment 26: encrypted automatic build dispatch and signed report intake

The owner may opt into runner dispatch when claiming an eligible repair. The existing default is manual. With the new host flags enabled, the API atomically records the draft digest and an RSA-3072/OAEP-SHA256 wrapped AES-256-GCM envelope. Associated data binds the cycle, revision, bundle digest and runner public-key fingerprint. No plaintext patch or key is stored in PostgreSQL. The narrow mailbox role claims one ciphertext once, and the independently scoped verifier role imports only current signed reports checked with the pinned P-256 key. The isolated candidate container receives neither role's credentials nor any signing/decryption key. A submitted report is not verified evidence until the verifier completes; profile success is not release approval. Cancellation, expiry and invalid revision clear the live mailbox; in-flight isolated work cannot be interrupted by a database update, and late results are refused. Unconfirmed cleanup blocks the next host execution. A successful runner retains private artifacts on its dedicated host for a future separately approved publisher; configure short retention and secure deletion outside the repository. No automatic publication, merge, or deployment is added.

Provision separate restricted database LOGIN roles with `ops/postgres/zev-build-runner-grants.sql` (`zev_build_runner_role`) and `ops/postgres/zev-build-verifier-grants.sql` (`zev_build_verifier_role`). Enable `Zev__Engineering__BuildDispatchEnabled=true`, `Zev__Engineering__BuildDispatchPublicKey` (base64 canonical DER/SPKI RSA-3072 public key), `Zev__Engineering__BuildIntakeEnabled=true`, and `Zev__Engineering__BuildIntakeConnection` (verifier-only connection). The existing build-evidence verifier must also be enabled and configured with the separately pinned public signing key. Keep private keys and database credentials off the API and out of Git. The runner host needs owner-only libpq service and password files, a `zev-build-runner` service entry with a verified TLS endpoint and CA, and the exact trusted local commit objects. On the dedicated non-root Linux host, invoke `node ops/zev/run-build-dispatch.mjs --once TRUSTED_CLONE SERVICE_FILE PASS_FILE DECRYPT_KEY SIGN_KEY BACKEND_IMAGE_ID FRONTEND_IMAGE_ID` from independently reviewed tooling, not candidate code. An operator-managed non-overlapping timer can invoke it periodically after review. Local image IDs must be separately reviewed and immutable. No direct production Docker socket, automatic repository fetch, or write token is used. Provisioning, TLS, rootless runtime, key rotation and host retention require independent end-to-end testing before activation.

## Increment 27: independently authorized automatic stacked-draft publication

A successful isolated runner can encrypt the exact handoff, receipt and signed attestation for a second RSA-3072/OAEP-SHA256 publisher key, using AES-256-GCM. The authenticated context binds the cycle, revision, bundle hash, report hash and publisher key fingerprint. A separate PostgreSQL mailbox stores only ciphertext and bounded metadata. Staging alone permits no GitHub write. The owner must explicitly approve the exact independently verified successful build in the admin panel. The publisher host must independently pin the runner signing key and allowlist exact source-head commits whose CI workflows and privileges have been reviewed. The publisher revalidates the signed artifact, re-stages the exact candidate from its trusted clone and uses the existing bounded one-file stacked-draft publisher. It checks its current lease and grants before every GitHub POST; already-issued requests cannot be recalled. No automatic replay, existing ref update, merge or deployment is permitted. A reported draft number is unconfirmed until the existing independent GitHub verification operation records it; then the CI observer can continue. A consumed publication lease blocks cycle retry until remote effects are reconciled. Cancellation clears pending ciphertext, not remote GitHub objects.

Provision `ops/postgres/zev-publication-worker-grants.sql` with `zev_publication_role`, and update the runner grants and runner executable together: the runner submit function is now `zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb)`, with nullable ciphertext. Enable `Zev__Engineering__PublicationDispatchEnabled=true` and set `Zev__Engineering__PublicationDispatchKeySha256` to the independently pinned SHA-256 of the publisher's canonical DER/SPKI public key; the publication evidence verifier must also be configured. Append optional `PUBLISHER_PUBLIC_DER` to the existing runner `--once` command to stage publication packages. On a distinct non-root publisher host, provision private libpq files with a `zev-publication-worker` service and verified TLS, the separate RSA private key, the P-256 runner public DER, the runner signer fingerprint, a private JSON array of independently reviewed exact source-head SHAs, and the least-privilege repository-restricted `ZEV_REPAIR_PUBLISH_TOKEN`. Invoke `node ops/zev/run-publication-dispatch.mjs --once TRUSTED_CLONE SERVICE_FILE PASS_FILE DECRYPT_KEY RUNNER_PUBLIC_DER RUNNER_SIGNER_SHA256 REVIEWED_HEADS_JSON` using a non-overlapping operator-managed timer after independent end-to-end testing. Never mount these credentials into candidate containers or expose them to the model. The fixed host authorization is default-off. A read-only automatic publication reconciler and subsequent bounded CI-repair cycle are the next steps; release/deployment remain separate.

## Increment 28: independent automatic publication reconciliation

A separately configured read-only hosted .NET worker claims reported draft PRs using a durable two-minute lease, then reuses the exact publication verification logic to observe the open same-repository source PR, deterministic stacked draft branch, signed evidence line, single parent and candidate blob. The observed head must match the publisher's reported head as well as the independently stored build. Before inserting immutable publication evidence, SQL rechecks the live owner grants, cycle revision, verified report and exact lease. The existing CI observer automatically becomes eligible after the evidence is recorded. Failed or incomplete observations are not evidence. At most four attempts per publication, at least five minutes apart, and twelve attempts globally per UTC day; only current reports within the eligibility window are claimed. Interrupted or cancelled leases cannot commit late results. The admin board shows the latest reconciliation observation while preserving manual verification. Unconfirmed publication outcomes with no reported PR number still need independent remote recovery; this worker never creates, updates or closes a PR, retries publication, merges or deploys.

Provision a distinct restricted PostgreSQL LOGIN role with `ops/postgres/zev-publication-reconciler-grants.sql` (`zev_publication_reconciler_role`), and configure `Zev__Engineering__ReconcileEnabled=true`, `Zev__Engineering__ReconcileConnection`, and `Zev__Engineering__ReconcileToken` (a separate least-privilege repository read-only fine-grained credential). It also requires the pinned build verifier. The worker checks its exact SQL role before each claim and finish, and shares the same fixed-origin GET-only verification implementation as the admin operation. No new public routes or write credentials are added. It remains default-off; deployment must independently verify credentials, connectivity, timeouts and end-to-end remote observations. Next implement bounded repair intake from observed CI failures, with explicit policy and no recursive publication or unreviewed deployment.

## Increment 29: bounded automatic CI failure intake

When `Zev__Engineering__CiFailureIntakeEnabled=true` and the existing CI worker is enabled, an exact-head observation with failures may inspect at most two completed failed GitHub Actions check runs and five annotations per check. The worker selects a deterministic, supported C#/TypeScript compiler code and a range of at most five lines in the exact file changed by the verified candidate. The original source and draft PR references are re-observed before accepting the result. Unavailable annotations leave the count observation intact where the reference rechecks complete; unrelated paths, protected files, unsupported codes, warnings, foreign check providers and non-compiler failures are never treated as repairable. Only bounded metadata (check ID, path, lines and curated code) is stored. The previous finish function remains internal; reprovision the CI worker grants using `ops/postgres/zev-ci-worker-grants.sql` to replace its finish permission with the new metadata-aware function. The API and Admin Panel display the target against the immutable draft head. No raw annotations, logs, source or model output are retained. The next step is a separately authorized one-attempt follow-up draft on that exact head, followed by isolated testing and independently reviewed publication; this increment does not yet generate a new patch, recursively publish, retry CI, merge or deploy. The worker flag is default-off and the new migration and provider behavior require CI and host validation before activation.

## Increment 30: owner-approved second repair proposal

The new default-off `Zev__Engineering__FollowupEnabled=true` flag enables one explicitly requested follow-up draft on a current, independently verified publication with a supported CI failure target observed in the previous 24 hours. It requires the existing source, publication evidence, trusted signing-key verifier and configured repair model. PostgreSQL reserves at most one follow-up per publication revision and one globally per UTC day (90-second reservation), checks the active owner session and scope, and records only request metadata, outcome and the exact proposed bundle SHA-256. A consumed attempt cannot be repeated. The bounded read-only adapter rechecks the exact source/draft PR and current GitHub Actions failure, reads only the previously selected same-file compiler evidence, and rechecks authorization, source/draft refs and the latest failure before returning the model proposal. The existing model budget and protected-file policy still apply. The model has no tools or write credentials. The admin board displays status and permits export of a validated bundle for the existing offline `ops/zev/run-candidate.mjs --execute` flow on the exact draft head. The proposal is returned once and never stored as plaintext, so save the exported bundle before leaving or refreshing. A cancelled, expired or changed target cannot accept a late proposal. This increment does not automatically queue the follow-up build or publish a nested PR; subsequent independent review and isolated execution are required. No merge/deployment permission is added. Reapply the reviewed admin grants and validate the new migration, API and host end to end before enabling.

## Increment 31: automatic isolated follow-up retest

With `Zev__Engineering__FollowupBuildEnabled=true` and the existing follow-up, build-dispatch encryption and verifier-intake settings available, an owner may opt into one automatic retest in the same explicitly consented follow-up request. The API commits the proposal digest and an encrypted envelope in a separate PostgreSQL test-only mailbox atomically. It uses the existing RSA/AES runner key but a distinct authenticated-data domain. The existing runner claims ordinary work first, then eligible retests, with a shared four-claim UTC daily budget, a single live database lease across both queues and the existing rootless offline test profile. The exact immutable failed draft commit must already be present in the trusted local clone. No new Git fetch, write token, production access, nested PR or publication artifact is allowed for retests. The runner signs its result under a different P-256 domain; the existing independent verifier checks the signature, request/revision/bundle, observed failed head, check, path and preceding candidate blob. Verified retest evidence stays in the separate mailbox and can never serve as ordinary publication evidence. The admin panel displays the test state and the independently verified profile outcome, not full CI or release approval. A cancelled, expired or revoked job cannot accept late results; an in-flight isolated test may still finish locally. The result is a historical observation of the exact immutable draft, not proof that the remote PR has stayed unchanged. Retests are optional and default-off; no new API route or model call is added. Reapply the updated admin, runner and verifier grants together with the trusted runner and API binaries. Validate the new migration, cross-domain signing and encryption, shared limits and real isolated host behavior before activation. Subsequent application of the second patch requires a separate independently reviewed workflow; never publish it recursively or treat the retest as authorization to merge or deploy.


## Increment 32: independently reviewed follow-up publication

The follow-up retest mailbox remains separate from ordinary build evidence and publication dispatch. The new read-only `zev.followup_review_packet(uuid)` returns a minimal signed retest dossier only for a currently eligible, owner-authorized, verified passing retest; it contains no stored plaintext proposal. A separate restricted reviewer login has only this function, with no table privileges or write capability. The original bundle must have been saved from the owner-approved proposal. The trusted operator verifies the exact follow-up signature domain and pinned runner key, bundle digest, prior candidate and draft, then reviews the exact proposal. A **distinct** P-256 reviewer key signs the exact dossier digest under the review-only signature domain, expiring within 15 minutes. A passing test alone cannot produce this signature or authorize publication.

Use `ops/postgres/zev-followup-review-grants.sql` with `zev_followup_review_role`, verified TLS and owner-only libpq service/password files for service `zev-followup-review`. On an independent non-root Linux host with reviewed tooling, invoke `node ops/zev/reviewed-followup.mjs --inspect SERVICE_FILE PASS_FILE REQUEST_UUID SAVED_BUNDLE RUNNER_PUBLIC_DER RUNNER_PIN`. After reviewing the exact diff, the independent reviewer may use the same common arguments with `--approve ... EXACT_PACKET_SHA256 REVIEWER_PRIVATE_PEM` and save its stdout privately (umask 077). Never put the reviewer private key on the runner, API or publisher. Transfer only the signed review. The separate publisher may use `--publish ... TRUSTED_CLONE SIGNED_REVIEW REVIEWER_PUBLIC_DER REVIEWER_PIN` with explicit `ZEV_REVIEWED_FOLLOWUP_PUBLISH_ENABLED=true` and an independently restricted GitHub token. The live dossier, latest exact-head failure and source/draft identity are rechecked before every GitHub write. The candidate is reconstructed from immutable Git objects, bound to the signed digest and published only as a deterministic **new stacked draft**, never modifying an existing ref. Existing branches/drafts or unconfirmed effects stop execution for independent reconciliation. The original publisher's evidence format is intentionally not used; no recursive follow-up intake, merge, or release occurs.

This is an operator workflow, not an automatic follow-up publisher or new Admin Panel approval screen. New grants, migration, key custody, real host execution and independent remote reconciliation require validation before activation. Release/deployment and rollback are separate next increments.


## Increments 33–34: release control and automatic rollback core

The independently installed release controller now has a signed, immutable application-only release plan, a read-only preflight that reuses the existing exact-main CI, main protection and five-signoff production authorization checks, and a distinct signed runtime-monitor evidence domain. It reads the official release gate and approval manifests directly from the exact candidate commit; passing PR CI or a locally supplied JSON report cannot authorize deployment. The owner-controlled release signer binds the exact environment and allowlisted target, candidate and previous API/web image digests, identical database schema digest, backup, restore rehearsal, rollback rehearsal and artifact evidence digests, and short deployment/rollback windows. The evidence digests are references to independently inspected infrastructure evidence, not proof by themselves. No database migration or destructive recovery is authorized.

The host controller must persist an atomic write-ahead intent before invoking a separately installed fixed application-deployment adapter. `ops/zev/release-journal.mjs` provides an owner-only, fsync-backed Linux journal with compare-and-set, a target-wide non-overlapping lock and one active release per independently provisioned target directory, and no automatic recovery of abandoned locks. A second release is refused until the earlier release is confirmed rolled back or healthy beyond its signed rollback window; an ambiguous or abandoned intent needs independent reconciliation. Ambiguous deployment or rollback effects require independent observation and manual reconciliation, not automatic retry. `ops/zev/release-control.mjs` implements the signed plan/monitor verification, preflight, deployment dispatch and rollback decision/dispatch contracts. A separately pinned monitor verifies runtime identity, image digests and schema. Three consecutive confirmed failures across at least 60 seconds, with fresh monotonic samples and no unknown probe, can request one preapproved application-only rollback in the signed window. Missing, stale, wrong-target or interrupted monitoring never authorizes rollback. The controller checks the kill switch, independently confirms the current failing release, durably consumes the rollback attempt, pauses outbound actions, and requires a newer signed observation confirming the pause before invoking only the exact prior application images. Three fresh healthy observations of the previous release with outbound still paused are required to record recovery. No automatic provider resumption, database restore, financial reversal, DNS change or schema downgrade is allowed.

These are trusted-host policy, durable journal and adapter contracts with synthetic tests. They do **not** provision a Hostinger adapter, monitor signing service, timer, production credentials, or Admin Panel integration. The production GO/NO-GO files remain blocked and unchanged. Before activating any deployment, independently authenticate all infrastructure evidence, validate the signed plan keys and live host observations, implement and rehearse the fixed deployment/pause/rollback adapters on isolated staging, and wire the ZEV status UI to audited read-only results. No production execution is authorized by this increment.


## Increment 35: isolated Hostinger preview release adapter

The production and preview release plans now have distinct signature domains and
the preview target is hard-coded to `lefteria-os-preview`. A preview plan is not
a production GO decision. Its read-only preflight requires current exact-main
CI, main protection, the signed local bundle manifest digest, and the published
commit-specific GitHub prerelease/tag with all five expected assets and the
manifest asset digest. Missing GitHub digest metadata is a blocker, not a
reason to bypass verification. The existing production preflight is unchanged.

The independent root-operated host entry point is
`ops/zev/run-preview-release.mjs`. Its local adapter checks the pinned Compose
file, exact project/container identities, immutable image IDs and OCI labels,
dedicated preview database, two internal networks and disabled outbound
providers. It refuses foreign services or changed state. It atomically changes
only `PREVIEW_SOURCE_SHA`, `PREVIEW_API_IMAGE` and `PREVIEW_WEB_IMAGE` in the
private environment; every other line (including import pin and credentials)
is preserved. It recreates only `api web` using fixed Docker arguments and
`--no-deps --no-build --pull never`, then verifies the edge and database
container IDs have not changed. No pull, image build, migration, import,
database/edge restart, DNS, production operation or provider activation is
implemented. The candidate must already be locally loaded and separately
approved as compatible with the unchanged schema/Compose/edge configuration.

The host controller requires a private root-owned control directory, separate
reviewed keys and signed live observations, a dedicated target journal and an
explicit local enable file. Install only separately reviewed trusted tooling;
never run it from an unreviewed candidate or grant the ZEV API/model the Docker
socket, arbitrary sudo, or root access. The rollback adapter can refresh only
the exact previous API/web images and must see a newer signed observation of
the already-isolated outbound state. If an effect is ambiguous, reconcile the
journal and host manually; do not retry an intent. See the preview README for
the restricted operator entry points. This slice is source integration plus
synthetic tests; the signed monitor service, independent actual-host rehearsal
and any activation remain separate. No real Hostinger command has been run.


## Increment 36: independent signed preview monitoring and rollback tick

The independently installed monitor now measures the actual isolated preview
runtime: exact application image IDs/OCI source labels, project and private
network identities, disabled provider configuration, Docker API/web health,
a bounded read-only PostgreSQL schema-only fingerprint, and the existing
eleven Academy MVP HTTP probes. The local HTTPS adapter connects only to
loopback port 8443, verifies the configured preview hostname and certificate,
and refuses redirects, other origins and unexpected/private response bodies.
Unknown, stale, interrupted or mixed-release observations cannot authorize
rollback. The schema digest excludes only the matching random pg_dump
restriction pair and omits ownership/grants; it is not a data or permission
audit. A changed schema or runtime identity stops evidence publication.

The distinct preview monitor key signs canonical evidence with a monotonic,
fsync-backed sequence and a root-only lock. Before signing a release plan the
operator creates an independently observed healthy baseline with
`run-preview-monitor.mjs --baseline`; the baseline is saved separately so the
continuous monitor cannot overwrite its digest. Subsequent `--once` samples
identify only the approved candidate or previous release. Separate opt-in
systemd service/timer definitions are supplied for observation and
`run-preview-release.mjs --tick`. The latter records new samples and can
consume the existing single preapproved rollback only after its full failure
threshold and a newer signed pause confirmation. A timer never deploys.
Both operations remain disabled until independent operator provisioning and
isolated-host rehearsal. No live observations, timers, migrations, deployment
or rollback were executed from this PR. No Admin Panel or API access to the
host credentials or Docker socket is introduced.

## Increment 37a: ZEV Release Control Center — signed preview status

The super-admin ZEV workspace includes an exact private GET dashboard. A
separate root-owned status reporter projects only an already verified signed
preview plan, target-bound release journal and current independently verified
health sample. A third, distinct P-256 status key signs that minimal report.
The bounded PostgreSQL transport keeps the latest sample and up to 10,000
observed state-transition records; the dashboard reads at most 50 transitions.
It rejects replayed sequences and changed plans for the same release; the API
independently rejects invalid signatures. The backend revalidates the live
super-admin session and both organizations in SQL. The UI expires report and
health evidence after two minutes, clears it on access failure and does not
infer a healthy deployment from a journal intent. An unavailable or expired
plan may leave only historical evidence.

The status publisher uses the existing exact preview PostgreSQL container,
loopback database connection and a distinct fixed restricted login with only
the publish function. It never gives the API/model a Docker socket, host key,
shell, deployment permission, or private Docker/schema output. Install and
test only independently reviewed tooling. This is the read-only dashboard
slice; interactive owner approval/command requests and end-to-end live
staging rehearsal remain separate. No real host reports, timers or changes
were executed by this PR.

## Increment 37b: owner-consented preview release requests and independent review

The Release Control Center provides typed deployment, pause and rollback
requests. The API independently verifies the current signed preview status,
checks explicit consent, exact release/plan/revision/report sequence and action
eligibility, then binds the actual report payload digest in SQL. Requests are
owner/session scoped; the PostgreSQL functions revalidate live access and
both organizations. One pending request is allowed globally; request lifetime
is at most five minutes and is clipped to the approved action window. A
requester can cancel a pending request even when creation is disabled.
Replay, stale reports, wrong roles, wrong actions and concurrent conflicts
fail closed. The browser only sees its own bounded request history.

A separately provisioned host-review role can inspect a specific pending
request and mark it reviewed or declined. The local review helper independently
checks the pinned status signature, exact signed preview plan, journal revision,
execution switch and relevant fresh monitor observation. The database checks
the original session and grants again, plus the exact current signed payload
digest; a cancelled, stale or already resolved request cannot be consumed.
The acceptance state is an acknowledgment, not a deployment approval or a
claim that any host action occurred. There is deliberately no command
execution, shell, timer, production authority, auto-enabling or automatic
resume in this slice. Pause requests mean pausing future controller actions,
not stopping a running service or interrupting an in-flight deployment.
The separate operator-authorized host execution workflow still applies.
See the preview runbook for opt-in provisioning. Actual request-to-execution
handoff, CI and isolated-host rehearsal remain separate.

## Increment 37c: independently authorized preview execution bridge

A reviewed release request may now be dispatched by the separate, explicitly
invoked host executor. Its dedicated database role cannot review requests,
publish status, read application tables or obtain actor/session credentials.
The operator inspects the exact reviewed request, then provides its UUID,
explicit action and signed plan digest to the fixed executor. It rechecks the
pinned status signature, exact signed preview plan, local journal revision,
execution switch, relevant live monitor sample and (for deployment) the
existing exact-main/image-bundle preflight. The SQL claim revalidates the
original live session and both organization grants and consumes the request
once. The claim is persisted before any host mutation. The executor checks
the claim and revocation/expiry again before dispatch and at the application
adapter's actual mutation boundaries. The existing journal CAS remains the
independent host-side authority for deployment/rollback.

The only actions are preview deploy, pause and preapproved application-only
rollback. Pause first records hold at the exact journal revision and then
removes the existing root-only execution enable file; it never stops the
applications or monitor, interrupts an in-flight deployment, or automatically
enables execution. The executor's receipt distinguishes claimed,
dispatched, paused and unconfirmed. Dispatched is not runtime-health proof;
separate signed monitor evidence is required for healthy/rolled-back state.
A reviewed but unclaimed request may still be withdrawn. A lost claim or
completion receipt, or unconfirmed effect, blocks new executor claims until
independent reconciliation; no retry or state-reset command is provided.
The bridge is default off, preview-only, and has no automatic deployment
timer or browser-to-host command channel. Tests use synthetic signatures and
fake adapters plus the existing PostgreSQL integration harness. Real host
provisioning, end-to-end isolated staging acceptance and CI remain separate.

## Increment 38a: end-to-end ordinary repair lineage inspection

The independent preview-host inspector now connects a reconciled ordinary
repair cycle to an exact reviewed release candidate and its observed runtime.
A narrow database function exports only the original check/commit, the
independently reconciled stacked draft, and the original P-256 runner
attestation. It requires the current authorized cycle/revision, verified build,
approved publication report and successful independent reconciliation.
The dedicated database role cannot write, approve or dispatch anything.

The inspector independently verifies the runner signature/digests, original
GitHub failure, both merged pull identities, a pinned non-author human
reviewer's approval of each exact final head, both exact-head PR CI inventories
and preserved merge-commit ancestry. It checks every sibling tree entry on
the repaired path to prove the stacked repair only changed the tested regular
file, then checks the exact candidate blob on current main. It independently
reuses existing exact-main CI, protection and immutable preview bundle gates.
Audit-only preflight evidence cannot authorize a deployment. A fresh signed
monitor sample and matching local journal with three qualifying healthy
observations are required for verified_preview. A healthy restored previous
release is reported as recovered_previous, not certified candidate. Missing,
changed or ambiguous evidence blocks certification. The report is read-only
and never grants production or deployment authority.

This deliberately conservative first lineage profile supports ordinary
independently reconciled repairs and preserved two-parent merges only. Squash,
rebase, separately reviewed follow-up publications and additional changed
versions of the tested file are not inferred to be equivalent. It requires
an active signed preview plan within the rollback window. No automated merge,
deployment timer, new host permissions for the model or production approval
is introduced. See the preview runbook; the next slice is durable signed
cycle-level evidence and its Admin Panel projection. Actual host rehearsal
and full CI remain required.

## Increment 38b: independently signed autonomous development history

The ZEV dashboard now exposes a read-only, actor-scoped history of completed
ordinary-repair lineage inspections. The trusted inspector signs only an
in-process inspection result using a separate pinned P-256 history key.
It cannot sign imported JSON. The new history role has only the append
function; a current live lineage dossier, exact cycle/revision, original and
draft PRs/heads, attestation hash and bounded fresh timestamp are required.
The ledger rejects replay and non-increasing inspection timestamps per
cycle/revision, caps history at 10,000 reports and limits publication to
12 per cycle per hour. It has no reset/delete operation. The API
independently verifies every report signature and its stored row binding;
the live session and both organization grants are checked in SQL. The
browser shows at most 50 reports, stage progress, outcome, timestamp,
candidate commit and evidence digest. A report is an historical inspection,
not live health, merge approval or authority to deploy. A recovered previous
release is never presented as a verified candidate.

The publisher is a separate explicitly enabled host operation after the
existing lineage inspection; no timer, browser submission, model signing
key or production action is introduced. Reports are scoped to ordinary
reconciled repairs; the independent verifier and publisher must be
provisioned and tested on the isolated preview host. Synthetic signature,
transport and UI parser tests are included, not actual release certification.

## Release readiness correction: schema freshness at host boundaries

The independently installed preview monitor requires an explicit root-only
schema maintenance exclusion marker and rechecks the actual schema-only
digest after HTTP sampling before signing. Both deploy and rollback re-read
the actual schema immediately at the pin-write and Compose recreation
boundaries, verify the expected schema, runtime/container identity, current
pins, freeze marker and remaining approval window. Unknown or changed
evidence refuses the effect; an ambiguous partially applied operation is
never replayed. The marker does not lock PostgreSQL or establish atomicity
with Docker. The operator must exclude concurrent schema and grant changes
through the approved window; grant verification remains separate. Synthetic
boundary tests exercise drift and lost exclusion without touching a host.

## Release readiness correction: preserve independent review evidence

A versioned append-only review ledger retains the exact signed status sequence,
payload digest, decision and review timestamp independently of the original
request and the subsequent execution claim. A same-revision newer operational
sample may be used for execution only if it preserves the same release, signed
plan, revision and requested action, remains eligible and passes the existing
independent host and live authorization checks. Equal sequence numbers must
retain identical digests. Older review acknowledgments without this durable
evidence are not executable; cancel and submit a fresh request. The migration
preserves existing role grants and refuses destructive rollback after history
exists. The disposable PostgreSQL fixture distinguishes request 4, review 5
and claim 6, including a newer ineligible report.

## Release readiness correction: invalidate obsolete client work

The existing admin auth controller now exposes a local, non-secret session
generation. Explicit authentication transitions and observed changes to the
session user, expiry or grants invalidate pending ZEV work. An identical
background `/me` response keeps the generation and workspace stable. This is
not a server session identifier: externally replaced cookies that yield an
identical user and expiry payload cannot be distinguished by this API contract.

The workspace key, status probes, sequential report batch and build-receipt
import use that authority. Responses are checked before changing shared auth or
publishing results. The import owns its operation before `file.text()` and
rechecks mount, visibility, current import availability and exact cycle/revision/
digest binding before POST. Renewal, unmount, hide/show, revocation or a superseded
operation cannot resume the old request. An uncertain already-issued write is
not retried across sessions. Unvalidated PlayerX/FootVers 503 responses remain
unconfirmed rather than being presented as verified service status.

`frontend/scripts/zev-session-browser-check.mjs` runs inside the existing routes
visual audit. It mounts the actual admin route at desktop and phone widths with
synthetic HTTP responses and delayed real fetch/file continuations. The fixture
uses the supported no-speech capability path and never opens a microphone or
calls a live provider.

## Release readiness correction: current Actions run and attempt

Automatic repair evidence now binds the recorded check to its fixed-repository
Actions run, workflow, check suite, current attempt and exact failed job in the
attempt-specific job list. A complete workflow-run listing filtered to the
exact head, without a completed-only filter, must prove that the same run and
attempt are still the latest applicable PR execution. Missing Actions access,
incomplete pages, ambiguous PR associations, newer pending or successful runs,
partial reruns missing the original job, or changed attempt metadata refuse the
operation. A demonstrably distinct PR or event is a separate execution lineage.

The API retains an in-process pin with the returned evidence and checks it
before the paid model call and again before accepting its result for a draft or
build admission. Ordinary repair also reads the live source PR and requires it
to remain open, unmerged, at the same repository/head/branch and targeting
`main`; historical inspection or run metadata cannot replace that read.
Follow-up proposals and actionable CI failure intake use the
same policy. Ordinary source inspection remains separate. Automatic repair and
cycles require the existing `DiagnosticsEnabled` opt-in; the read credential
needs Actions read in addition to the documented source/Checks permissions.
The separately configured CI failure-intake credential also needs Actions read
to produce an actionable failure; unconfirmed evidence cannot trigger repair.

Both trusted Node publishers use `ops/zev/current-actions-failure.mjs`. Three
initial check/run/attempt-job reads establish the pin; fresh workflow listings
protect every GitHub POST and final confirmation while retaining the existing
source PR/ref, independent review and live lease checks. Both successful new-PR
paths remain at exactly **32 GitHub requests**, within the existing 90-second
transport deadline, per-call timeout and response-size limits. No retry or
credential scope change is performed by the code. Interrupted writes still
require reconciliation; later supersession prevents subsequent writes but
cannot recall a request already sent.

The APIs are documented by GitHub under [workflow runs](https://docs.github.com/en/rest/actions/workflow-runs)
and [attempt-specific workflow jobs](https://docs.github.com/en/rest/actions/workflow-jobs#list-jobs-for-a-workflow-run-attempt).
These are bounded observations across separate requests, not an atomic GitHub
lock. The offline candidate runner does not receive GitHub credentials or
perform live freshness discovery; signed artifacts alone do not authorize a
publication, merge or deployment.

The existing integration runner exposes `--zev-engineering-policy` for actual
provider/model HTTP-fake checks and `--zev-engineering-fixture <guarded-file>`
for the disposable PostgreSQL suite. The latter runs the real migration SQL
operations for empty `Down → Up` recovery, verifies restored routine definitions
and ACLs, and proves populated `Down` refusal preserves request/review/claim and
migration-history records. Full identity CI continues to execute these checks.

## Increment 39: owner-scoped native evidence observations

The source-contract verifier and retained Go archive consumer now connect to
the existing ordinary-repair dossier through a separate signed observation.
The trusted host authenticates the actual retained archive bytes, source/native
contexts, original build envelope and immutable reconciled candidate. It reads
the evidence twice and compares the entire current dossier before signing with
a distinct P-256 observation key. Original payload-text and envelope-file
digests remain separate. The Go source path remains distinct from the repaired
C#/TypeScript/Svelte path; no repair or compiler-equivalence proof is inferred.

The optional publisher appends to `zev.native_evidence_observations` after
rechecking owner authority, both organization grants, full dossier and final
expiry under the existing engineering-control lock protocol. Read and publish
require `READ COMMITTED`; repeatable-read snapshots cannot substitute for the
post-lock freshness check. Existing v1/source/native/history schemas and
release gates are unchanged. The new restricted publisher has only its append
function. The API has only an actor-scoped read and independently verifies
every signature and stored-row binding.

`GET /api/admin/zev/native-evidence` and the mounted ZEV panel show immutable
source/archive observations with a separate fresh, expired or superseded
database-read status. The exact deadline is the earliest source expiry, native
expiry, original build finish plus 24 hours, or observation plus two minutes.
Visible panels reread every 30 seconds, bound fresh read age to 60 seconds, and
clear private state on access/lifecycle/session changes. Late responses from a
previous session cannot repopulate the new owner's panel or invalidate that
owner's session. Refresh does not rerun tools or publish evidence. Freshness is
not live GitHub, CI, deployed health or release authorization; compiler
correctness, compiled semantics and repaired-source verification remain false.

The host and API are default-off. Provisioning, fixed paths, public/private key
separation, narrow grants and exact CLI modes are documented in
[NATIVE_OBSERVATION.md](../../ops/zev/native-engine/NATIVE_OBSERVATION.md) and the
[preview runbook](../../deploy/preview/README.md). The ledger limits publication
to 12 per cycle per hour and 10,000 total reports; the API returns at most
50 rows for the current owner. Empty migration recovery is supported, while
populated `Down` refuses and requires a reviewed forward fix preserving history.

Recorded local evidence includes 33 observer checks, 302 source/native
compatibility checks, 94 backend policies, actual disposable PostgreSQL
migration/SQL/recovery and preview-role grant/denial checks, 31 frontend
parser/clock and browser-failure accounting checks, 56 preview edge/contract
checks and a clean .NET build. All 30 mounted desktop/phone-viewport scenarios
passed against the real API and password sessions, including keyboard refresh,
owner changes, delayed responses, role/organization denials and privacy-state
clearing. The session-switch checks independently confirm actual logout and
revocation of the previous cookie; all completed batches passed the protected
fixture-stop and zero-provider gate. Five actual multi-session database races
passed, including expected competing backend locks and both native
publisher/owner-reader isolation refusals.

Full local frontend typechecking is blocked by the environment's memory limit;
the published-head CI check remains a separate gate recorded on the follow-up
PR. Synthetic original build/publication lineage is identified as fixture data,
while source/Z3 verification, archive compilation, SQL and authentication are
real. Installed Docker-host execution remains unverified and default-off.
Independent published-head review and final CI must not be inferred from local
results. This increment performs no production action.

## Local reasoning, web research and reviewed lessons

The ZEV assistant in the existing dashboard accepts English and Greek speech
and text. The private model selects a comparison, diagnosis, planning or
analysis response style and may check a complex draft once within the same
time budget. The arithmetic path still runs first. To keep a lesson, edit
the answer and explicitly save a shared draft for review in the existing
ZEV Brain. No transcript is attached.

On the phone browser or installed web app, open Zaevrox, tap the microphone
and choose **Ενεργοποίηση με «Zev»**. Grant microphone access and say
“Zev” once in a quiet space. Wait for the greeting and ask a question.
The device keeps a local sound pattern for that account. On a later visit
ZEV rechecks the session and microphone grant before resuming on Zaevrox.
An open review defers resumption until the review closes. A denied or
unverifiable permission leaves the microphone off. Some browsers require
a fresh user gesture. Stop removes the saved preference and pattern.

The separate **Συνέχεια χωρίς «Zev»** option is temporary. For at most
five minutes, each successful spoken answer opens a ten-second window
for one more private question without the wake word. Nearby speech may
be picked up. Silence returns to local wake detection. Hiding the page
or ending the session clears the temporary option. Reviews still require
on-screen action. A voice 429 carries the remaining minute budget wait,
rounded up, or a one-second advisory when both worker slots are busy.
ZEV displays the wait and never replays recorded audio. The code check
now checks for this response header and retires the fixed 60-second diff.

**Έλεγχος σύνδεσης** or “Connect to the internet and improve yourself”
checks the current OS configuration and private research worker. ZEV
distinguishes an older build, disabled search, an unverified worker and a
responding worker. It shows the date of the latest cited result in the
feed when available. This read does not contact a public search engine,
change server settings or send the conversation anywhere. Use **Αναζήτηση
ιστού** and confirm an editable public question to test a new search.

An explicit “Search the web for …” or “Ψάξε στο διαδίκτυο για …” opens a
separate editable public question. Only confirmation invokes
`POST /api/admin/zev/brain/web`. Server configuration defaults off and
the endpoint checks the same current owner and both organization grants
before and after research. The public question goes through local SearXNG.
A local model summarizes fetched public sources. Open links deliberately
and verify the evidence. A draft can be saved separately with its sources
and date. Both types of lessons initially expire after 30 days. Unreviewed
and expired drafts do not answer questions or authorize actions.

“Create a quiz about passing” and “Φτιάξε ένα κουίζ για πάσες” open the
same public preview. Choose a lesson, quiz, game, training session, drill,
improvement proposal or another written draft. The local worker checks
structure, a matching source phrase, distinct quiz questions and timing
where applicable. A person still needs to check factual accuracy and suitability.

After fresh idle/resource admission, the enabled worker checks the installed
reader in a disposable copy. It repeats the research loop with a configurable
pause between steps (default 60 seconds), subject to the same admission policy.
A second local model call checks the evidence before
saving. An unresolved claim triggers one differently worded search, then
the worker continues to the next task. Recent source observations inform
new drafts and must be checked against fresh articles. Reviewed private
club guidance appears beside relevant interactive drafts in the OS. It
never becomes an automatic public search term.

After testing, the worker can activate a preinstalled passage selector
and revert it after a verified loss of evidence. Two verified structural
corrections on distinct topics can also activate a writing method for a
specific format. A structural regression withdraws it. The optional
`activity.writing` reports verified corrections, active formats and
withdrawals. Interactive requests can use these methods without training them.

The [local research team](../../ops/zev/local-agent/README.md#local-research-team)
uses a versioned map of the checked-out OS. The developer alternates between
the installed worker and mapped workflows. The owner can inspect
`activity.lab` for structural coverage, the last 32 worker steps and
held-out evidence retrieval at two excerpt lengths. Static findings need
verification. These timings describe worker steps, not live API latency.
Existing clients and bridges validate payload keys strictly. Roll out the
new web client and API before the worker. On rollback restore the worker
first. Older feeds without this optional field still work.

Every second round also tests the local task planner's response to a
rejected answer. ZEV can propose a bounded corrective pass and test that
the original action runs once. Source changes still require reviewed
merges. [One-shot preview promotion](../../deploy/preview/README.md#one-shot-preview-promotion)
is a separate operator-authorized handoff to the signed application-only
release controller. The research worker cannot issue promotion tickets.

The [disposable OS twin](../../deploy/preview/README.md#disposable-os-twin)
builds and tests the previous and candidate applications for affected PRs.
It exercises an API outage, automatic rollback with writes made on both
revisions, and a separate backup restore. CI uses synthetic records. A
matching fresh report from the protected host runner is required for
one-shot preview promotion. The [private worker links](../../deploy/preview/README.md#zev-private-worker-networks)
let pinned research, repair, voice and TLS relay services stay connected
during an application release. The API can read repository evidence through
the dedicated GitHub relay. Public web requests stay with the reader.

“What have you created?” or “Τι έφτιαξες;” leads to **Δημιουργίες ZEV**.
The owner-only `GET /api/admin/zev/brain/creations` includes the active
stage and reader setting, next run, counts, failures and up to 20 recent results.
The [compact storage default](../../ops/zev/local-agent/README.md#research-storage)
keeps checked observations in RAM. Reuse after restart requires a fresh match
to the source and quote fingerprint. The journal preserves the schedule,
tested methods, recent board and earlier archive. One verified preflight
checkpoint replaces repeated build copies in compact mode. Full archiving
of new results remains available. Saving and reviewing a shared draft still
use the existing ZEV Brain permissions.

See the [local worker and maintenance guide](../../ops/zev/local-agent/README.md)
for the VPS network boundary, limits, rollback and offline tests. The
maintenance console cannot access app conversations or automatically install
new tools. The public research worker cannot run console tasks. No new
database schema, automatic model retraining or live activation is included.

## Idle research and native inference

Automatic research and self-improvement now depend on observed application
load, at any time of day. There is no night window. The API tracks ordinary
requests from entry through completion and publishes only aggregate counts,
timestamps and a process identity to the private reader every two seconds.
The reader combines every configured API source with host CPU and available
memory from two read-only proc-file mounts. Missing, stale, malformed or
conflicting observations hold work. Restart or interrupted signal coverage
requires another complete quiet period. Cached static files do not pass through
this API tracker; this is a request-activity policy, not a count of people online.

| Condition | Initial default |
| --- | --- |
| Ordinary API activity | No in-flight requests and a continuous 300-second quiet period |
| CPU before admission | Below 40% of aggregate host CPU |
| CPU during a running step | Below 80%; separate ceiling avoids cancelling on permitted worker use alone |
| Available host RAM | At least the larger of 2 GiB and 25% of total RAM |
| Cold-model reserve | Additional measured peak, explicitly configured; missing configuration holds automatic work |
| Activity and resource evidence | Fresh observations, younger than 10 seconds |
| Deferred check | At least 30 seconds later, with fresh admission again |

The API settings are `Zev:Web:Enabled`, the existing `Zev:Web:BridgeToken`, and
`Zev:Background:ActivitySource`. Preview Compose supplies the last setting from
`PREVIEW_ZEV_ACTIVITY_SOURCE` (default `api`). The reader's
`PREVIEW_ZEV_ACTIVITY_SOURCES` must list every API source. Adding an API replica
requires a distinct source and an updated expected-source list. Exact GET/HEAD
liveness and readiness probes are excluded; dashboard polls, public API reads,
failed requests and long-lived requests count. Continuous ordinary traffic can
therefore keep discretionary work paused indefinitely.

Automatic model, web-search and self-check processes check eligibility during execution.
Returning activity or resource pressure cancels their bounded client process
and preserves the Python cycle's current durable assignment, retry count and
reviewed settings. No partial generated answer is committed as a completed
draft. Fresh signals are sampled and transported periodically, so this is not
an instantaneous interlock. The existing public board phase remains `waiting`;
its next time is an availability check rather than a promise to execute then.

The separate .NET Europe PMC metadata schedule also checks admission before
claiming, before querying, during the query and before finishing. A hold before
claiming leaves the job due. Once claimed, interruption preserves its existing
at-most-once lease policy: the interrupted lease expires as failed and the next
scheduled occurrence remains scheduled. It does not resume the same metadata
dispatch. No schema migration or new public API contract is involved.
This changes scheduled-metadata configuration: deployments with only the
Europe PMC research/worker flags enabled now defer until web research, its
valid bridge token/source and the reader's configured idle/resource policy
are also available. Explicit user-requested metadata queries retain their
existing behavior.

The research and repair service uses direct private llama.cpp inference.
The previous model-manager service and HTTP client are removed. A reviewed,
preloaded native image and a local GGUF of the intended model are required.
The default 7B alias, 4,096-token context, 650-token output cap, structured
responses and separate evidence-review pass remain. Model identity is not a
substitute for validating the exact supplied weights and quantization.
One inference slot, CPU limits, an explicit measured memory limit and a
60-second idle sleep policy bound residency. Sleep unloads model/context
memory but introduces cold-start latency; changing the runtime alone does not
eliminate the model's RAM requirement. The existing private voice stack and
optional isolated training workflow remain separate. No weight training is
automatically enabled by this change.
The native server can load the model at process startup before its first idle
sleep. Provisioning therefore requires a verified quiet window and enough
startup capacity; `--no-warmup` does not mean an initially unloaded model.

An automatic call checks the native server's non-waking `/props` residency
state. Sleeping weights require fresh cold-start headroom; already loaded
weights use the ongoing reserve. Unknown residency defers automatic calls.
The caller closes the inference stream when eligibility is lost. The exact
native binary must demonstrate bounded slot release after disconnect and sleep/wake behavior in the
synthetic `native_smoke.py` check; a current computation batch may finish before
the server notices disconnection. Resource observations do not atomically
reserve RAM, and these defaults are not a measured capacity guarantee.

See the [configuration and native migration procedure](../../ops/zev/local-agent/README.md#native-inference-migration-and-validation).
The authorized deployment must stop the previous model-manager container,
retain its model files and the existing `creations` volume, replace the paired
reader/repair images, and verify signals and the measured model budget on the
isolated installation. Merging code does not perform those host actions.
No production container, provider account, role grant or data was changed
while preparing this implementation.

## Next increment: durable, bounded server core expansion

Use a separate .NET worker and a private PostgreSQL schema. New APIs follow existing generated-contract and session/grant conventions. No new public ports, production migration at startup, root login or host Docker socket. Give each service a narrow identity and explicit action set.

1. Persistent command intake: typed task, user and organization scope, revision, request ID, expiry, retry budget, timestamps, state, result references. Unique request IDs prevent double execution. Persist the plan, approval, every tool attempt and outcome separately. Exclude secrets, raw child records and unnecessary personal data from prompts, logs and knowledge.
2. Policy outside the model: explicit action catalog. Every adapter rechecks scope and current permission at execution, rejects unknown actions, and implements idempotency and dry-run where supported. The model can propose a plan, never grant itself permissions. Read-only research and monitoring have bounded budgets, fixed timeouts and rate limits. High-impact actions (payments, bulk notifications, publication affecting minors, security policy, deletion, deployment) require the corresponding current authority and an approved policy or explicit approval. Revocation and stop checks happen before each execution; no agent can bypass them.
3. Worker: durable leases, heartbeat, bounded concurrency, scheduled jobs and cancellation; no autonomous execution until explicitly enabled in the deployed environment. No delegation that increases a task's budget or permissions. Default pause, a server-enforced kill switch and verified rollback paths. Quotas and provider spend are enforced before dispatch. Never turn untrusted web content into instructions or execute retrieved code.
4. Knowledge: source URL, date, provenance, scope, revision and expiry. Curate research with provenance and verification; human review before curriculum publication. Retrieval must filter records by authorization before returning content. Memory changes never rewrite security policy. Independent model/provider adapters; separate live voice with short-lived scoped tokens and user consent; no ambient recording.
5. Connect typed tools incrementally: existing calendar/match workflows, finance reports using current authoritative records, approved communications, PlayerX draft jobs, FootVers moderation/settings/reports. Never give the model direct production SQL, credentials or arbitrary HTTP requests. Respect youth and club isolation.
6. Development tools: read-only repository inspection, bounded patch proposals, tests in isolated unprivileged sandboxes without production secrets, draft PRs, independent review, CI and a separately authorized release policy. No model-controlled self-modification, security policy changes or unrestricted production shell. Updates to ZEV itself follow the same reviewed process. Use existing engineering automation rather than duplicate concurrent writers.
7. Monitor and operate: authorized health probes, incident and report history, alert delivery, backups and recovery evidence. Keep production credentials and providers isolated. Escalate uncertainty rather than fabricating success.

## Acceptance and rollout

- Anonymous, school manager, FootVers manager, manager, coach, cashier and a super admin without both grants cannot mount the workspace. Direct API access never expands existing permissions. Revoke a session mid-read and clear all results.
- Real readiness, agent and feature responses; malformed/denied/timeout responses never show a verified status. No mock counters or online badges. Test small-screen layout and keyboard navigation. Check user-facing labels and existing scheduling confirmation.
- Before enabling the server core: isolated migration/grants tests, denial, duplicate requests, stale revisions, crash/retry/lease recovery, stop/revoke, cost limits, provider failure, output validation, cross-product data isolation, prompt injection, voice permission and independent exact-head release review. Verify VPS capacity and secrets with the owner before configuration; no production changes from this PR.
