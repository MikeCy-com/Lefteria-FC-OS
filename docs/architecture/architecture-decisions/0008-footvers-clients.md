# FootVers and the club operating system

**Status** Proposed in [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055) for [#485](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/485). Distribution and production activation are pending.

## Context

A player needs the private ΛΕΥΤΕΡΙΑ FC application and a separate social identity in FootVers. The club operates the publishing, commercial, safety and moderation tools. A parent can share a telephone with a player. Changing the active role of a player device or copying its credential to the social client would undermine the two-session experience.

## Decision

Keep one ASP.NET Core deployment and one source of club data. Separate FootVers operations from club administration. Give **FootVers powered by ΛΕΥΤΕΡΙΑ FC** a separate origin, install identity, navigation, session and release lifecycle. Distribute the fan experience only through the two native projects. Staff use a separate console at `/footvers-admin` on the trusted staff origin. The OS FootVers workspace contains statistics, accounting and payment method policy. Both use the existing staff login and verify current club authority on every private operation. Retain the shared Svelte components as migration references until the native workflows and overlapping navigation work have been reconciled. Use SwiftUI for Apple devices and Android platform views for Android. The store projects use the same OS HTTP contract. They render their own views and open the system browser for player authorization.

Only `ios` and `android` have a fixed client registration with a club, issuer, public content sources and exact HTTPS return address. The OS confirms the signed-in player and their eligibility at approval and redemption. The app exchanges a single-use code and proof of possession for a separate, tracked fan credential. Use the existing fan identity and moderation state. Grant no additional organization, family or player permissions. Player consent runs in the OS. The browser does not receive a fan session. The old web callback terminates without an exchange or fallback to OS navigation.

The [profile and page rules](../../implementation/footvers-profiles.md) keep one social identity across Basic, paid Dedicated and active player access. Roster matching can change the profile presentation. It confers no club access. [Business ownership](../../implementation/footvers-business.md) separately requires verified identity, age 19+ and current paid Dedicated coverage. The two reserved club pages remain staff-managed. FootVers keeps cards, page choices, match references, follows, business checks, post associations and interaction records in its private schema. The signed payment ledger supplies eligibility and verified ad funding. FootVers reserves funds per business page, weights delivery by the funded limit and debits a confirmed sponsored impression once. A pause keeps that reservation, edits preserve the campaign, and closing a run releases the unused amount on the same page. Reusing the balance creates no new OS payment. The mobile clients see aggregate reports for their own pages. [Personalized advertising](../../implementation/footvers-business.md#choose-an-audience-and-preview-reach) requires an adult member's separate opt-in. The server combines optional district and football choices with the adult age band. The private schema keeps preferences and expiring draft receipts separate from the finance ledger. Only coarse reach ranges and campaign selections reach the business. Existing moderation, social and roster data remain in the shared database.

## Consequences

- The club remains responsible for authorization, policy, content, safety and withdrawal. Changing the FootVers branding cannot grant rights.
- The two native projects need independent build, privacy, accessibility and device review. Store delivery is a required milestone. A successful web build covers only the OS frontend and its server routes.
- This is a first-party sign-in contract. Enabling an independent issuer or hosting a second club requires a separate identity and data-isolation review. An academy is a publishing source of its club.
- Keep the original application usable without FootVers configuration. Keep the feed JSON, approved mobile API routes and native association files. The former web client has no manifest or new service-worker registration. Continue serving the self-unregistering worker at the old URL until installed-client retirement is verified. Recovery must keep browser registration disabled and preserve OS storage.

See [implementation and recovery](../../implementation/footvers.md) and [native client delivery](../../../native/footvers/README.md).
