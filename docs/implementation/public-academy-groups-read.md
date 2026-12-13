# Public academy groups read

Anonymous `GET /api/academy-groups` returns the `academy_groups` array already published by `GET /api/public/academy/navigation`. The handler calls that existing reader. It does not add a table, migration, grant, query, or write.

An empty query is the only successful form. Any query string, including `organization_id`, returns 400 `invalid_filters`. A missing published snapshot returns 503 `public_content_unavailable` and does not insert groups. A ready directory with no public groups returns 200 `[]`. Responses use `Cache-Control: no-store`.

The body is the existing `PublicAcademyGroup` allowlist, in the directory order, with no second cap. `coach_id`, `coach_name`, `max_players`, and `created_at` stay absent. Cookies and bearer tokens cannot change the array. A non-academy session cannot force `[]`. `POST /api/academy-groups` and the group detail, players, and fixtures paths stay unregistered.

This does not port the original unscoped `academy_groups` find or the full `AcademyGroup` model. The preview edge does not forward this path. The matrix row stays `partial`. Do not run `scripts/parity/build_matrices.py` for this row: an exact OpenAPI path would be classified `ported`.

Original reference: MikeCy-com/Lefteria-FC `backend/server.py` `get_academy_groups` at `91eafcc9efd01ad177b4f13a869cd5af7041e5b2`.
