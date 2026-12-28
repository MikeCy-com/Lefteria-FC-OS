# Academy private media foundation · 27 December 2026

## Scope

This delivery adds direct image selection to the existing Academy staff workspace. It does not publish child photographs or expose private files through the public media API.

- **Group/team photograph:** one versioned private group image, stored in the PostgreSQL media foundation. The Academy group editor uses the shared Greek-branded picker and recommends 1920 × 1080 px.
- **Player portrait:** the existing private Academy player profile continues to store a sanitized JPEG in its private profile table. Its upload control now uses the shared picker and recommends 800 × 1000 px.
- **Coach portrait:** a separate private Academy staff profile stores a sanitized JPEG in PostgreSQL. The coach directory loads it only when the administrator opens the photo panel. It recommends 800 × 1000 px.
- **Public merchandise:** remains a separate public shop-image workflow. It cannot consume private POS or Academy assets.

## Access and storage rules

- Group photographs, player portraits and coach portraits are private. No public image URL, public gallery projection, parent feed, fan feed, public roster image or external hotlink is created.
- Coach photo reads and writes require a current WebAdmin session, the Academy organization grant and academy:write.
- A manager must have current location write authority for every current Academy group assigned to that coach. Shared/multi-location coaches outside that complete scope are denied; Super Admin remains the recovery path.
- Staff and player source records are not modified by photo changes. Photo rows have separate revision numbers and audited staff identities.
- Uploads use the existing bounded raster decoder, strip metadata and store JPEG only. Upload and removal use optimistic revision checks. Private responses are no-store and sandboxed.
- The admin-auth and mobile runtime roles cannot directly query the private photo tables. Only purpose-specific SECURITY DEFINER readers/writers are granted.

## Gallery and publication boundary

The Academy gallery is not enabled for public publication by this delivery. A group photograph is not proof of consent for every child appearing in it. Public youth galleries require, at minimum:

1. verified per-child guardian photo consent for the exact publication purpose and audience;
2. a way to identify every child depicted in each proposed image, including mixed-group photographs;
3. human safeguarding/content review of the actual image;
4. explicit authorized publication after both consent and visual review;
5. immediate withdrawal/revocation handling and private retention/deletion rules.

Until those controls exist, new Academy images remain private to authorized staff. No automatic publication or AI-generated child imagery is enabled.

## Migration recovery

The group and coach migrations allow downgrade only while their storage is
empty. The group guard checks every group photo revision and every
`academy_group` asset, including unselected drafts and replaced images.
The coach guard checks every private profile. Removing a photograph leaves a
revision row, which still blocks downgrade. Each guard locks the affected
tables before checking them and keeps the locks until the transaction ends.

The 170000 installation and the 180000 correction enforce identical coach
territory checks. The correction upgrades earlier installations in place.
On empty storage its downgrade keeps that corrected routine and its grants.
The 170000 downgrade drops the wrappers, so reapply the reviewed runtime
grants after recreating them. Never restore the older authorization body.

Quiesce portrait and group writes before recovery. Use bounded lock and
statement waits. On timeout or deadlock abort the transaction and investigate
before retrying. If any guard refuses a downgrade, stop.
Keep the migration history, private bytes and removal revisions intact. Restore a verified backup into an isolated
environment and rehearse a corrective forward migration. Compare revisions,
asset and variant references, byte hashes, storage usage and migration history
against the backup. Reapply the restricted runtime grants and verify anonymous
and out-of-scope denial before any separately approved rollout.

The disposable WebAdmin integration tests run the recorded migration operations
inside transactions that roll back. They check both intermediate coach
states (after 180000 Down and 170000 Up) and the reapplied correction with
restricted reads and writes, partial grants, inactive sites and cities,
unassigned coaches, Super Admin recovery and private helper permissions.
They verify refusal for retained photos, standalone group drafts and removal
revisions. The tests use synthetic staff and groups.
