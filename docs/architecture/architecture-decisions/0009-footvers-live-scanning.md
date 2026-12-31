# Foreground 3D scanning in FootVers World

**Status** Proposed in [#1060](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1060) for #485 and #996. Device acceptance, privacy review and distribution remain pending.

## Context

An adult contributor at Tsirion wants to see geometry form immediately while moving a phone. Waiting for three photographs, a submission and the private reconstruction worker prevents live feedback. Camera imagery and precise location are sensitive. GPS can place the phone within an area but cannot locate every surface it sees. The shared map contains separately sourced, reviewed assets.

## Decision

Use platform world tracking on the native clients. Android uses optional Google Play Services for AR with a local anchor. iOS uses ARKit gravity-aligned world tracking. Start only after explicit consent, eligible scan status, foreground permissions and a new accurate fix inside the pilot district. Renew the existing read grant while active. Use the actual exposure clock to qualify measurements against recent device location. Update the camera's district cell independently of AR pose. The phone's local frame defines the orientation and scale of the preview.

Consume the latest camera frame without a recording, audio track, upload queue or save action. Combine measured features in bounded five-centimetre cells. When depth is available, project reliable samples through camera calibration and build short triangles within one depth grid. Leave holes around missing observations and depth discontinuities. Show the overlay in the viewfinder and a rotatable point model beside it. Leave video resolution to the tracking session. Keep the existing private 4K photograph path separate.

A session lasts at most three minutes. Stop and discard the model, location and camera on exit, interruption, expired access or loss of the required signal. Never reuse live data for friend visibility, advertising, publication or future scans. The live path only reads existing eligibility. It adds no media or location write to the service, cloud anchors, background location, storage, issuer, database or worker contract.

## Consequences

- Users with compatible devices get immediate feedback. Users without depth see sparser features. Unsupported devices retain the existing photo choices without a forced install.
- The result is a transient local model. Persistent placement would require independent alignment evidence, consent, moderation and a reviewed retention and withdrawal design. A 50 m cell alone cannot align buildings or safely join separate visits.
- Confirm device support, camera timestamps, thermal load, platform disclosures, permissions, actual network traffic and foreground cancellation before enabling. The existing precise-site gates can close access. Roll back with the previous native builds. No migration or private upload cleanup is required for this mode.

See the [Limassol verification guide](../../../native/footvers/world/README.md#live-3d-video) and [native client separation](0008-footvers-clients.md).
