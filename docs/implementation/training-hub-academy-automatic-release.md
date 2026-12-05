# Academy Day 7 automatic release

Academy players can opt in to an in-app release of the next approved weekly unit. This is separate from the paid Fan worker and from parent learning. It does not publish materials, send push messages, or opt in any existing learner.

Both the isolated lesson worker's `LEFTERIA_TRAINING_ACADEMY_AUTO_RELEASE_ENABLED` switch and the unseeded/default-false Academy database release flag must be on. The database also requires current scoped Academy Super Admin approval and an explicit preference bound to the current canonical player identity. A worker runs after the independent legacy lesson cycle, bounded to 20 due checks. The mobile API uses capability 5 for Academy and keeps existing Fan capability 4 unchanged.

The prior lesson and grade must be recorded and at least 168 elapsed hours must have passed. The new clock begins at the actual issuance time. The worker does not start a first unit, recover withdrawn material, change categories, or create a parallel legacy track. An existing newer assignment wins the shared learner lock. After a verified legacy cutover, the worker requires the same source identity and a stopped legacy schedule. It verifies all current group scopes, canonical age/position and exact reviewed versions before issuing. No grade or historical completion is modified.

Rollout order: migrate, reconcile the isolated worker/mobile grants, deploy with both flags off, verify synthetic learner paths, and only then consider explicit staged activation. Disable the Academy DB flag first to stop issuance and then turn off the worker switch. Preserve preferences and assignment evidence during forward recovery; rollback refuses to remove a populated preference table.
