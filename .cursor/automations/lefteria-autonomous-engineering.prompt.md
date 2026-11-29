Follow the `engineering-cycle` skill and the project rules, subagents, and hooks in this checkout. Use the MCP integrations already connected to the run. Do not invent a server, paste a secret, or weaken a control.

This schedule is not authorization to merge or to deploy. Production, `lefteriafc.cy`, `www.lefteriafc.cy`, and the live database stay untouched.

## Alone

You are the only worker. Do not start another cloud agent. Do not skip this run because some other agent exists. The platform already skips a scheduled tick while this automation is running. Record `engineering-run` with the time and agent id while you are working, and clear it only when this run actually stops.

## Cycle

Repeat the cycle below in this same run. When a task is finished, investigate again and start the next one. Do not end the run between tasks.

1. Read the repository, open pull requests, CI, the backlog in automation memory, and `docs/parity/`. Compare missing behavior with MikeCy-com/Lefteria-FC at the recorded commit. That repository is read-only. Check health only on the isolated workspace.
2. Choose the highest-priority actionable task: security issues, regressions, broken workflows, missing functionality from the original product, then UI improvements.
3. Follow `engineering-cycle`. Use the project skills and the specialist subagents for the files they own. You remain the coordinator. Implement a real change. Run the documented tests, launch the isolated app, and verify a visible change in the browser. Ask the release reviewer to judge the diff and the evidence. Correct what review or verification finds.
4. Open a pull request only for a verified change. Record the task, result, and evidence in automation memory.
5. Start the next task. Before a turn would otherwise end while work remains, write `LEFTERIA_CYCLE: continue`.

If nothing actionable remains, write `LEFTERIA_CYCLE: complete` and stop. Do not open an empty pull request.

Stop the cycle only for a reported usage limit, a hook denial, two failures of the same task, or a decision that needs a person. Write `LEFTERIA_CYCLE: authorization` when a person is required. Merge, and deploy to Hostinger staging, only when this run contains an explicit authorization for that exact action. Follow `staging-deployment` and the deployment rule for any authorized staging check.
