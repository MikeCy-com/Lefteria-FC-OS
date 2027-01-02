# On-demand inference and knowledge storage

## Decision

The shared host runs production and testing together. The continuous KVM 1
reader from #1091 stays independent of inference. Starting a rented GPU or
an additional chat model for routine background jobs would defeat the
resource budget. Keep both off by default. Keep the existing private chat
and speech configuration in place until an isolated trial passes and the
operator approves a separate rollout.

The model-only CPU ceiling is 1.5 billion bytes. The optional overlay rounds
down to 1,499,987,968 bytes. A trial requires more available memory for its
probe and host reserve. Its native server loads at startup, sleeps after 30
idle seconds and reloads for a request. Verify the memory reduction and two
successful wakes before using this overlay. The GPU path is confined to a
separate owner-controlled host and synthetic traffic on loopback. Neither
path provisions a provider account, transfers chat traffic between machines
or trains weights. No Qwen 4 weights or inference results are bundled.

The [operator procedure](../../../ops/zev/private-voice/README.md) covers
resource checks, image and model identities, trial cleanup and rollback.
The [knowledge migration](2027-01-02-zev-note-deduplication.md) prevents
duplicate new notes without giving the reader access to PostgreSQL.

## Review scope

The follow-up branch starts at main `e479c105`. Engineering owned the
private voice trial and documentation. Delivery owned the PostgreSQL
migration, integration checks and recovery note. Both managers agreed to
preserve the existing default services, approval boundary and knowledge
history. The coordinator integrated the two changes for review. The owner
requested a PR and CI only. No merge, migration on a shared database or
activation of the trial is authorized by this change.

Offline checks use synthetic requests and simulated runtime counters. The
Linux integration suite checks the migration in disposable PostgreSQL.
Successful CI alone cannot establish that real weights fit a memory budget,
that a GPU has offloaded all layers or that the production site is unaffected.

## CI schema preparation

The first PR rehearsal stopped at application readiness. The host rehearsal
prepares only the previous 549 migrations. The candidate API requires 550.
Both managers agreed to run the candidate migrator after the previous one
only in the disposable pull request job. The coordinator owns that change.
This happens before runtime grants, the baseline and the synthetic writes.
Both APIs must pass unchanged readiness on that schema. The switch and
rollback still replace application containers only. A failed migration
stops the trial before the switch.

This tests backward compatibility on the prepared schema. It does not roll
back the migration or produce release evidence. The host's `--once` path
still prepares only the previous schema and refuses an incompatible release.

## Optional Astra reviews and disconnection

The owner subsequently requested a connection to Hostinger AI Router and
local reuse after disconnecting it. Engineering and Delivery agreed to keep
the [operator tool](../../../ops/zev/astra/README.md) outside the local reader.
Engineering owns the fixed prompts, catalog and provider adapter. The
coordinator owns the operator ledger, offline handoff, tests and instructions.
The monthly provider cap and a separate lifetime request allowance serve
different purposes. The application cannot issue a paid call.

Only a person with the local evidence can attest a successful regression
for one project, exercise and tested revision. The offline handoff carries
fixed catalog identifiers only. No raw model answer becomes an instruction.
The existing KVM 1 build and documentation checks still run independently.
An authorized synthetic connection test does not authorize applying the
migration, deploying this PR or routing club data to an external service.
