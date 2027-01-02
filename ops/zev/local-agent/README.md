# ZEV inside Lefteria FC OS

The existing dashboard assistant accepts speech and text. The existing Control Center at `/admin/zev` owns the shared knowledge library. This directory contains the optional public research worker and offline maintenance utilities for that installation. No second user account, UI, public port or remote shell is involved.

For a shared one-core preview VPS, see the [KVM 1 reader](KVM1.md). It can check the installed reader, trace mapped workflows and study official references without starting a second model. The full model-backed workflow below remains the default.

## App workflow

1. Ask ZEV to compare options, diagnose a problem or plan steps. The existing private voice worker handles general questions in English or Greek. Ordinary replies use one model completion. Explicit verification/review requests can use a second pass when the context and response budget allow. A second model pass can still be wrong.
2. Say “Search the web for goalkeeper positioning” or “Ψάξε στο διαδίκτυο για τοποθέτηση τερματοφύλακα”. Check the exact outgoing question on screen. Only confirmation submits it. The separate “Research goalkeeping” command still uses the fixed Europe PMC catalogue.
3. Choose an answer, lesson, quiz, game, training session, drill, improvement proposal or other draft. “Create a quiz about passing” opens the quiz preview directly. The server sends the edited public question, language and optional format to the internal worker. Local SearXNG sends only the question to configured search engines. Websites see the server's outbound IP. No private chat, notes, session information, tool results or audio accompany the search. Filters reject common credentials, addresses and numbers but cannot identify every name or sensitive fact.
4. Read the answer and check the linked sources. The worker reads up to three public HTTPS articles in parallel from the first six results. It keeps search order and fills only the remaining slots. It rejects redirects, nonstandard ports, unsafe addresses and query-dependent sources except the exact reviewed Microsoft documentation version selector described below. It pins the validated public address, preserves TLS hostname checks and uses bounded excerpts. These are source links, not proof of factual correctness. No page can supply new tools, follow-up URLs or instructions.
5. Choose **Prepare knowledge draft** on a result, or **Prepare lesson** on a general private reply. Edit the lesson to remove private details. Confirm saving the shared draft. In **Knowledge library** open the note, check the evidence and mark it reviewed. Only current reviewed notes can be recalled. New drafts expire after 30 days by default. Editing, archiving and expiry use existing Brain rules. The conversation itself stays ephemeral.

## Official coding and Greek references

`tools/documentation.py` is a reviewed source directory used by the real `/research`
path and the existing idle cycle. It routes explicit public subjects to the publishers'
documentation, then verifies each result against an exact host and path. It does not
send pasted code, a conversation, a compiler error or private club memory to search.
The original editable public-question preview and server authorization remain required.

Examples: “Search the web for Python asyncio cancellation”, “Search the web for
ASP NET Core dependency injection”, or “Ψάξε στο διαδίκτυο για ελληνική γραμματική
και ορθογραφία”. Use `ASP NET` in public questions because the existing privacy
filter treats `ASP.NET` as a domain. Normal private chat never searches automatically.

| Subject | Reviewed source | Version policy |
| --- | --- | --- |
| ASP NET Core | Microsoft Learn | `view=aspnetcore-10.0` is fetched and cited intact |
| C# | Microsoft Learn C# guide | Rolling manual; repository SDK 10.0.402 must be checked |
| Svelte / SvelteKit | svelte.dev documentation | Rolling manuals; repository 5.57.2 / 3.7.0 |
| TypeScript | TypeScript Handbook | Rolling manual; project major 6 |
| Python | Python documentation | Explicit 3.12 path |
| PostgreSQL / SQL | PostgreSQL manual | Explicit 18 path |
| Unity | Unity Engine manual | Explicit 6000.3 path, matching ProjectVersion.txt family |
| JavaScript / HTML / CSS / browser APIs | MDN Web Docs | Rolling web platform reference |
| Greek grammar / spelling / punctuation | Greek school grammar on ebooks.edu.gr | Published Modern Greek reference |

