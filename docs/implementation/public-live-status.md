# Public live status

Anonymous `GET /api/live-status` is the mobile fan poll for a first-team match whose status is exactly `Live`. It reads ready imported `public_sections` fixture rows for `lefteria_fc` only. A ready snapshot with no such fixture returns `{"live": false}`. A qualifying row returns `live: true` and the card `id`, `home_team`, `away_team`, `home_score`, `away_score`, `team_type`. Scores may be null. Order is earliest `match_date`, then `match_time` with nulls first, then `id`.

Academy rows stay dark. That includes `lefteria_fc_academy`, a row with `academy_group_id`, and a `lefteria_fc` row whose `team_type` or `competition` matches `academy|ακαδημ`. `team_type` must be exactly `First Team`. `Half Time` is not live. The response uses `Cache-Control: no-store` and `Pragma: no-cache`.

A missing current snapshot, a snapshot whose digest is not in `public_content.import_state`, a document-count mismatch, or a fixture projection that cannot be read returns 503 `public_live_status_unavailable` and no card. The read does not call `IPublicSectionsRepository.ReadAsync` or `public_content.read_native_match_fixtures`. Native-only scores stay out. There is no new table, migration, or grant.

Original reference: MikeCy-com/Lefteria-FC `backend/server.py` `live_status` at `380b4022f0ab0db95fbc52a8613711160a5037a5`. That handler used `find_one` without a sort. This read adds the earliest-row order already used for public fixture lists.

`/api/live-match` and `MobileShell.svelte` stay unchanged. No staging or production deploy is part of this slice.
