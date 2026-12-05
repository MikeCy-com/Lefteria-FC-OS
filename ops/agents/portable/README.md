# Standalone project checks

From the repository root:

```sh
python3 -B ops/agents/portable/test_check.py
python3 -B ops/agents/portable/check.py repo
printf '%s\n' 'git status --short' | python3 -B ops/agents/portable/check.py command
printf '%s\n' '.env.example' | python3 -B ops/agents/portable/check.py path
```

The repository check reads prohibited filenames from the Git index and checks working-copy text in active agent guidance, docs, and workflows. Stage removals before relying on its local result. GitHub runs it against the checked-out revision with read-only permissions. Command and path checks are heuristic preflights; they do not execute the command, inspect the candidate file, enforce permissions, or grant authorization. No automatic local hooks or settings are installed.

## Isolated workspace

Use the project's existing infrastructure and release checks, not a local agent launcher. The GitHub Rewrite build provisions its own disposable PostgreSQL fixture; `scripts/workspace/run-integration-tests.sh` is the documented local harness when its isolated prerequisites are available. `backend/server.py` remains the optional same-origin workspace bridge. Its separate dependency list is here for an explicitly prepared local virtualenv. The product API does not depend on it. Use the existing synthetic account fixtures and documented development seed after authorization; no legacy launcher is invoked to install system packages, change trust stores, run daemons, or initialize accounts.