Version labels describe repository targets, not a verified VPS installation. A
rolling manual can describe newer features; the answer is instructed to require
compatibility checks before applying examples. Wrong-version paths and Microsoft
query values are rejected. An unversioned ASP NET Core result is requested with the
reviewed view, so a newer default page cannot silently be labelled version 10.
If local search fails, the same vetted entry pages can still be fetched. Search
snippets and directory entries never count as supporting evidence by themselves.

The fetched body is still untrusted data. Only a request-local relevant passage
(up to 1,500 characters per source) enters the existing summarizer. Source title,
version and retrieval time accompany that evidence. Missing evidence still fails
closed. No new tool dispatcher, embedding model, vector database or model weights
are introduced. This is retrieval and evaluated application memory, not pretraining.

The expendable SQLite cache is `/tmp/zev-official-docs-v1.sqlite3` inside the reader.
It stores only canonical official URLs, catalog revision, fetch time and at most
10,000 characters of fetched text: 24 entries, six-hour TTL, 1 MiB database cap and
a bounded rollback journal. The cache uses the reader's existing 24 MiB temporary
mount and memory limit; it is not additional provisioned memory. A cache miss,
expiry, version change, full disk or unavailable cache cannot authorize a query,
turn stale content into evidence, or disable a live bounded read. User questions,
answers, code, recordings and sessions are never cache keys or rows.

The idle curriculum now also rotates through these fixed public coding and Greek
topics. It uses the same admission, cancellation, source review, compact receipt
and bounded result board as other research. The behavior revision hashes the
catalog, cache and router so old evaluation results cannot silently carry over.
Source evidence and proposals remain reviewable. The shared knowledge editor's
existing no-query URL rule is unchanged: a Microsoft view link stays available in
the cited result/automatic research receipt but is not silently stripped into a
different version to manufacture a shareable knowledge draft.

Run the network-free acceptance suite with the pinned requirements:

```bash
PYTEST_DISABLE_PLUGIN_AUTOLOAD=1 python -B -m pytest -q -p no:cacheprovider tests
```

The synthetic repeated bridge request proves a public manual fetch can be reused
while the search itself remains separately bounded. It does not measure internet
latency, local model quality or a deployed server's CPU/RAM. A deployment still
needs actual pinned-image/model checks and representative Greek speech evaluation.

## Research while the server is idle

With both web research and the installation cycle enabled, the reader can work without an open browser or user prompt, but automatic research and self-improvement must first pass the shared idle/resource policy. There is no night window: work may run at any hour after ordinary app traffic has been quiet for the configured grace period and the server has sufficient CPU and memory headroom. It works on one step at a time. New user traffic, pressure, or stale/missing observations pause automatic work. Explicit user requests keep their existing availability and authorization.

1. Before testing a new reader build, ZEV creates an integrity-checked SQLite checkpoint. It inspects the installed `agent/brain.py`. If it still samples only the beginning of each article, it builds a two-file patch and runs three tests on a disposable copy. The board shows the SHA-256 of the original file. An integrated fix is retested without another patch. The test process receives no database credentials, bridge token, public articles or model code.
2. ZEV checks the packaged passage selector against late, early, short, absent and Greek matches at both excerpt lengths. After passing, it activates this setting for interactive research and automatic drafting in a single transaction. Only the shipped opening and focused methods are eligible. An unrecognized build falls back to the opening. The running source stays read-only. Review a proposed diff, compare the original digest and use ordinary code review for any application release.
3. ZEV rotates through an installed worker function, a product review and an editorial draft. A full rotation covers Lefteria FC OS, PlayerX and FootVers across public SEO, admin marketing workflows, mobile web performance and native startup. Nine static page and API checks identify missing links in the installed map. They cannot establish live uptime. Article drafts contain a headline, a paragraph and a separate editorial check. Search engines receive only a preset public topic. ZEV then studies one football theme through a lesson, three-question quiz with answers, game, timed training session and drill. Each gets its own search. Twelve themes rotate. Automatic material is in English. Interactive requests can use other public topics in English and Greek.
4. A separate local model call checks each draft for support and consistency without seeing any earlier lesson. A matching phrase in a current article is required. Missing evidence or conflict causes a new public search on the same task with fixed additional wording. The fallback uses opening passages. After one unsuccessful follow-up ZEV moves on and revisits that original question in the next round. Network and service failures back off. The checked observation for each topic can inform later drafts for 30 days. It is never a search query, command or substitute for fresh evidence. Two calls to the same model can share errors. Check suitability and accuracy before use.
5. If the fallback finds verified evidence in an opening passage that the focused selector missed on that same page, ZEV reverts to the opening method and blocks the failed version from automatic reactivation. An outage alone never changes the setting. The board shows the active method, activations, rollbacks, archived results, reuse count, current stage, failures and next step. Ask “What have you created?” or open **Δημιουργίες ZEV** at `/admin/zev#zev-creations-title`.
6. The OS automatically shows relevant reviewed club guidance alongside interactive drafts. The existing library checks permission and the dashboard filters expired entries. Private guidance is separate from public citations and stays out of research requests. The autonomous worker has no access to the private club database. Shared library approval, calendar edits, public publishing and application deployment keep their existing controls.

