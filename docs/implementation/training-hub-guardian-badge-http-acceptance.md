# Guardian authorization for educational badge export

This covers the private Guardian HTTP workflow for [#682](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/682). A fictional original guardian in the disposable PostgreSQL fixture has reviewed proof and a verified phone linked to one synthetic Academy learner. The learner has completed the first lesson, but has not earned the advanced badges. The HTTP calls run through the normal authenticated mobile routes.

The guardian starts without education-sharing consent. The fixture checks that granting consent exposes only earned badge codes and allows only the exact authorized Story or square card instructions, not a child record, score, or public link. Wrong child or role, a locked badge, and malformed or stale requests remain denied. Withdrawing consent blocks further discovery and authorization; replaying the old grant cannot restore access.

These are authorization checks. They do not generate or share a live badge, open an operating-system share sheet, publish to a platform, or change deployment settings.
