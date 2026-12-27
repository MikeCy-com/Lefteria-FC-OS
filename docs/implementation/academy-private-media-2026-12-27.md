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
