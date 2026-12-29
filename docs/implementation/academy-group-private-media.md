# Academy group photographs — private first

Part of universal image uploads (#1036). Group photographs are separate from the existing public profile banner; an already-published group is not consent to publish photographs of children.

## Implementation
- PostgreSQL stores the bounded, sanitized native image bytes. Exact Academy organization and existing group/location/city authority are checked on each stage, read and save.
- Drafts are previewable only by the staging administrator with current scope. Saving changes the selected asset to private, never public.
- An independent revisioned group-photo slot permits replacement and removal without modifying roster, existing banner, group profile or group publication.
- A saved preview serves only the exact current selected variant. Replaced and removed photos are not delivered by these functions. Stored bytes are retained; cleanup requires a separately reviewed retention policy.
- Only four exact owner-scoped functions are granted to the admin runtime. Neither runtime can access the new table directly; the mobile/public runtime has no access to the private photo functions.
- The admin group editor uses the shared Greek image picker (1920 × 1080 recommendation), multipart sanitizer, private preview, explicit save, cancellation, retry, replacement, removal and optimistic conflict recovery.
- Routes are exact: GET/PUT /api/admin/football/academy-group-profiles/{groupId}/photo and POST /api/admin/football/academy-group-profiles/{groupId}/media with Academy owner. Image bytes use the existing authenticated private fallback of /api/media; no anonymous photo projection is added.

## Verification and release boundary
The owner-only disposable SQL fixture, authenticated HTTP lifecycle checks, route and permission inventories, and frontend regression tests are included. Exact-head build, database, contract and browser verification remain necessary. No real children or images are used by the synthetic checks.

Parent/player access, player and staff photos, galleries and any public Academy photo publication require their own exact scope and consent/revocation evidence. A public group flag must never substitute for guardian permission. No production deployment or automatic public publication. This draft is stacked on the public merchandise media PR; retarget to main after dependencies merge and verify the same dependency tree.
