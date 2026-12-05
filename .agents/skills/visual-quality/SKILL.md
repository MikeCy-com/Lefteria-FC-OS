---
name: visual-quality
description: Check and improve Lefteria FC OS visual quality using the approved design tokens and the rendered page. Use when typography, spacing, color, buttons, forms, navigation, or responsive layout is wrong.
---

# Visual quality

## Required inputs

- The route to inspect.
- Desktop and phone viewports. Use a phone width near 390 × 844 when the existing browser notes use that size.
- The role, when the screen is private.

## Specialists

`ui-ux-designer` implements the visual change. `frontend-engineer` keeps the controls working. `qa-engineer` rechecks the rendered page. Do not assign API or schema edits to this skill.

## Steps

1. Open the running route. Note overlap, contrast, cramped spacing, and controls that do not look usable.
2. Change styles through the existing `--lf-*` tokens in `frontend/src/lib/public/global-design.css` and `docs/parity/design-tokens.md`. Do not add an arbitrary color or font.
3. Reuse public, admin, and mobile components. Keep Greek copy.
4. Use Juventus and other premium sports sites only as a quality reference for hierarchy, photography, and short labels. Do not copy their marks or assets.
5. Reload desktop and mobile, including empty and error states that the change touches.

## Testing

- `node frontend/scripts/ui-visual-audit.mjs` for the public and login smoke. It starts its own loopback Vite server and does not target Hostinger.
- `node frontend/scripts/ui-role-visual-audit.mjs` when a role shell changed.
- `node frontend/scripts/compare-reference-screenshots.mjs` when reference images are the subject of the change.
- `npm test` in `frontend/` for the affected component test.

## Acceptance

- The route was seen after the edit on both widths.
- Tokens, not one-off colors, carry the change.
- Existing actions still submit or navigate.

## Failure recovery

- If the audit script cannot find Playwright, install the repository's existing Playwright path. Do not skip the visual check.
- If a token change breaks another route, revert that token and scope the component instead.
- Do not remove a control to clear a layout problem.
