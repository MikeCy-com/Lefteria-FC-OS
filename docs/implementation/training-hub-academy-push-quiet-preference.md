# Academy material push quiet-hours preference

The bounded Academy-only endpoint accepts a browser subscription hash, `read`, `set` or `clear`, and, for `set` only, an explicit IANA time zone and two distinct minutes of the local day. It uses the authenticated, tracked Player session and the exact device already separately opted in to educational material notices. It never trusts a caller-supplied role, player, session, generation or endpoint. Response is private and not cached.

Reading does not create consent or assign settings. An unset response is not a guessed time zone or a request to enable notifications. Set and read require the current reviewed enrollment and current opted-in device even before any material becomes available. Clear deletes only settings for the exact owned tracked binding and stays usable if the learner loses enrollment or disables educational notices. It does not change subscription or other notification choices. Fan and Parent roles are not authorized by this endpoint.

Deploy the migration and reconcile the existing App role to execute only the scoped facade before any staged use. The route is default-off for read and set, and no preference UI, send worker, payload, provider or delivery schedule is implemented here. Paid Fans retain their separate registration model and require a separate quiet-hours slice.
