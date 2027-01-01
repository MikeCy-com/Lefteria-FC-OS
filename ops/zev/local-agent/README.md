# ZEV inside Lefteria FC OS

The existing dashboard assistant accepts speech and text. The existing Control Center at `/admin/zev` owns the shared knowledge library. This directory contains the optional public research worker and offline maintenance utilities for that installation. No second user account, UI, public port or remote shell is involved.

## App workflow

1. Ask ZEV to compare options, diagnose a problem or plan steps. The existing private voice worker handles general questions in English or Greek. It checks complex answers a second time when the response budget allows. A second model pass can still be wrong.
2. Say “Search the web for goalkeeper positioning” or “Ψάξε στο διαδίκτυο για τοποθέτηση τερματοφύλακα”. Check the exact outgoing question on screen. Only confirmation submits it. The separate “Research goalkeeping” command still uses the fixed Europe PMC catalogue.
3. The server sends only the edited public question and language to the internal worker. Local SearXNG sends the question to configured search engines. Websites see the server's outbound IP. No private chat, notes, session information, tool results or audio accompany the search. Filters reject common credentials, addresses and numbers but cannot identify every name or sensitive fact.
4. Read the answer and check the linked sources. The worker takes up to three public HTTPS articles from the first six results. It rejects redirects, nonstandard ports, unsafe addresses and query-dependent sources. It pins the validated public address, preserves TLS hostname checks and uses bounded excerpts. These are source links, not proof of factual correctness. No page can supply new tools, follow-up URLs or instructions.
5. Choose **Prepare knowledge draft** on a result, or **Prepare lesson** on a general private reply. Edit the lesson to remove private details. Confirm saving the shared draft. In **Knowledge library** open the note, check the evidence and mark it reviewed. Only current reviewed notes can be recalled. New drafts expire after 30 days by default. Editing, archiving and expiry use existing Brain rules. The conversation itself stays ephemeral.

## VPS preview configuration

The preview API and the existing signed-in session remain authoritative. Only a Super Admin with wildcard permissions and both organization grants can run research. The bridge has a separate operator-provisioned random token, no database access and no CLI, scratch directory or learning dataset mounted. It accepts only the internal research operation. A single API process allows one active search, four per actor and twelve overall in a rolling day. Failed attempts count. Duplicate request IDs are refused in that window. Restarts clear counters and replicas count separately. There is no automatic retry.

No services start by installing this code. Before enabling on an authorized preview host:

- Verify CPU, memory, model licenses and storage. Use a reviewed local model already present on that VPS. Choose `qwen2.5:3b`, `qwen2.5-coder:7b` (default) or `qwen2.5-coder:14b` via `ZEV_LOCAL_MODEL`. Benchmark locally before choosing. Local Ollama is on an internal network only, with [cloud features disabled](https://docs.ollama.com/faq). The existing private speech worker keeps its own model. Leave all pre-existing external AI configuration disabled for a local-only installation.
- In the private operator environment set `ZEV_OLLAMA_IMAGE` and `ZEV_SEARXNG_IMAGE` to reviewed, preloaded image digests, `ZEV_OLLAMA_MODELS` to the absolute local model directory, and `ZEV_SEARXNG_CONFIG` to a private provisioned settings directory. Enable JSON in [SearXNG search formats](https://docs.searxng.org/dev/search_api.html), restrict engines to conventional public search, disable logging of queries, use a unique server secret and listen on the container network at port 8080. No cloud AI engine or extension is required.
- Set the same dedicated `PREVIEW_ZEV_WEB_BRIDGE_TOKEN` in the preview API and worker environments. Use 32–128 random ASCII letters, digits, underscores or hyphens. Keep values out of the repo. Use a trusted internal `lefteria-os-preview_app` network. Build the worker image from this folder with `docker build -t lf-zev-reader:v1 .` and validate with `docker compose config -q`. Only through the authorized preview procedure start the workers and enable `PREVIEW_ZEV_WEB_ENABLED=true` on the API. The preview edge must be regenerated from the new API contract.
- No ports are published here. The reader and SearXNG need outbound internet. Restrict outbound access with host network policy, including denial of private destinations and instance metadata. For VPN-only use, enforce inbound access at the existing OS edge or firewall, route research DNS and egress through the approved tunnel and test denial with the tunnel down. Container isolation alone cannot guarantee VPN routing. Do not expose Ollama, SearXNG or the reader publicly.
- Test an authorized and denied account, cancel, expiry, an empty result, unreachable search, a delayed answer and a reviewed draft in an isolated installation first. Disable the API flag and stop the optional workers to roll back. Reviewed knowledge stays in the existing private database.

## Offline maintenance and testing

These utilities are for an administrator in a dedicated local Git checkout, never accessible via web requests. They cannot read OS conversations or the club database. Use Python 3.11+ in a private environment with Git and `python -m pip install -r requirements.txt`. Run `python -m pytest -q` here for offline fixtures. No live search, model, customer data or deployment is used in those tests.

The console uses a separately provisioned local-only Ollama at `localhost:11434` and local SearXNG at `localhost:8888`. Use a private, single-operator working directory outside any synchronized or shared location. Keep private information out of examples. Enter `python main.py` for the loop, or pass a command directly.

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
