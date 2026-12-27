# Private news image uploads — owner-bound integration

The private news workspace and published article editor remain deliberately separate.
The PostgreSQL registry reuses the `news` owner kind with a `draft:` record
prefix, so a private image cannot be mistaken for an imported public article.

The exact WebAdmin multipart route `POST /api/admin/website/news-drafts/{id}/media?organization_id=...`
uses the existing origin guard, fresh cookie and credential checks, bounded shared
JPEG/PNG/WebP sanitizer, idempotency key and owner-specific SQL wrapper. Only the
restricted admin runtime receives EXECUTE on its staging and read functions; the
public/mobile runtime remains restricted to the existing public reader. The
database trigger rejects cross-draft, cross-organization and nonexistent variant
references. A saved draft is required before uploading; upload does not change
its revision or publish the article. Saving the reference uses the existing
versioned draft PUT. The Greek shared picker provides a 1600 × 900 recommendation,
local preview, replacement, cancellation and scoped retry. Persisted managed
image previews use only canonical same-origin URLs.

Disposable SQL and authenticated HTTP fixtures cover byte integrity, replay,
scope denial, revocation, and private/public isolation. Generated contracts and
preview route inventory are updated and must pass fresh CI.

This increment does not change the already-published article editor, create any
publication operation, automatically delete orphan images, or authorize a
production deployment. Do not merge this stacked branch into the CMS branch;
retarget to main after #1042 is merged and reconcile the exact source head.
