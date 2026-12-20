# Design system

Applies to `frontend/src/**/*.svelte`, `frontend/src/**/*.css`, `docs/parity/design-tokens.md`, `docs/parity/design-diff.md`.

- Use the approved `--lf-*` tokens. Read `frontend/src/lib/public/global-design.css` and `docs/parity/design-tokens.md`. Do not add an arbitrary color, font, or one-off spacing scale.
- Judge visual quality against Juventus and other premium sports platforms: clear hierarchy, strong contrast, large photography, short labels, and an obvious primary action. Do not copy their trademarks, photographs, or assets.
- Keep Greek interface copy. Reuse the public, admin, and mobile components instead of starting a second component set.
- Respect the existing desktop and mobile type sizes, including the 767px token split. Check both widths after a visual change.
- Prefer a working control over extra explanation. Do not remove an action to make a screen look quieter.
- For record action strips, reuse `IconAction.svelte` and `RecordActions.svelte`: existing view/edit/delete stay directly visible; secondary operations stay labelled in the overflow disclosure. Preserve caller authorization, confirmations, native link behavior and disabled states. Give each icon a rendered Greek tooltip and at least a 44px target. Keep form submissions, final confirmations, operational inputs and navigation in their existing workflows. See the [record-actions decision](../decisions/2026-12-20-record-actions.md).
