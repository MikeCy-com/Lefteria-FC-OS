# Academy group photographs — private first

Part of universal image uploads (#1036). Group photographs are separate from the existing public profile banner; an already-published group is not consent to publish photographs of children.

## Database foundation
- Exact Academy organization and existing group/location/city authority are checked on each stage, read and save.
- Drafts are previewable only by the staging administrator with current scope. Saving changes the selected asset to private, never public.
- An independent revisioned group-photo slot permits replacement and removal without modifying roster, existing banner, group profile or group publication.
- A saved preview serves only the exact current selected variant. Replaced and removed photos are not delivered by these functions. Stored bytes are retained; cleanup requires a separately reviewed retention policy.
- Runtime roles have no direct access to the table and no EXECUTE grants to the new functions in this foundation. No new HTTP route, client UI, public/mobile projection or production setting.
- The owner-only disposable SQL fixture checks the positive lifecycle and negative authorization, variant, domain, revision, publication and permission boundaries. The normal CI and backup/restore permission checks remain required.

## Next integration
Use the existing bounded raster sanitizer and shared branded direct-upload picker in the Academy group editor, with an explicit private save, cancel/retry and 1920 × 1080 recommendation (group photographs). Add only the exact reviewed admin endpoints, grant allowlists, preview routing, generated contracts and authenticated HTTP/browser checks. Keep the existing public banner independent. Parent/player access, player and staff photos, galleries and any public Academy photo publication require their own exact scope and consent/revocation evidence. A public group flag must never substitute for guardian permission. Do not copy real child data into CI.

This source-only foundation is stacked on the public merchandise media PR. Retarget to main after dependencies merge and verify the same dependency tree. No production deployment or automatic public publication.