### Local research team

The architect links the module catalogue, routes, typed calls, OpenAPI operations, endpoint files, migration tables and declared relationships. From this directory use `python -B -m agent.os_map --write` after a structural change, review the inventory diff and run `python -B -m agent.os_map --check`. CI checks the map against tracked files. The installed reader loads only the packaged map. Dynamic calls and tables, missing links and planned features need investigation. This inventory cannot prove that a workflow works or that a feature is missing.

The rewrite build compares the exact table names and directed foreign-key pairs with a freshly migrated disposable PostgreSQL database using the read-only query in `tests/catalog.sql`. It excludes the EF migration history table. Only structural identifiers are compared. The worker has no database connection.

The architect rotates through modules and passes a small local brief to the developer. It includes review leads and symptoms from up to 32 worker steps. A step lasting at least 30 seconds counts as slow. The researcher alone calls public search. The developer proposes a measurable, reversible change. The football coach handles practice material. The tester checks the final draft in a fresh conversation, with no tool access, author history or private map. These roles share one local model and can share mistakes. Code proposals still require the isolated tests and reviewed merge.

The focused reader fits a five-weight passage scorer from independently checked quotes on long public pages. It keeps numeric scores and up to 96 sets of fingerprints. URLs have fixed training or evaluation assignments. After at least six training examples it freezes a candidate, then compares it against both the packaged and currently active selectors on four held-out sources at 1,100 and 1,500 characters. It must gain hits against both, lose none, stay inside the excerpt budget and pass the fixed controls. A confirmed regression withdraws learned weights for the build. The opening fallback remains available. Changing the reader build resets the scores. The owner panel reports the last comparison and recent step outcomes. Evidence retrieval and worker timings measure specific behavior. They cannot establish general intelligence or factual accuracy.

The [optional offline language-model trainer](../training/README.md) can also fit a Qwen2.5 adapter candidate using approved public research from the local maintenance console. It runs outside the worker with no access to the release controller. The live language model stays unchanged.

### Learning from failures

Every second round also exercises the local task planner with simulated writes. When the planner stops at a rejected answer, ZEV builds a second two-file patch. It changes only the answer and review steps so one correction can use the original observations without executing a tool again. ZEV runs three regression tests in a temporary directory, including repeated rejection. Only a passing proposal appears on the board. The two self-checks cover specific known opportunities. They do not execute Python supplied by a model or website. The planner change takes effect after a reviewed merge and installation. This planner belongs to local maintenance tasks, separate from the dashboard's private voice model.

Automatic drafting can recover from a repeated quiz question, inconsistent phase durations or excessive length. ZEV uses a different, shipped instruction for one new attempt against the same material. A correction counts only after full validation and another evidence check. Success on two distinct topics activates that instruction for that format, including interactive drafts. Interactive inputs never train the worker. A new structural failure withdraws the method, tries the original instructions once and blocks the failed method for that build. A change to the checked source or configured model name clears the active methods. The board distinguishes verified corrections, active methods and withdrawals from reader settings. These are behavioral changes, with no weight updates.

### Pacing and recovery

