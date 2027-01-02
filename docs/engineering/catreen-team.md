# Catreen's persistent team

Catreen is the visible assistant for the existing ZEV engine. Her profile and a named team do not start a separate language model for each person. The first team workflow performs an actual, bounded documentation meeting with a source-backed proposal. It does not simulate a conversation between employees or claim that a proposal changed the deployed application.

## Use the team panel

An administrator who already has technical ZEV access opens `/admin/zev` and finds **Η ομάδα της Catreen**. Create a department, add members or use the suggested four-person group, then save. Names and female/male presentation choices are editable. A presentation choice does not grant authority or supply a second 3D model.

Each meeting needs one enabled manager, researcher, developer and reviewer in the selected department. Choose one shipped topic and Greek or English. Starting a meeting saves its identity and the exact participant/configuration snapshot before the private worker is called. Reloading history only reads the outcome; it never silently repeats the meeting.

The current topics cover Python asynchronous work, ASP.NET background services, PostgreSQL queries, Svelte state, SvelteKit loading, TypeScript types, Unity performance and Greek grammar. The official reference versions come from the existing ZEV curriculum. Department names, staff names and account details are not sent to search or the model. The worker receives only the reviewed topic code and language.

The existing idle-aware background research remains separate. It can keep using available resources under its existing policy. A requested meeting is foreground work: it signals interactive activity, pauses discretionary work, and shares the existing worker's inference admission. The model-free small-host profile cannot run this model meeting and is not silently upgraded or charged for a cloud provider.

## What the roles actually do

| Assignment | Executed operation |
| --- | --- |
| Manager | Validate the fixed topic and prepare the existing source-inventory brief. |
| Researcher | Fetch reviewed official documentation and check source family, version and retrieval time. |
| Developer | Use one model call to produce a compact change proposal with its rationale, test and rollback check. |
| Reviewer | Use a separate model call with fresh review context to compare the proposal with the supplied excerpts. |

Every receipt describes an observed operation. A failed or unexecuted role is shown as such. A review disagreement yields **needs revision**, not a fabricated consensus. A supported result remains a **draft for human review**. The existing reviewed implementation/publication controls still apply; this endpoint has no shell, code-write or deployment capability.

## Resource and storage bounds

- At most eight departments and twenty-four named profiles; one enabled member per role per department.
- At most one reserved meeting globally. Configurations use an expected revision so a stale editor cannot overwrite another administrator's change.
- Eight new meeting identities per UTC day globally. Replaying a known identity never spends another model call.
- Two sequential model calls, no automatic model retry, and a shared 75-second worker deadline. The API's provider deadline is 80 seconds; the browser allows 95 seconds for the request.
- A worker result is at most 24 KiB. Drafts are at most 900 UTF-16 units, evidence 100, four concise stage receipts 160 each, and at most three sources. These bound the payload; database indexes, audit rows and backups add overhead.
- Each administrator can see only their own meeting history. The latest thirty-two full receipts are retained per actor. Old bodies are pruned while durable identities remain to prevent a replay from repeating work.
- Ten thousand meeting identities and ten thousand configuration audit records are lifetime ceilings for this first schema. Reaching a ceiling blocks new writes and requires a separately reviewed retention migration. It does not erase the replay ledger automatically.

## Confirmed, uncertain and unavailable outcomes

`reserved` means the request was durably assigned and no terminal receipt is stored yet. `draft`, `needs_revision` and `failed` are validated worker outcomes. `unconfirmed` means the service could not establish the result, including a transport failure or expired two-minute reservation. It must not be presented as a completed meeting or retried with the same identity.

If the page is hidden or the session changes, the browser cancels its request and stops displaying stale data. That is not proof the server never started. Refresh history after returning. An uncertain request retains its identifier, and the UI blocks accidental resubmission while its state is unresolved. The server independently checks the live session and grants again when saving a result; a late result after expiry or revocation is not installed as a fresh success.

## Deployment and recovery

The source adds migration `20270102130000_ZevTeam`, three authenticated API operations and the matching restricted database grants. Normal migration/provisioning and all required CI gates must complete before a deployment. The API calls the existing private `zev-web:8090` worker at `/meeting`; it is not a public endpoint. The worker's new module is included in its explicit Docker allowlist. No paid provider or second model is added.

The migration adds team-control, configuration-event and meeting tables. Direct web-role table access is revoked; the application uses the reviewed functions. An empty migration can be reversed. Once configuration or meeting history exists, downgrade is intentionally refused so participant snapshots and replay identities cannot be lost. Recover forward with a separately reviewed migration. Existing PostgreSQL backup and restoration procedures still apply; this change does not run them against production.

## Character dependency

The [Catreen character build guide](../../native/playerx-simulator/CatreenREADME.md) records the separate model, rig, animation, Unity export and device acceptance requirements. Team configuration and text/voice conversation remain usable while no approved character manifest exists. A synthetic browser Unity provider proves lifecycle behavior only. It is not a rendered-human test.
