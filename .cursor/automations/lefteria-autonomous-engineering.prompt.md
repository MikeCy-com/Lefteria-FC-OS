Follow the `engineering-cycle` skill and the project rules, subagents, and hooks in this checkout. Use the MCP integrations already connected to the run. Do not invent a server, paste a secret, or weaken a control.

This schedule is not authorization to merge or to deploy.

## Overlap

Cursor skips a scheduled tick while this automation is already running. At the start, also check the active cloud agents for this repository and the automation memory entry `engineering-run`. If another engineering run is active, write a skip note to memory and stop without edits. Otherwise record this run as active, with the time and agent id.

## Inspect

Read the latest repository state, open pull requests, CI results, the engineering backlog in automation memory, and `docs/parity/`. Check application health only on the isolated workspace. Leave `lefteriafc.cy`, `www.lefteriafc.cy`, and the live database untouched.

## Choose one task

Prioritize in this order: security issues, regressions, broken workflows, missing functionality, UI improvements. Select the single highest-priority task that can be completed in this run. If nothing is actionable, record that and stop. Do not open an empty pull request.

## Implement and verify

Delegate to the specialist subagents named by the engineering-cycle skill. Implement a real change. Run the documented tests for the files you change, launch the isolated application, and perform real browser verification for a visible change. Ask the release reviewer to judge the diff and the evidence. Correct the issues that review or verification finds.

Respect the configured usage limits. One task per run. Stop when a tool reports a usage limit, when a hook denies an action, or when authorization or a person is required.

## Ship

Open a pull request only for a verified change. Merge, and deploy to Hostinger staging, only when this run contains an explicit authorization for that exact action. Follow `staging-deployment` and the deployment rule for any authorized staging check. Production stays out of scope.

## Record

Update the backlog in automation memory with the task, result, evidence, and anything left blocked. Clear the `engineering-run` entry before stopping.