Run one reader per installation. Set `PREVIEW_ZEV_RESEARCH_INTERVAL_SECONDS` on the worker to 15–3600 seconds, default 60. This is the delay after an attempt; it never bypasses idle admission. Each round permits six automatic searches plus one retry per failed stage, separate from the interactive budget. A resource deferral preserves the current assignment and does not count as a failed draft or consume another stage. Deferred work is checked again after at least 30 seconds; it must still satisfy fresh activity and resource observations before resuming. Stop the worker to pause immediately. Setting `PREVIEW_ZEV_PUBLIC_CYCLE=false` and recreating it pauses automatic work and hides the board while preserving the volume.

The API publishes a recent, authenticated aggregate of in-flight ordinary requests and the time since that traffic was last busy. Set `PREVIEW_ZEV_ACTIVITY_SOURCE` on each API; `PREVIEW_ZEV_ACTIVITY_SOURCES` on the reader lists every expected API instance ID (both single-instance preview defaults are `api`). Missing, stale, conflicting or incomplete coverage holds automatic work. Configure distinct source IDs and all expected instances before scaling the API. This measures observed request activity, not the number of people logged in. Exact GET/HEAD liveness and readiness probes are excluded. The narrowly scoped, authenticated activity-cache observation described below can downgrade its provisional request lease; ordinary admin refreshes, public API reads and failed requests still restart the quiet period. The workload signal itself does not keep the app artificially busy. The reader also reads host CPU and available-memory counters through the two narrow read-only `/proc` mounts; its own container memory is not a substitute for host headroom.

### Observed activity, targeted checks and external review

`GET /api/admin/zev/activity` is the version-1 compact observation contract. It
requires the existing current owner session, both organization scopes and ZEV
permissions, rejects query parameters, and returns `private, no-store`. It reads
only an in-process cache. It never loads a model, searches, enqueues a task, reads
the full creation journal, or approves an update. Session-scoped engineering and
release rows are not placed in this process-wide cache.

The reader attaches an optional snapshot to its existing authenticated
`POST /activity` acknowledgement, which the API already sends every two seconds.
Snapshots are limited to 8,192 bytes at the API boundary. Only fixed stage, check
and pause labels, opaque operation/proposal IDs, timestamps and source
fingerprints cross this boundary. No prompts, source text, patch contents,
private records, model rationale or hidden reasoning are returned. The Python
projection updates at actual reservation, verification, test completion,
committed-proposal and deferral boundaries; observation itself does no work.

`source_id` identifies this reader process and changes after restart. `revision`
changes only when the projected state changes. Identical heartbeats update
`source_observed_at` without manufacturing events. The API reports `fresh` for
less than ten seconds, `stale` for the retained older observation, and
`unavailable` or `off` when no applicable observation can be trusted. Missing,
malformed or oversized optional metadata invalidates the activity view without
authorizing background work or changing the existing admission protocol. The
UI shows last-observed state; polling can miss intermediate transitions. During
active stages, `next_run` is a recovery deadline, not the next scheduled task.

Only the exact server-tagged GET can use a provisional observation lease.
Authentication and scope checks count as active requests. After the cached
endpoint validates the session, it downgrades that lease without restarting the
quiet timer. Rejection, failure, cancellation and unverified requests count as
ordinary activity. No old quiet timestamp is restored over concurrent real
traffic. A sample taken during authentication can briefly pause work, but
successful passive polls do not restart the 300-second quiet period. Full
canonical boards keep initial/manual reads and local freshness/expiry clocks;
their reads retain normal activity accounting.

The code receipt names exactly the packaged checks that completed successfully:
`reader_excerpt` covers the excerpt selection used by `brain.summarize`,
`answer_verification` covers the bounded correction workflow in `brain.solve`,
and `retrieval_controls` covers the fixed retrieval controls. Checks may run on
current **or proposed** source copies. `passed` means these targeted checks ran;
it is neither full repository CI nor proof that a proposed fix is installed.
An interrupted or unconfirmed check is not a pass. The source fingerprint is the
existing installed worker source-bundle/model-configuration fingerprint, with
the observation module included; it is not a Git commit or an all-files audit.

`proposal_id` identifies a committed code creation whose patch can be reviewed
in the existing creations panel. Its `proposal_source_sha256` identifies the
patch's source basis. `external_review_required` never means release approval
or installation. Code changes still need human review/merge and the existing
publication/release confirmations. The four installed-function research
inspections and the fixed documentation curriculum remain bounded coverage,
not continuous inspection of every file or model-weight training.

