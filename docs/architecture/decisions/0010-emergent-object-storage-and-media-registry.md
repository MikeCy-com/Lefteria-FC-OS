# ADR 0010 — Emergent Object Storage and the OS media registry

- Status: owner-authorized implementation GO; first foundation slice in review
- Date: 2026-12-26
- Base at authorization: 7298f666396e3cc936c6ac8e8a32d61c324ccfcb
- Owner: Malin Petkov, acting as Engineering Manager and Delivery & Quality Manager

## Context

The original Lefteria FC application contains a durable Emergent Object Storage adapter in backend/storage.py, a Mongo upload registry in backend/storage_registry.py, and shared upload delivery in backend/routes/upload_delivery.py. The owner confirms that the original Emergent account and server-side configuration remain available.

The rewrite is ASP.NET Core/.NET 10 with PostgreSQL. It must not copy the original Mongo registry literally, introduce a second provider, or use ephemeral container disk as a silent fallback.

## Decision

1. Port the original provider transport behind the Application IObjectStorage port and a server-only Infrastructure adapter.
2. Keep the existing server-side configuration names EMERGENT_LLM_KEY and INTEGRATION_PROXY_URL compatible. Map them only into server-side .NET options. Never expose or log their values.
3. Use a distinct OS namespace prefix, lefteria-fc-os/uploads/, so the rewrite cannot overwrite original-application objects.
4. Store logical asset ownership, organization, publication lifecycle, idempotency and image-variant metadata in a PostgreSQL-native media schema. Store only opaque IDs and safe derived URLs in future client contracts; provider keys and original filenames remain server-side.
5. The initial migration enables RLS and revokes direct runtime access. Future read/write operations must be narrow, owner-scoped database functions or equally strong server-side repository operations with exact role/organization/record checks. No generic public URL may grant access to private, draft, quarantined or child media.
6. No local or in-memory storage fallback. An unconfigured or unavailable provider fails explicitly. The provider adapter uses one bounded retry for transient failures, refreshes an expired provider key once after an object 404, treats deletion 404 as idempotent success, and maps provider quota (439) separately from configuration/unavailable errors.
7. CI and integration tests use a deterministic fake HTTP handler only. No live Emergent request is made by build/test workflows.

## Visibility and ownership boundaries

The shared public-CMS uploader will later support club identity, website page images, news, sponsors/partners, team and Academy group banners, POS product images, events and gallery. Each caller retains its existing server permission, organization, owner-record, version and publication checks.

These flows are not collapsed into the public library:
- Academy player portraits remain private child media with exact Academy/location grants.
- Drill illustrations remain private and bound to an exact drill version.
- Fan social images/video retain their age, audience, consent, moderation and processed-media lifecycle.
- Fan advertisement creatives remain owner/version-scoped drafts with separate publication.
- App announcement banners remain versioned draft media.
- Training Hub editorial visuals remain quarantined for human review.
- Conversation attachments and Academy/player documents remain private participant/child-scoped records.

## Image-processing contract for the next slice

A separate general raster sanitizer is required; the current avatar sanitizer emits opaque JPEG and is not sufficient for logos. The next processor must decode bounded JPEG/PNG/WebP input, strip EXIF/location/unsafe metadata, honor EXIF orientation, preserve alpha for PNG/WebP, never upscale, cap dimensions and output bytes, and produce responsive variants. SVG is not accepted unless a dedicated sanitizer is separately reviewed.

Recommended source dimensions are advisory and field-specific: logo 1200×1200; avatar 512×512; portrait 800×1000; hero 1920×800; news/training 1600×900; product 1200×1200; gallery 1600×1200; social portrait 1080×1350; story 1080×1920. UI must show actual endpoint file-size and MIME limits as well as the recommendation.

## Failure and recovery

- Never report success before remote object and registry state are both committed.
- Use deterministic asset/object IDs derived from an idempotency request so an ambiguous provider timeout can be reconciled without creating duplicate assets.
- Preserve the original storage key/backend on every object; changing future-write configuration must not redirect existing objects.
- Provider timeout, quota, 4xx configuration, database registry failure and deletion failure are distinct states. Do not silently fall back to local storage.
- A later cleanup/reconciliation worker must operate on exact registry-owned keys, be idempotent and preserve tombstones. It is not part of this foundation migration.

## Explicitly out of scope for this first slice

- No public or private upload HTTP endpoint.
- No frontend upload component or URL-field replacement.
- No real provider connectivity test, credential read, secret rotation, namespace probing or production configuration change.
- No live data migration or import of original objects.
- No public/private child-media lifecycle changes.
- No production deployment or activation.

## Verification required before merge

- Locked .NET Release build and the full exact-head required workflows.
- Fake-provider tests for initialization, upload, download, delete, transient retry, stale-key refresh, quota, unavailable/configuration, invalid key paths and bounded reads.
- PostgreSQL migration/rollback test on a disposable database.
- Runtime permission probe confirms neither mobile nor web-admin runtime can directly access the registry.
- Separate read-only release review of exact PR head.
