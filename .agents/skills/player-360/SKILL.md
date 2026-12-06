---
name: player-360
description: Work on the Lefteria FC OS Player 360 roster profile and the public player page. Use when changing an Academy player card, private player profile, or `/player/[id]` page.
---

# Player 360

Player 360 is the Academy roster player workspace. Check the current route and roster return context before editing.

## Required inputs

- The organization. Academy player links use `organization_id=lefteria_fc_academy`.
- The player id, when opening one child.
- Whether the task is the private roster profile or the public `/player/[id]` page.

## Specialists

`frontend-engineer` owns `frontend/src/routes/admin/groups/+page.svelte`, `frontend/src/routes/admin/academy-office/+page.svelte`, and `frontend/src/routes/player/[id]/`. `backend-engineer` owns the profile API and migration. `security-engineer` checks site scope and youth privacy.

## Steps

1. Open an enrolled or approved player from Academy office. The existing links use `data-testid="newly-enrolled-player-360"` and `data-testid="approved-player-360"` and go to `/admin/groups` with `view=players` and `player_id`.
2. Read `docs/implementation/academy-private-player-profiles-2026-11-22.md` before changing the private editor. Official name, kit number, birth date, and guardian identity stay source-of-truth fields unless a reviewed workflow says otherwise.
3. Keep the private portrait out of public media URLs. The documented upload path is the existing sanitizer and private PostgreSQL storage.
4. For the public page, use `frontend/src/lib/public/PublicPersonProfile.svelte`. Do not show Academy youth or an unknown age in the public sitemap. See `docs/implementation/public-seo-parity.md`.
5. Changing groups must not keep a previous player's private panel on screen. The groups page already clears that state when `player_id` changes.

## Testing

- The frontend tests for academy private player profiles and the groups roster, through `npm test` in `frontend/`.
- A denied site manager must not read another site's child. Use the existing PostgreSQL checks under `ops/postgres/` that the integration script already runs. Do not add a new permission model.
- Browser-check the groups route only with synthetic children.

## Acceptance

- The player link opens the requested child and no earlier child.
- A stale private save still conflicts instead of overwriting another staff edit, as the private-profile note describes with HTTP 409.
- Public output does not include a youth portrait or private biography.

## Failure recovery

- If the private profile document and the screen disagree, treat the document's data boundary as the limit and stop for review.
- Do not process a real child's photo. Use a synthetic fixture.
- If a migration would delete existing portraits, stop. The documented recovery refuses silent deletion.
