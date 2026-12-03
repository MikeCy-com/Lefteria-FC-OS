# Training Hub Academy legacy cutover

P3E starts with verified Academy learners. This slice does not transfer paid Fan history, reclassify learners, recover withdrawn assignments, or enable production delivery.

The new classroom stays default off through the existing API and database release controls. An existing Academy learner needs their immutable legacy link, a current human-approved fingerprint from the same authorized subject, both legacy due dates elapsed, and completion in the old grader of any quiz already open when the link was made. If legacy work changes after approval, that newer fingerprint must be re-reviewed. Gaps in prior assessed week numbers hold the transfer. No auto-start or global backfill.

On explicit Release, only the exact reviewed unit for the first unassessed week is assigned. No fallback or automatic catch-up. The first new week starts at the actual release time. The immutable cutover links the assignment to the reviewed legacy fingerprint and is atomic with release; repeated release cannot reset its clock. Existing dates, quiz attempts, and lesson completion evidence are not changed. The previous HUB and historical evidence remain available under their original authorization. The migrated player cannot start or grade a future quiz on the legacy route, and their old automated lesson schedule is paused without changing its dates. Parent, Fan and non-migrated schedules are not changed.

With no cutovers, the migration can restore the old hold and remove its unused private authority. Once any cutover exists, downgrade stops to avoid dropping audit evidence: disable the existing delivery release controls if needed and use a forward recovery migration that preserves the cutover and assignments. All fixtures are isolated and synthetic.
