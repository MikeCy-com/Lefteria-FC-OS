# PlayerX and ΛΕΥΤΕΡΙΑ FC OS

Two installable apps share native source and the OS API. The Android flavors render Android views. The iOS schemes render SwiftUI. Each app has a different identity, protected credential store and verified links. No embedded browser, shared cookie or shared login database on the phone is required.

| Application | Android flavor | Apple scheme | Provisional app ID |
| --- | --- | --- | --- |
| ΛΕΥΤΕΡΙΑ FC OS | clubOS | ClubOS | cy.lefteria.os |
| PlayerX | playerx | PlayerX | cy.lefteria.playerx |

## PlayerX artwork

The approved sources are `frontend/static/playerx/icon.webp` and `frontend/static/playerx/wordmark.webp` at the repository root. PlayerX uses the square icon for its launcher, the landscape wordmark across sign-in, loading and learning, and green `#3ffc10` on black. The sign-in and registration forms credit ΛΕΥΤΕΡΙΑ FC ACADEMY. The club app keeps its crest and gold palette.

Android copies the original files into the PlayerX flavor only. The adaptive icon insets the complete square on black to keep the artwork within the circular mask. The iOS PlayerX target owns the opaque 1024-pixel icon and the 2x and 3x wordmarks in `ios/PlayerX.xcassets`. Its static launch screen uses the same wordmark as sign-in. The included PNGs let Xcode build the app without extra image tools.

## Member journeys

- In the club app, request an SMS code and select a current club role. Switch roles using the server's available roles. Management can select an assigned organization. Members can read announcements and navigate the monthly calendar. Parents can switch children. Players and parents can respond to a current activity, then see the server's refreshed record.
- Parents can read and complete their own Academy materials directly in the club app. No PlayerX session or subscription is required.
- Players select **Άνοιγμα PlayerX**. For a fresh sign-in, PlayerX opens the club's verified link. The player explicitly approves access in the club app. A one-use code returns to PlayerX. Only PlayerX holds the verifier. On a shared device, sign out of an existing PlayerX account before starting a different player's handoff.
- External learners can register or sign in by SMS. The school shows the current subscription decision and any quoted monthly price. Only a paid, current player track opens the external learning menu. The server independently checks access on each operation. There is no native checkout, receipt approval or payment configuration in these clients.
- The school supports personal enrollment, released lessons, server-controlled assessment timing, answer submission and results. Club players can separately select **Ακαδημία** or **Πρώτη ομάδα** for their classroom, lessons and weekly quiz. Each read, completion and quiz submission must match that organization. Leaving the view clears the previous answers. The personal journey, parent materials and paid external track remain Academy-only. Parents and learners share no local lesson cache. Returning from the background refreshes the session. Unsaved answers are not persisted.

## Configuration

Both clients send API requests only to the configured HTTPS club origin. Set the same two hosts as the API registration. The proposed hosts are `lefteriafc.cy` and `playerx.lefteriafc.cy`. Defaults use reserved invalid hosts. Release builds require real configuration. Confirm the application identifiers and signing teams before enabling links.

| Host | Exact path | Recipient |
| --- | --- | --- |
| Club | /app/open | Club home or sign-in only |
| Club | /app/playerx/authorize | Player approval in ΛΕΥΤΕΡΙΑ FC OS |
| PlayerX | /auth/start | PlayerX session or start sign-in |
| PlayerX | /auth/callback | One-time exchange in PlayerX |

Use the corresponding templates in `associations/os` and `associations/playerx`. Replace the app ID prefix and SHA-256 fingerprint with the correct values for each signing identity. Merge the corresponding entries into each host's existing `/.well-known/apple-app-site-association` and `/.well-known/assetlinks.json`. Preserve the other app associations. Serve verified files as JSON with no redirects. Never publish templates as-is. Ensure the edge does not retain callback queries in logs. With missing association or expired state, restart in PlayerX. Neither app opens an arbitrary return URL.

Android 12 and newer check verified domain state as well as the intended package. Earlier Android versions require the system resolver to select the intended app. iOS requires Universal Links. The one-time verifier stays in memory for up to five minutes. Process termination requires a fresh handoff. Session credentials use Android Keystore and no-backup storage, or a device-only Keychain item. Local deletion during a network failure removes the local credential only. Successful club logout revokes the tracked education session. Existing stateless club credentials retain the OS expiry policy.

