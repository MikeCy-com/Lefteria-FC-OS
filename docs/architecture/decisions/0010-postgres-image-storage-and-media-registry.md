# ADR 0010 — PostgreSQL image storage and media registry

- Status: owner-authorized implementation; exact-head verification required
- Date: 2026-12-26
- Owner decision: the rewrite stores its own uploaded files in the Hostinger VPS PostgreSQL database. The previous Emergent transport proposal is superseded, even if its fake-provider CI passed. See issue #1036 and PR #1037 recovery handoff.

## Decision

Store the actual bounded raster bytes in PostgreSQL with their immutable variant metadata, not on an external storage provider, in ephemeral local files or as external URLs. The new logical assets, TOAST-backed bytea variant rows and transactional organization usage ledger are private by default. Byte size and SHA-256 are generated from the stored bytes. No external storage adapter or provider credentials are introduced.

The owner-only staging function atomically creates the asset, all variants and the quota reservation, and only then marks it ready. The organization usage row serializes writes and retries. Replays must match actor, organization, exact owner, request, metadata and bytes. A tombstone removes draft bytes and quota once, while retaining the idempotency identity. The provisional 2 GiB organization ceiling and 10 MiB per variant / 20 MiB per asset limits must be validated against VPS capacity, backup size, performance and intended image usage before operator activation.

This is a storage foundation, not a finished upload API. Neither runtime role receives schema/table/column/function rights. The internal functions recheck active actor and organization grant; they are not user-facing record authorization. A later owner-specific wrapper must verify a live session, current capability, exact record and location scope, publication lifecycle, and re-encoded image contents. Never grant the internal generic functions directly to a runtime role. The storage-level container markers are not a full decoder. The next slice must enforce complete bounded JPEG/PNG/WebP decode, orientation, metadata stripping, transparency and resizing without upscaling; preserve the existing separate avatar, child, fan, announcement, drill, private attachment and Training Hub authorization workflows.

Public delivery and publication remain separate reviewed work. A ready draft is not public; no child or training editorial media is auto-published. Metadata lists must not select payloads. Existing URL inputs remain compatible until scoped form wiring is available.

## Recovery

This replaces an unmerged, disposable-CI-only proposed migration, not an already applied operator migration. Down refuses any stored asset, object, tombstone or nonzero usage. After real use, recover forward or restore from an independently verified encrypted off-host PostgreSQL backup; never drop populated media tables. No production migration, provider call or deployment in this slice.

## Verification

Run the locked build, actual disposable PostgreSQL image-byte/metadata round trip, quota, atomic rollback, duplicate/conflicting retry, denied scope/revocation, tombstone and runtime permission probes. Verify actual media bytes survive a separate database backup and restore before operational activation. Separate exact-head source review remains mandatory. This foundation does not claim that actual Hostinger capacity, restore, endpoints, or UI uploads are already verified.
