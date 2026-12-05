# Training Hub four-week curriculum preflight

The pilot needs a current weekly approval and lesson review, plus a quiz matching its reviewed fingerprint for each of weeks 1–4, for **every** proposed policy, band, language and position combination. Run the preflight on an isolated, migrated fixture database as its owner. This is a curriculum check, not an enrollment preview. It does not choose a cohort or access a learner record.

Example for a synthetic Greek-language Academy U10 general track (replace all five fixture values with the exact track being checked):

```sh
psql -X -v ON_ERROR_STOP=1 -h 127.0.0.1 -p 54329 -U lefteria_tests -d lefteria_rewrite_identity_tests \
  -v policy=1 -v band=U10 -v locale=el -v position=all -v audience=academy_player \
  -f ops/postgres/hub-training-pilot-readiness-local.sql
```

Check each intended Academy specialization and language separately. For a paid Fan Player curriculum, use `audience=fan_player` and `position=all`; the selected policy must permit Fan enrollment. The preflight does not verify paid entitlement, age evidence or any learner's personal eligibility.

Read the four `unit_number, ready` rows. Any `false` means that tuple is not ready: check the effective policy and requested track in the reviewed curriculum editor, then inspect the affected lesson and quiz. No omitted week, general track, alternative language or older revision may substitute for an unready slot. The probe returns no identifiers, titles, answers, content or learner data. Its temporary helper and row-locking canonical reads are rolled back; it does not change settings, progress, release gates or notifications.

Four true rows prove only exact curriculum coverage in the checked fixture. They are not permission to start a pilot, publish content or deploy. Confirm the full release checks, real reviewed content and scope approval separately before any pilot activation.