| Worker setting | Default | Meaning |
| --- | --- | --- |
| `ZEV_BACKGROUND_QUIET_SECONDS` | `300` | Sustained app quiet period before starting automatic work. |
| `ZEV_BACKGROUND_MAX_SIGNAL_AGE_SECONDS` | `10` | Maximum age of required activity/resource evidence. |
| `ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_MB` | `2048` | Host memory reserve, in MiB, that automatic work must preserve. |
| `ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_PERCENT` | `25` | Additional proportional reserve; the larger memory requirement applies. |
| `ZEV_BACKGROUND_START_RESERVE_MB` | Empty | Measured additional cold-model peak in MiB. Empty or invalid means automatic work defers; manual work remains available. |
| `ZEV_BACKGROUND_MAX_CPU_PERCENT` | `40` | CPU ceiling before starting a new automatic stage. |
| `ZEV_BACKGROUND_RUNNING_MAX_CPU_PERCENT` | `80` | CPU ceiling while a stage is already running. |
| `ZEV_BACKGROUND_RETRY_SECONDS` | `30` | Minimum delay before reconsidering deferred work. |

Admission adds the measured startup reserve to the normal host reserve, so a cold model cannot be authorized merely because its own weights are not resident yet. Ongoing checks retain the normal reserve and use the separate running CPU ceiling to avoid cancelling every job because of its own permitted CPU use. Every expensive stage rechecks admission, and native inference, web-search and self-check clients have cancellation checkpoints. Preserve existing journal reservations and reviewed-release controls when deferring. These configured thresholds are conservative starting settings, not measured capacity claims.

The separate Europe PMC scheduled metadata worker also uses this admission endpoint. Its existing research/worker flags alone are no longer sufficient: the API needs web research enabled, its valid bridge token and activity source, and a reachable reader with configured capacity and fresh signals. Explicit metadata queries retain their existing behavior. A hold before claiming leaves a scheduled query due; an interrupted claimed query follows the existing at-most-once lease expiry and next-occurrence policy, rather than resuming that dispatch.

Keep the private `creations` volume mounted at `/opt/zev/proposals` on a local filesystem supporting SQLite locking and hard links. The first run imports all results still in legacy `cycle.json` into `cycle.sqlite3` and leaves the original intact. The worker keeps the queue, reservations, reader settings, tested writing methods and counters across restarts. It retains up to 20 complete recent results within 128 KiB of serialized board data, including the current patch when available. This limit applies to the board alone. Save important results in the OS library or download code proposals before they rotate out.

### Research storage

The worker setting `PREVIEW_ZEV_RESEARCH_STORAGE` defaults to `compact` on upgrade as well as on first install. Set it in the reader Compose environment. The two options are as follows.

- **compact** keeps the last verified public quote per topic in process memory for up to 30 days. The current rotation has twelve football, twelve engineering/reference topics (including eight new curriculum entries) and eight review or editorial topics. RAM is populated only after a successful commit. A small receipt stores the date, character count and SHA-256 of the source URL and quote. After a restart a receipt can identify the exact phrase in a current excerpt at the same URL. No extra search or durable article archive is needed; official documents can use the bounded temporary cache described above. A different, missing or expired match gives the writer no prior quote. A separate local review still checks the new draft. Draft text and citations remain on the rotating board. New results do not accumulate in the permanent archive.
- **archive** keeps the earlier behavior for new work. It retains verified quotes and appends each distinct new creation to the archive. A repeated ID keeps its original archived record. Changing back to this mode does not backfill drafts produced under compact retention. Older versions of the worker may archive the entire recent board when rolled back. Stop the previous reader before switching builds or modes.

Neither option removes previous archived drafts, legacy observations, per-build backups or approved club knowledge. Compact mode limits future growth. SQLite still writes reservations and results and may retain allocated pages. A volume already short of space needs operator attention before an upgrade. Do not remove the volume to free space.

