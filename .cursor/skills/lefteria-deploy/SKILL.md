---
name: lefteria-deploy
description: Check an explicitly authorized Lefteria FC OS staging deployment. Manual slash command /lefteria-deploy.
disable-model-invocation: true
icon: rocket
color: yellow
---

# /lefteria-deploy

Follow the `staging-deployment` skill and `.cursor/rules/deployment.mdc`. The autonomous engineering automation already holds standing authorization for Hostinger staging. A manual run still names the candidate SHA and staging origin. Stop when that authorization is missing for any other caller.

`release-reviewer` must already have accepted the slice. Only then may `devops-engineer` run the authorized staging check. `security-engineer` stops the run when the host identity is ambiguous.

This command does not authorize production, the live domain, or the live database.

The text after this command must supply the candidate SHA and staging origin required by `staging-deployment`.
