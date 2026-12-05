# Training Hub material push leases

This slice adds a private worker protocol to the existing educational material queue, not notification delivery. The queue retains its one device, assignment and revision boundary even when cancelled or exhausted. A lease is an opaque, temporary claim. It is not approval to deliver, and it carries no recipient endpoint or material content.

Keep the lease and completion functions owner-only. There is no runtime grant, sender, schedule, provider call, or production switch in this slice. Mobile, web administration, and existing lesson workers cannot use the new functions. Before a claim or completion, the same exact queued target must still pass the existing session, opt-in and material checks. Keep leased rows visible to the scanner so cancellation is irreversible. Retry uses a new token and cannot extend the original 48-hour deadline; no expired token may mutate a row.

Test using disposable PostgreSQL only. The populated fixture exercises the state transitions and runtime grant denials. A second owner connection races against the scanner lock with a deliberately unbound synthetic device, demonstrating that contention does not consume, cancel or reveal a claim prematurely.

A future transport slice must independently re-authorize just before send, establish recipient local quiet hours and handle delayed retries across that window, and verify generic payloads using a fake provider. A database lease does not guarantee exactly-once behavior from an external provider.