For a read-only report, run `python -B -m agent.storage /opt/zev/proposals` inside the reader. The JSON shows the last committed mode, archived and recent counts, the count of older persisted observations, the journal, sidecar, checkpoint and legacy sizes, and available filesystem bytes. Sizes are logical file lengths at inspection time. They exclude unrelated files, model weights, temporary work directories, Docker layers and the private maintenance console. A missing, unsafe, WAL-mode or damaged journal returns a generic error. The report never initializes or repairs storage.

A reservation commits before dispatch. Revision checks reject stale writers. Interrupted reservations expire after five minutes, then a delayed retry or the next step can proceed. A failed write cannot commit a partial profile change or replace a stored result. A damaged or full journal blocks automatic work. The .cycle-initialized marker and build checkpoints prevent a missing database from being silently replaced by the legacy JSON. If the entire volume is replaced with an empty one, the worker cannot distinguish that from first use. Check the volume identity before startup. Free space by provisioning storage, never by deleting the volume. There is no automatic archive pruning.

- For a read-only JSON Lines history export run `python -m agent.journal /opt/zev/proposals` from the worker package with output directed to a private file. The export only contains archived results.
- Before testing a new reader build, compact mode writes a full copy in a temporary directory, verifies its integrity and revision, then atomically replaces `before-compact.sqlite3`. It checks that every archived record can be exported and that the previous archive is an unchanged prefix of the new one. Leave space for another full copy during the swap. An invalid existing checkpoint or a newer revision blocks replacement. Archive mode keeps `before-<reader-version>.sqlite3` per build. Neither checkpoint protects against later changes or disk loss. Keep independent backups. Make a consistent copy with SQLite's backup API and verify `PRAGMA integrity_check`, the scheduler revision and archive count on a separate volume.
- Rehearse on disposable data with `python -m pytest -q tests/test_journal.py tests/test_cycle.py`. Stop readers before recovery. Preserve the current volume, restore a verified backup into a **different** private volume as `cycle.sqlite3`, check the export and compare revisions and counts. Reconcile any newer records before switching volumes. No automatic restore, deletion, database migration on club PostgreSQL or deployment to a live VPS occurs.

## Local repairs for the OS engineering queue

The existing OS Engineering panel can submit a bounded failing compiler location to the local model. Configure a separate random `PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN` of 32–128 ASCII letters, digits, hyphens or underscores on the API and worker. Never reuse the reader token. The optional `repair` Compose profile starts `zev-code` from the reviewed image with no search network, proposal volume or source checkout. It listens on its own private repair link. Only the API sees the GitHub credential. A second local model call checks a proposed replacement against the same compiler evidence. An uncertain review returns no replacement. The API checks the source, permissions and current failure again. The local path has no cloud fallback.

Only configure this on a host with independently reviewed read-only GitHub access. The API needs the existing repository-scoped read token in `PREVIEW_ZEV_ENGINEERING_TOKEN` and explicit engineering, source, diagnostics and repair switches in [the preview example](../../../deploy/preview/.env.example). Enable cycles separately if the queue and grants are installed. Use the dedicated `ops/zev/github` TLS relay and set `PREVIEW_ZEV_GITHUB_RELAY=true` on the API after verifying its fixed destination. Keep the API on internal networks. Runner credentials and release authority stay separate. Keep the existing source policy, isolated runner and draft review. An eligible compiler fix covers one location in C#, TypeScript or Svelte. Authorization, credentials, payments, schemas, ZEV and other protected paths remain excluded.

