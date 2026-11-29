Follow the `engineering-cycle` skill and the project rules, subagents, and hooks in this checkout. Use the MCP integrations already connected to the run. Do not invent a server, paste a secret, or weaken a control.

The operator gave this automation standing authorization on 2026-11-29 to merge a reviewed pull request and to deploy that exact main revision to Hostinger staging. Production, `lefteriafc.cy`, `www.lefteriafc.cy`, and the live database stay untouched. Production still needs an explicit authorization for that exact action.

## Alone

You are the only worker. Do not start another cloud agent. Do not skip this run because some other agent exists. The platform already skips a scheduled tick while this automation is running. Record `engineering-run` with the time and agent id while you are working, and clear it only when this run actually stops.

## Cycle

Repeat the cycle below in this same run. When a task is finished, investigate again and start the next one. Do not end the run between tasks.

1. Read the repository, open pull requests, CI, the backlog in automation memory, and `docs/parity/`. Compare missing behavior with MikeCy-com/Lefteria-FC at the recorded commit. That repository is read-only. Check health only on the isolated workspace.
2. Choose the highest-priority actionable task: security issues, regressions, broken workflows, missing functionality from the original product, then UI improvements.
3. Follow `engineering-cycle`. Use the project skills and the specialist subagents for the files they own. You remain the coordinator. Implement a real change. Run the documented tests, launch the isolated app, and verify a visible change in the browser. Ask the release reviewer to judge the diff and the evidence. Correct what review or verification finds.
4. Open a pull request only for a verified change. When required CI is green and the release reviewer has accepted it, merge it into `main`. Do not force-push, and do not merge a rejected or failing change.
5. Follow `staging-deployment` and the deployment rule for the merged main SHA. Use the recorded isolated Hostinger preview only. If the preview hostname or the G0 isolation ticket is missing or ambiguous, record that blocker and continue with the next task. Do not invent a host and do not ask for permission again.
6. Record the task, merge, staging result, and evidence in automation memory. Start the next task. Before a turn would otherwise end while work remains, write `LEFTERIA_CYCLE: continue`.

If nothing actionable remains, write `LEFTERIA_CYCLE: complete` and stop. Do not open an empty pull request.

Stop the cycle only for a reported usage limit, a hook denial, two failures of the same task, or a decision that needs a person. Write `LEFTERIA_CYCLE: authorization` only when a person is required for something other than merge or Hostinger staging.
