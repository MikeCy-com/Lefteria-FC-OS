---
name: lefteria-review
description: Accept or reject a Lefteria FC OS change from the diff and evidence. Manual slash command /lefteria-review.
disable-model-invocation: true
icon: shield
color: purple
---

# /lefteria-review

Follow the `release-review` skill. Delegate the decision to `release-reviewer`.

This command does not approve staging or production. Those limits stay in `release-review` and `staging-deployment`.

The text after this command is the change to judge.
