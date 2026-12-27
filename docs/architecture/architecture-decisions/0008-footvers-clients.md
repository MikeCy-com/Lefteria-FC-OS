# FootVers and the club operating system

**Status** Proposed in [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055) for [#485](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/485). Distribution and production activation are pending.

## Context

A player needs the private ΛΕΥΤΕΡΙΑ FC application and a separate social identity in FootVers. The club operates the publishing, commercial, safety and moderation tools. A parent can share a telephone with a player. Changing the active role of a player device or copying its credential to the social client would undermine the two-session experience.

## Decision

Keep one ASP.NET Core deployment, one source of club data and one administrative experience in ΛΕΥΤΕΡΙΑ FC OS. Give **FootVers powered by ΛΕΥΤΕΡΙΑ FC** a separate origin, install identity, navigation, session and release lifecycle. Keep the SvelteKit components in the same repository to reuse the existing fan workflows. Use SwiftUI for Apple devices and Android platform views for Android. The store projects use the same OS HTTP contract. They render their own views and open the system browser for player authorization.

Each target has a fixed client registration with a club, issuer, public content sources and exact HTTPS return address. The OS confirms the signed-in player and their eligibility at approval and redemption. The app exchanges a single-use code and proof of possession for a separate, tracked fan credential. Use the existing fan identity and moderation state. Grant no additional organization, family or player permissions. Existing OS role changes stay within the OS.

## Consequences

- The club remains responsible for authorization, policy, content, safety and withdrawal. Changing the FootVers branding cannot grant rights.
- The two native projects need independent build, privacy, accessibility and device review. Store delivery is a required milestone. A successful web build covers only the web client.
- This is a first-party sign-in contract. Enabling an independent issuer or hosting a second club requires a separate identity and data-isolation review. An academy is a publishing source of its club.
- Keep the original application usable without FootVers configuration. Retire compatibility paths only after migrated links, existing sessions and real-device recovery are accepted.

See [implementation and recovery](../../implementation/footvers.md) and [native client delivery](../../../native/footvers/README.md).