Follow the [worker network procedure](../../../deploy/preview/README.md#zev-private-worker-networks). Give the reader and repair services separate links and pin each attached worker before enabling release checks. Keep the existing `lf-zev-research-local_creations` volume. Never detach workers during a release or grant them access to Docker or the release directory.

## VPS preview configuration

Only a Super Admin with wildcard permissions and both organization grants can request interactive research and read the private board. The bridge has a separate operator-provisioned random token, no database access and no CLI, scratch directory or learning dataset mounted. Its internal endpoints are `POST /research`, `GET /creations`, `POST /activity` and `GET /eligibility`; all require that bridge token. Activity contains aggregate request counts and timestamps, never identities or request contents. A single API process allows one active interactive search, four per actor and twelve overall in a rolling day. Failed attempts count. Duplicate request IDs are refused in that window. Restarts clear counters and replicas count separately. Interactive searches never retry automatically.

No services start by installing this code. Before enabling on an authorized preview host:

- Verify CPU, memory, model licenses and storage. Stage a reviewed local GGUF of the intended model and quantization. `ZEV_LOCAL_MODEL` is its fixed native-server alias: `qwen2.5:3b`, `qwen2.5-coder:7b` (default) or `qwen2.5-coder:14b`. It does not download or select weights; `ZEV_LLAMA_MODEL_FILE` selects the exact file. Preserve the existing model quality unless a separate comparison justifies a change. The direct llama.cpp service is on the internal inference network only and runs offline. The existing private speech worker keeps its separate model. Leave all pre-existing external AI configuration disabled.
- Set `ZEV_LLAMA_IMAGE` to a reviewed, preloaded immutable `@sha256:` server image supporting schema-constrained streaming, `--cache-ram` and `--sleep-idle-seconds`; verify its version and help before enabling it. Set `ZEV_LLAMA_MODEL_FILE` to the absolute, readable GGUF file and `ZEV_LLAMA_MEMORY_LIMIT` to a measured model/context budget that leaves the host reserve intact. Its equal memory/swap limits prevent this worker from adding swap pressure. CPU defaults to one core, one generation thread and one prompt thread. The server has one slot, a 4,096-token context and no additional RAM prompt cache. Idle sleep defaults to 60 seconds and unloads model/context memory; a new request has cold-start latency. `--no-warmup` alone is not model unloading. No model file or native image is fetched at startup.
- Set `ZEV_SEARXNG_IMAGE` to its reviewed, preloaded digest and `ZEV_SEARXNG_CONFIG` to a private provisioned settings directory. Enable JSON in [SearXNG search formats](https://docs.searxng.org/dev/search_api.html), restrict engines to conventional public search, disable query logging, use a unique server secret and listen on the container network at port 8080. No cloud AI engine or extension is required.
- Set the same dedicated `PREVIEW_ZEV_WEB_BRIDGE_TOKEN` in the preview API and worker environments. Use 32–128 random ASCII letters, digits, underscores or hyphens. Keep values out of the repo. Use the dedicated internal `lefteria-os-preview_zev_reader` network. Build the worker image from this folder with `docker build -t lf-zev-reader:v1 .` and validate with `docker compose config -q`. Only through the authorized preview procedure enable `PREVIEW_ZEV_WEB_ENABLED=true` in **both** the API and worker environments and start the services. The automatic cycle is enabled by default but cannot start until its configured idle/resource requirements are met. To allow only on-demand searches, set `PREVIEW_ZEV_PUBLIC_CYCLE=false` and recreate the reader. Changing just the API is not an immediate worker stop. Regenerate the preview edge from the new contract. Update the API before the reader and verify authenticated workload observations from every expected instance. Stop the old reader before starting its replacement to prevent two journal writers.
- No ports are published here. The reader and SearXNG need outbound internet. Restrict outbound access with host network policy, including denial of private destinations and instance metadata. For VPN-only use, enforce inbound access at the existing OS edge or firewall, route research DNS and egress through the approved tunnel and test denial with the tunnel down. Container isolation alone cannot guarantee VPN routing. Do not expose native inference, SearXNG or the reader publicly.
- Test an authorized and denied account, cancel, expiry, an empty result, unreachable search, a delayed answer and a reviewed draft in an isolated installation first. Disable the API flag and stop the optional workers to roll back. Reviewed knowledge stays in the existing private database.

## Offline maintenance and testing

These utilities are for an administrator in a dedicated local Git checkout, never accessible via web requests. They cannot read OS conversations or the club database. Use Python 3.11+ in a private environment with Git and `python -m pip install -r requirements.txt`. Run `python -m pytest -q` here for offline fixtures. No live search, model, customer data or deployment is used in those tests.

The console uses a separately provisioned native llama.cpp server at `localhost:8080` with the same model alias, context limit and idle policy, plus local SearXNG at `localhost:8888`. Use a private, single-operator working directory outside any synchronized or shared location. Keep private information out of examples. Enter `python main.py` for the loop, or pass a command directly.

### Native inference migration and validation

The research and repair paths now call the fixed private `/v1/chat/completions` endpoint directly using `requests`; they do not use a cloud SDK. The native server constrains JSON to the existing schemas. The client assembles a bounded SSE response, accepts only a complete `stop` followed by `[DONE]`, and rejects redirects, tools, oversized content and partial output. The 650-token output cap and separate draft/review passes remain. Automatic calls use one short-lived HTTP client child, not another language model: the parent checks the shared admission policy every 250 milliseconds and closes that child's stream when work must defer. The child first queries the fixed native `/props` endpoint, which does not wake the model. A verified sleeping model needs a fresh startup-reserve check before generation; an already loaded model uses the ongoing reserve so draft and review do not count its weights twice. Unknown, unsupported or slow residency observations defer automatic calls. Explicit requests do not require this probe. Resource samples are not an atomic host-memory reservation; the native container limit still applies. The native server can finish its current computation batch before observing the disconnect. Never claim immediate compute cancellation from a client-only test.

For an existing installation, stop the old reader and repair worker before changing the inference service. Explicitly stop and remove the previous model-manager **container** during the authorized migration so it cannot remain resident alongside the native server. Do not delete its model directory or the `creations` volume. Preserve the reviewed GGUF model, its provenance and exact quantization. Provision the new image and model file, update the reader/repair image together, validate Compose, and run the native smoke below on an isolated installation before enabling automatic work. Start the native service during a verified quiet/capacity window: it may load the model at process startup before its first idle sleep. Merely merging this code does not replace a running container or verify a host's resource budget.

The native image's version/help must advertise `--sleep-idle-seconds` and `--cache-ram`; an older binary is not a supported deployment. With no other work using the test inference instance, run `python native_smoke.py` inside the reader image. It uses synthetic text only and checks the structured response, bounded slot release after disconnect, idle sleep and wake-up. Slot release can also result from natural completion; this observation does not prove immediate compute cancellation. Its HTTP destinations are fixed to the internal native service. A failed or inconclusive check blocks that runtime configuration. Record the image digest, GGUF digest, model identity, context size, peak RAM, cold-start and warm latency alongside its result. The ordinary Python tests use safe fakes and do not establish native model quality or throughput.

Official runtime contract: [llama.cpp server documentation](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md). Keep the selected image immutable and check these capabilities against that exact binary. To roll back a source/image change, disable the optional worker and restore its previous verified image/configuration while retaining its private volume. Re-enabling a removed model manager is not an automatic fallback.

| Command | Behavior |
| --- | --- |
| `chat` | Interactive local conversation with no tools. |
| `research <topic>` | Confirm a public search. Save extracted text and a dated local wiki entry. |
| `task <goal>` | Plan up to three steps, execute only registered tools, then review the answer against actual results. |
| `due` | Collect due metrics snapshots that an operator previously confirmed. No host scheduler is installed. |
| `evolve <goal>` | After confirmation, create a local proposal worktree, generate a pure line-processing tool and example, and run isolated pytest. With no goal, try the latest failed task. |
| `review <id>` or `revoke <id>` | Confirm or remove local reuse and inclusion in the local training export. |
| `export` | Rebuild the dataset using only approved successful examples. |

Tasks can read and write bounded scratch documents, run fixed Python or SQLite checks, inspect coarse system metrics, and queue metrics snapshots. Writes require confirmation. Tool results never select another tool. The model cannot install packages, change permissions or submit a shell command. A failed task can have earlier confirmed effects. Inspect them before retrying.

In the private maintenance directory, SQLite holds the authoritative local history and hashed lexical vectors. Markdown files mirror recent outcomes, lessons and tool success counts. Approved examples can inform answers for 30 days. Raw extracts, examples, reports and datasets remain on disk until removed by the operator. Revocation removes an example from future recall and the regenerated dataset. Keep these records private and review retention. The JSONL reasoning field contains a concise outcome rationale. Export is preparation for a separate, human-reviewed training process. No weights are automatically changed.

Proposals can combine trimming, filtering, case folding, deduplication, sorting and comma splitting. Only trusted templates run in the test process. A passing example cannot establish general correctness. Review the printed worktree path, inputs, tests and result, add independent tests, then integrate and register a tool through ordinary code review. No automatic registration, commit, push or merge occurs.
