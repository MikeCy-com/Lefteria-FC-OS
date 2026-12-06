# Public current season

Anonymous `GET /api/current-season` returns the one current, non-archived season marker in the active, organization-scoped public-sections snapshot. Success is only `{"name":"2026/27"}`, retaining the top-level `response.data?.name` used by the original team screen. Omit `organization_id` for `lefteria_fc`, or supply it exactly once as `lefteria_fc` or `lefteria_fc_academy`. Empty, duplicate or unrecognized selectors return 400 `invalid_organization`. Cookies and bearer tokens cannot alter the chosen owner.

The read uses the published snapshot's readiness rules: a missing pointer or snapshot, an unknown base-public digest, or a mismatch between the advertised and actual document counts is unavailable. The reader projects only authorized snapshot columns and selects season documents for the exact organization. Each must have boolean `is_current` and `is_archived` markers, matching row/JSON ID and organization, and a valid nonblank name. Missing or malformed data, no qualifying row, and ambiguous current markers return generic 503 `public_current_season_unavailable` without `name`. The legacy team screen treats the failure as no label, rather than displaying a guessed season.

This is a read of the imported, published marker; it is not a real-time season authority and does not infer a current season from clock dates, snapshot age, archived seasons, or the latest row. The original invented `2025/26` fallback is not used. No new table, migration, write or grant is added.

Responses are `Cache-Control: no-store`. Preview forwards only the exact anonymous GET path and does not forward credentials for it. No provider, production data, or deployment is needed for the isolated fixture.

Original reference: MikeCy-com/Lefteria-FC `backend/server.py` `get_current_season` at `380b4022f0ab0db95fbc52a8613711160a5037a5`; the Team page already uses the independently published marker and is unchanged.
