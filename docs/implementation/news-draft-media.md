# Private news image uploads — first owner-bound increment

The private news workspace and published article editor are deliberately separate.
The PostgreSQL registry reuses the `news` owner kind with a `draft:` record
prefix, so a private image cannot be mistaken for an imported public article.

This increment defines owner-scoped staging, private reading and exact draft
reference validation. It does not grant either application runtime EXECUTE on
the new functions, alter the public media projection, expose an upload route,
or introduce publication. The synthetic owner-only PostgreSQL test is rolled
back and checks the scope and byte-integrity boundary.

The next increment must wire the current cookie/credential check and existing
editorial capabilities, bounded multipart sanitizer, exact restricted function
grants, and reusable picker. A successful upload is a private staging operation;
saving an image reference is not approval or publication. Preserve existing
public article edit behavior and keep private draft images out of public feeds.
Do not merge the stacked branch until the CMS dependency and its checks pass.
