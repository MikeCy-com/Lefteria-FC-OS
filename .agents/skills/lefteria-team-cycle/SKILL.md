---
name: lefteria-team-cycle
description: Coordinate Lefteria FC OS implementation, manager discussion, specialist ownership, handoffs, and exact-head release decisions. Use before a new Lefteria product slice or to resume its scheduled queue.
---

1. Reconcile current GitHub main, oldest open PRs, their exact head and CI, active assignments, and the latest project priority. Leave live work with its owner; monitor an in-progress check without creating a competing implementation.
2. Before new product scope, follow [the team protocol](../../../docs/engineering/team.md). Ask Engineering and Delivery managers to exchange a proposal and challenge, then record explicit positions. Only a scoped GO authorizes assigning the work, and it does not expand user permission.
3. Pick specialists from [.agents/roles](../../roles). Give each writer exact owned paths and one business rule. Apply role-specific rules and the relevant project skills. An idle check can pick up accepted unfinished work from the latest verified commit without repeating the meeting.
4. Require the exact implementation tests, real role/browser evidence if applicable, and separate read-only Release Reviewer acceptance at exact head. Reconcile the current main base and all required checks; use only the authorized merge path. Check main afterwards.
5. Record the decision, branch/PR/head, checks, blocker or next action, and owner. Keep routine checks quiet. Do not activate production, live sends, or other connectors through this skill.
