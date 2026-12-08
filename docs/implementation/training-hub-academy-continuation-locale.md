# Private Academy lesson continuation language

The existing private POST `/api/mobile/hub/training-delivery/lesson-continue`
still accepts only `assignment_id` and `unit_version_id` in the same JSON body.
With no version header, its response is unchanged:
`{ assignment_id, unit_version_id, lesson: { title, body, revision_id } }`.

An updated client may send one literal `X-Lefteria-Lesson-Continuation: 2` value.
The version 2 response adds exactly one field, `lesson.locale` (`el` or `en`).
Other values or duplicate values return 400 when the authenticated route is
enabled. Language always comes from the same authorized reviewed unit. Request
language, app language and lesson prose never affect it. Responses, including
denials, remain private and no-store.

This does not change starts, eligibility, finishing, earned evidence, or activation.
A server missing the v2 database capability fails closed; the client should not
retry the same operation as v1 and guess the document language. Removing the
additive function restores the previous database contract without altering data;
coordinate client/server versions before rollback.
