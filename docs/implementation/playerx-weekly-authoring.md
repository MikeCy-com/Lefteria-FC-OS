# PlayerX weekly authoring

Tracks #996, #626 and #947. This is a source change to PR #1074. It does not publish exercises, issue grades or enable a school.

## School workflow

1. Open the school in **PlayerX → Νέο μάθημα**. Create the player material and follow the existing editorial review, classroom topic and age-band approval steps. Tagging a lesson alone does not deliver it.
2. Open **Κουίζ & τεστ**. Choose the learner's week number, topic and position. Write 3–20 questions with four distinct choices, the correct answer and explanatory feedback. Submit for independent review and publish. Staff can prepare later weeks first.
3. In the Academy, a permitted Super Admin uses **Σύνδεση μαθήματος & τεστ → Διαχείριση ύλης** to inspect and approve the precise lesson revision and quiz for the same unit, policy, age, locale and position. The existing review switch, per-learner release rules and assessment waiting periods still apply. The week number is relative to the learner. A scheduled pitch activity never starts an exam.
4. Open **Φάσεις εβδομάδας**. Choose the Monday–Sunday window in Cyprus, a template and **Νέα φάση**. Edit the situation, positions of the markers and ball, three options, correct choice, feedback and guidance for goalkeeper, defender, midfielder and forward. Inspect and submit. Unsubmitted edits are in memory only. Leaving the editor or hiding the tab clears them.
5. A different authorized editor checks the exact submitted version. Publication is a separate action. Confirm that the topic is enabled under **Βιβλιοθήκη & ενεργοποίηση**. Withdraw an incorrect submission and create a fresh version. A withdrawn edition cannot be republished. Current and future dates can be edited. The calendar spans 52 weeks back and 104 ahead.

## Delivery and safety

- An enabled library topic serves the original exercise until its first published calendar week. From that week on, no scheduled publication means no exercise for that topic. There is no automatic fill. The original participation counters still describe version 1 only.
- Each weekly submission reserves one of the 12 familiar topics in its own school. Editing the name or feedback, or shuffling the options, does not create a new adjacent problem. The server checks an active school grant for the author, reviewer and publisher. A teacher changing schools cannot carry a publication into another school.
- The server chooses the week and checks it again after locks. Mobile and web use the same existing reading endpoints. The service receives labels and only the learner's selected feedback. Version, master revision and attempts fence retries. Personal progress and 24/72 hour reviews are scoped to the precise edition. There is no automatic carryover or deletion of earlier responses.
- At approval, consecutive personal units in the same policy, band and locale cannot have identical normalized lesson bodies. At publication, consecutive quizzes in a school cannot have the same normalized question set, even in a different order. Both checks consider either neighboring number and intersecting positions including general coverage. One shared question, disjoint positions, a withdrawn neighbor or later revision practice is allowed. Existing records stay untouched. Human review still checks whether paraphrases teach something new.

## Verification and release

- Run the policy checks, the PlayerX frontend tests, the generated contract check and the reviewed admin ingress tests. Run the existing isolated identity test suite including `ops/postgres/playerx-manager-checks.sql`. It covers a paid test learner, two weeks, stale answers, revocation, an empty week, withdrawal, independent review, a re-ordered quiz and a renamed lesson. It rolls back the fixtures.
- Apply `20261231080000_PlayerXWeeklyReading` using the migration role, then the existing identity and PlayerX grants and both permission checks. The new staff endpoint requires the web admin session and the same school grant. The application role receives no authoring function or table privileges. Update API, generated client, admin UI and edge policy together before publication. No migration runs during ordinary startup.
- Before any new submission, the down migration restores the original reader and removes the additive objects. Once a submission exists the downgrade refuses to erase history. Withdraw the affected version or disable the topic, keep the schema, and apply a reviewed forward fix. Do not revert to a version-1 reader on an active weekly schedule.
