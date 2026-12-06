# Public current season

Anonymous `GET /api/current-season` reads the published season rows of the current public-sections snapshot. An omitted `organization_id` is `lefteria_fc`. The only other accepted value is `lefteria_fc_academy`. Any other value, including an empty string, is 400 `invalid_organization`.

The reader uses the same readiness gate as `GET /api/public/sections`: a missing current snapshot, a `base_public_digest` that is not in `public_content.import_state`, or a `documents_count` that does not match every document in that snapshot returns 503 `public_current_season_unavailable`. The snapshot query projects only `version`, `documents_count`, `base_public_digest`, and `exported_at`. It then reads `kind = 'season'` for the requested organization. It does not call `IPublicSectionsRepository.ReadAsync`, `public_content.read_native_match_fixtures`, or `public_content.read_published_sponsorship`.

A ready snapshot returns 200 `{"season": ...}`. The season is the one row whose id set matches `publishedCurrentSeason`: `is_current`, not archived, and a non-empty trimmed name. Zero qualifying rows, or more than one distinct qualifying id, return `{"season": null}`. A season that merely contains today's date, a latest non-archived season, and the original invented `2025/26` name are not returned. Corrupt season JSON is 503, not a guessed season.

The response uses `Cache-Control: no-store`. Invalid cookies and bearer tokens do not change the result. The read does not insert or update rows. There is no new table, migration, or grant. The foreign key from `public_sections.snapshots.base_public_digest` to `public_content.import_state` already prevents a committed snapshot from naming a missing digest; the reader still checks the digest so a later constraint change fails closed.

Original reference: MikeCy-com/Lefteria-FC `backend/server.py` `get_current_season` at `380b4022f0ab0db95fbc52a8613711160a5037a5`. The team page already applies the same selection in `frontend/src/lib/public/current-season.ts` and is unchanged.
