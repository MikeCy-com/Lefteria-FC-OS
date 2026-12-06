# Public changelog read

Anonymous `GET /api/changelog` returns the configured `Changelog:Version` and at most 100 `released` or `wip` rows from `public_content.changelog_entries`. `planned` rows stay hidden and do not use a cap slot. Order is `released_at` descending with nulls last, then `created_at` descending, then `id` ascending.

The original Lefteria FC handler at `380b4022f0ab0db95fbc52a8613711160a5037a5` seeds rows on an empty read and returns up to 500. This read does not insert, update, or seed. A missing, empty, or whitespace version returns 503 and no document. An empty table returns `items: []` when a version is configured. There is no compiled `1.7.0` fallback.

Admin changelog writes, `GET /api/admin/system/status`, and the About modal stay unregistered. The runtime role may execute `public_content.read_public_changelog()` only. Rollback drops the function and table when the table is empty. If any row exists, rollback raises `public_changelog_down_refuses_populated_table` and recovery is forward.

No staging or production deploy is part of this slice. History appears only after a later authorized writer adds rows.