## Open FootVers from ClubOS

**Άνοιγμα FootVers** appears on ordinary club sign-in and member home screens. It leaves SMS, consent and PlayerX links alone. On Android it opens only the installed `cy.lefteria.footvers` package matching the Play app signing certificate. On Apple devices it first opens the verified FootVers Universal Link at `/app/footvers/open`. Neither action carries a member identity. If the app cannot open, the club app offers the published product on the same platform. With publication off it explains that installation is unavailable. After installation tap **Open** in the store or the club button again.

The launcher shows the FootVers icon and the next available action. On return from Google Play, Android rechecks the signed package before offering **Άνοιγμα**. On iOS, the user can retry the Universal Link after visiting the App Store. Returning from a store never opens the app automatically or counts as proof of installation. The icon and launcher are scoped to ClubOS.

Keep the following release settings separate from PlayerX. FootVers registration and the association files are prepared in [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055). The offline preparation tool there produces an Android properties file and a ClubOS Xcode configuration using the same product identities.

| ClubOS build | Required inputs |
| --- | --- |
| Android | `-PfootversPlaySigningSha256` with the Play app signing certificate fingerprint for FootVers, 64 hex digits or colon-separated bytes. Set `-PfootversPlayPublished=true` only after the listing is available. Use `-PclubVersionCode` and `-PclubVersionName` for the club release. |
| iOS | `FOOTVERS_HOST` must be a distinct approved app hostname with the FootVers association. Set distinct numeric `FOOTVERS_APP_STORE_ID` and `CLUBOS_APP_STORE_ID`. Leave `FOOTVERS_APP_STORE_PUBLISHED=NO` until the FootVers listing is available, then set it to `YES`. Increment `MARKETING_VERSION` and `CURRENT_PROJECT_VERSION` for each public club release. |

Both store links default off. Enable them independently in the corresponding club build. Changing a switch requires a new club build. Each app checks for its own published updates automatically on opening or returning to ordinary screens. Google Play reports eligibility for the installed package. Apple uses the current storefront, the club product and bundle, marketing version and required iOS version. The user can check manually, update through the store or defer the notice for 24 hours. iOS also offers skipping a release. No push permission is needed.

Before rollout test absent, installed, unverified and offline states on signed devices. Verify repeat taps after returning, normal SMS and PlayerX sign-in, and use an eligible store account to check an upgrade from an older version. Confirm a current version stays quiet. Android debug reports that Play checks are unavailable. To withdraw a store link, disable that publication switch and distribute a corrected club build.

## Local checks and builds

From this directory, the portable handoff, classroom, FootVers launcher, Play update, manifest and artwork checks require a JDK and Python.

```sh
sh checks/run.sh
```

Android requires Gradle 8.13, Java 17 or 21 and Android SDK 36. Both variants target API 36 with minimum API 28. Use approved test hosts and their own verified test signing identities for real-device checks.

```sh
cd android
gradle assembleClubOSDebug assemblePlayerxDebug -PclubHost=club.example.invalid -PplayerxHost=school.example.invalid
```

On macOS with XcodeGen, generate the two targets against iOS 17 and later. Supply the two host settings on both schemes for device testing. The crest comes from the approved OS static assets.

```sh
cd ios
xcodegen generate --spec project.yml
for scheme in ClubOS PlayerX; do
  xcodebuild -project MemberApps.xcodeproj -scheme "$scheme" -configuration Debug -destination 'generic/platform=iOS Simulator' CODE_SIGNING_ALLOWED=NO build
done
```

## Verification before replacement

Exercise the real devices on approved staging. Test shared-phone role selection, revoked roles, organization changes, explicit approval and cancellation, callback expiry or replay, denied external access, current and lapsed subscriptions, lesson progress across native and web, a switch between Academy and First Team with a pending quiz, wrong-organization denial, offline retry, child selection, cancellation and refreshed attendance. Verify large text, screen readers and restoration. Only a fully verified native replacement should retire the corresponding club web paths.

This source covers the journeys listed here. Native delivery of club notifications, complete finance and staff tools, the simulator and all remaining web workflows need separate verification or implementation. Final club store artwork, signed links, provisioning, release builds and distribution are pending. Recovery is to leave links and the PlayerX service disabled and keep the existing club entry points available. No provider, production or store change is part of these sources.
