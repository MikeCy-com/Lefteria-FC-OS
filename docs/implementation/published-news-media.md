# Images on existing published news articles

This is separate from the private news draft uploader. Existing article IDs
are immutable and can be up to 128 characters, so the owner key is
`article:` followed by the SHA-256 digest of the original article ID.
Organization scope remains a separate exact key. The `draft:` namespace
cannot satisfy an article image reference.

A new image is staged privately. Only a saved versioned edit of the same
existing published article activates the image. Changing or removing that
image reference makes the previous image private again. The public reader
checks the initialized import state, current canonical article, exact saved
edit URL, owner, lifecycle and actual variant. It does not read private drafts.

This first increment adds owner-scoped SQL functions and trigger validation,
plus a rollback-only PostgreSQL test. It does not add runtime grants,
an upload endpoint, public image delivery integration or UI changes. Subsequent
work must reuse the existing bounded sanitizer, current cookie and credential
authorization, explicit live-article save, and reviewed gateway routes.
No automatic publication or new editor rights; no production deployment.
