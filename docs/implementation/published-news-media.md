# Images on existing published news articles

This is separate from the private news draft uploader. Existing article IDs
are immutable and can be up to 128 characters, so the owner key is
`article:` followed by the SHA-256 digest of the original article ID.
Organization scope remains a separate exact key. The `draft:` namespace
cannot satisfy an article image reference.

A new image is staged privately via the exact authenticated multipart route
`POST /api/admin/website/news/{id}/media?organization_id=...`. The current
cookie/credential and organization checks, existing news:write capability,
origin guard, shared bounded raster sanitizer and idempotency key apply.
Only the restricted admin runtime receives the owner-specific staging and
private reader grants. The public/mobile role receives a read-only published
projection, not direct registry or private reader privileges.

Only a saved versioned edit of the same existing article activates its image.
Changing or removing that reference makes the previous image private again.
The public reader checks the initialized import state, current canonical
article, exact saved edit URL, owner, lifecycle and actual variant. It does
not read private drafts. The Greek shared picker provides a 1600 × 900
recommendation, local preview, replacement, cancellation, retry and removal.
The editor clearly distinguishes staging from saving the public article.
Existing article IDs, publication dates and editorial permissions are unchanged.

Disposable SQL and authenticated HTTP fixtures cover byte integrity, replay,
scope denial, private staging, version conflict, public replacement/removal,
and public-feed owner isolation. Generated contracts and preview route
inventory are updated; fresh CI is required on the exact head.

No new article publication workflow, automatic orphan deletion, production
deployment or automatic child-image publication is introduced.
