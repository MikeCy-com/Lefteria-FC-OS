# Club crest and stadium media

The existing club-profile editor authorizes settings:write and saves a
versioned public profile edit. Retain that policy. The registry uses the
`club` owner kind and a slot-prefixed hash of the immutable imported
club ID. Crest and stadium images are distinct owners even within the
same organization. A staged upload never updates the public club profile.

The exact WebAdmin multipart route `POST /api/admin/club/media/{slot}?organization_id=...`
accepts only logo or stadium, the existing settings authority, fresh session
and credential validation, origin guard, bounded shared sanitizer and
idempotency key. Only the restricted admin role receives staging and
private-reader grants. Public/mobile runtime reads only the approved projection.

The public reader requires a ready import, the exact saved edit and
the matching slot and variant. Replacing one field leaves the other
unchanged. Removing an edit revokes public access to its managed images.

The existing Greek club controller and shared picker provide direct file
selection, drag-and-drop, previews, replacement, cancellation, retry and
removal; recommend 1200 × 1200 transparent PNG for crest and 1920 × 1080
for stadium. Controller scope binds the request to actor authority, owner,
profile ID, revision, exact field and previous value. The existing profile
save remains the only explicit public edit. Official branding is not
replaced automatically. Public website and mobile consume the existing
safe public projection.

Disposable SQL, authenticated HTTP and controller tests cover slot/owner
isolation, publication, replacement, cancellation, replay and permission
revocation. Fresh CI is required. No production deployment or automatic
orphan deletion.

## Browser verification

The route audit opens `/admin/club` as a synthetic manager at 1440 × 900
and 390 × 844. It checks the description requirement, local previews,
the exact two multipart requests, private previews before the first save
and both images after a versioned save and reload. The `clubMedia` report
records request statuses and the staged and saved screenshots. The browser
fixture runs entirely on loopback. Use the authenticated HTTP suite and
`ops/postgres/club-media-lifecycle-checks.sql` for actual authorization,
storage, publication and withdrawal checks.

## Recovery

For an incorrect image, use the authorized profile editor to replace or
remove that slot and save against the current profile version. Verify the
old public URL no longer returns bytes anonymously and the other slot
still matches the saved profile.

Migration `20261227110000_ClubMediaAccess` refuses downgrade whenever
any club asset exists, including an unpublished draft. Never delete
assets to clear the guard. On an empty disposable database, use the
Rewrite build migration probe to exercise downgrade and reapply. For
populated storage, restore a backup in isolation and test a corrective
forward migration. Compare profile references, variant hashes, storage
usage and migration history against the backup. Reapply the restricted
runtime grants and check the permission probes. Run the lifecycle fixture
in a separate synthetic database with no imported club profiles.
