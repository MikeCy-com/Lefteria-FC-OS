# First Team live-status compatibility

`GET /api/live-status` is a dark compatibility route. `FootballLive:PublicReadEnabled` defaults off and is evaluated before accessing the database. Neither the preview nor production edge adds a route. Existing match endpoints and mobile UI remain unchanged.

With the flag enabled in an isolated validation environment, the route reads only the native First Team publication and its currently confirmed live revision. It never uses imported status, dates as a substitute for confirmation, or a stale result. A verified in-progress score has the legacy `live: true` and six fixture fields: `id`, `home_team`, `away_team`, `home_score`, `away_score`, and `team_type`. A verified half-time or terminal state returns only `{"live":false}`. Missing confirmation, expiry, stale changes, scope loss, ambiguity, or malformed state returns a generic 503 without a card. Every response is no-store.

Only the restricted API role can execute the narrow public projection. The owner reader, classifier and live tables remain private to PostgreSQL owner access; the WebAdmin role keeps only its separately authorized operations. The public route cannot change the confirmed live score or official results.

## Before activation

- Verify the real match operator's role and the rendered start, update, half-time, resume and finish workflow. The private WebAdmin slice does not grant Match-day Editor access.
- Prove the consumer clears a formerly live indicator on unavailable or expired coverage. The pinned original mobile `BottomNav.jsx` ignores polling errors and would retain that indicator on a 503.
- Complete isolated release acceptance and separately authorize exposure. Do not equate this route with `/api/live-match` or full matchday parity.
