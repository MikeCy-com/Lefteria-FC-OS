# Public club read

Anonymous `GET /api/club` returns the `PublicClub` object already published as `club` by `GET /api/public/site`. Omit `organization_id` for `lefteria_fc`, or supply it exactly once as `lefteria_fc` or `lefteria_fc_academy`. Empty, duplicate, or unrecognized selectors return 400 `invalid_organization`. Cookies and bearer tokens cannot change the selected organization.

The handler calls the existing public-site reader and does not add a table, migration, grant, or write. A missing published snapshot returns 503 `public_content_unavailable`. A ready snapshot with no club document returns 404 `not_found` and does not insert a profile. Responses use `Cache-Control: no-store`. `POST /api/club` is not registered.

The body is the existing public allowlist. Bank, VAT, fee, and press fields that may exist on a stored document are not returned. This does not port the original `get_club_profile` insert or the full `ClubProfile` model. The preview edge does not forward this path.

Original reference: MikeCy-com/Lefteria-FC `backend/server.py` `get_club_profile` at `5111f06af5d8b17f855ceed9637caca02db117e2`.
