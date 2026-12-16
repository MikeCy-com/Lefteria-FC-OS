# Focused Player 360 navigation — 16 December 2026

## User correction and decision

When opening Player 360 from the CRM player directory, the surrounding CRM title and directory tabs should disappear. The player name, one horizontal player-section menu, the selected section and one return control should form the workspace. The vertical player navigation introduced in PR #948 is replaced by the horizontal layout the user preferred.

Verified GitHub main baseline: `8b3ff2d3f5e77a2a016c739e97eba9d01a0ee224`. No open PRs were returned at the start. Branch: `feature/player360-focused-navigation`.

Engineering Manager and Delivery & Quality Manager independently inspected the route, child roster, guards and browser journey, exchanged risks directly, and both returned GO. Their resolved concerns were that URL presence alone cannot establish focus, hiding the outer menus must not remount the roster, and existing browser steps must exercise the surviving return control rather than click directory controls that are intentionally absent.

## Ownership

- Parent frontend writer: `frontend/src/routes/admin/groups/+page.svelte` only; accept verified player focus and suppress directory chrome.
- Child frontend/UI writer: `frontend/src/lib/admin/AdminRosterPlayersPanel.svelte` only; report focus and restore horizontal navigation.
- Root QA/director: adapt the existing browser journey, record this decision, coordinate validation and publication.
- Separate read-only Release Reviewer: review the final immutable head and actual evidence; never the writer.

## Behavior

The child reports `{owner, actorId, playerId}` from its verified selected roster record. A null player ID clears focus. Reporting and effect teardown capture their scope and do not subscribe the child to state read inside the parent callback.

The parent accepts focus only for its current actor, organization and permitted mounted player roster, and checks any direct player reference. It hides the CRM heading, CRM navigation, organization selector strip and Teams/Players directory switch while that verified focus is active. The roster mount does not depend on this flag, preserving inline search, group selection and pagination.

Closing the player restores the directory controls. Existing edit guards still reject navigation during saving and ask before discarding dirty profile state. Direct links retain their verified group-return intersection and organization-directory fallback. Failed loads and revoked access clear private focus and retain the existing recovery or denial behavior.

Player sections remain in one horizontal strip above full-width content. Narrow screens scroll this strip without widening the document. A direct-button focus handler brings the focused section fully into view without animation; the keyboard browser check exposed native scrolling leaving the last phone button partially clipped. Every section keeps its original permission condition and click handler. The visible player name labels the focused region; standalone player and section headings are `h1`/`h2`, while the group embedding keeps `h3`/`h4`.

The global admin sidebar, the separate group workspace navigation, APIs, server authorization, schema, profile save semantics and route contracts are unchanged. No hosting deployment belongs to this correction.

## Acceptance

The existing Player 360 browser audit now checks:

- Direct and inline openings remove the outer CRM controls and show exactly one return control.
- The player menu is a horizontal row above full-width content at 1440px and 390px, with local phone scrolling and no document overflow. Keyboard navigation reaches the last section and scrolls it fully into view.
- Inline return preserves search, group filter, applied results and page offset without remounting or refetching the roster.
- Direct return keeps valid group context and rejects unrelated, invisible or malformed group hints.
- Dirty return and section changes can be cancelled; an accepted return restores the directory; a pending save blocks return.
- Failed direct lookup retains recovery navigation and never displays the preceding player.
- Existing 401/403 cleanup, First Team/Academy boundaries, evaluation/document drafts, attendance recovery and scoped learning progress remain covered.

The browser audit runs the real frontend with isolated synthetic API responses. It verifies navigation, rendering and request contracts, not deployed production state. Full frontend tests, Svelte/type check, production build, independent final-head review and GitHub CI are required before merge. The pull request records the completed results and release decision.
