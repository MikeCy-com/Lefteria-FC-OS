# FootVers for iPhone, iPad and Android

FootVers powered by ΛΕΥΤΕΡΙΑ FC is a native client of ΛΕΥΤΕΡΙΑ FC OS. The SwiftUI and Android projects render their own views and retain a separate fan login. The browser can open the OS player consent journey or direct someone to an official app store. The club app, administration, player identity and PostgreSQL stay in the OS.

This draft targets both the Apple App Store and Google Play. The Android debug project can be assembled without a release key. The Swift sources have been parsed and the Foundation-only World model declarations typechecked. Xcode compilation, signed packages, device validation, store submissions and public deployment remain outstanding. The provisional bundle ID and application ID are `cy.lefteria.footvers`. Confirm ownership and availability before registration. Keep the IDs identical in the projects and association files if they change.

## FootVers World

See the [Limassol pilot](world/README.md) for map provenance, private sharing, scan admission, venue Reels, paid placements, volume limits and recovery.

## Installed icon and logo

Use the [emblem without text](artwork/emblem.webp) for the installed phone icon. Use the [full FootVers logo](artwork/logo.webp) in the app header and sign-in views. These are the two original 1536 × 1536 uploads. Keep the club crest with the ΛΕΥΤΕΡΙΑ FC attribution.

The [shared exports](../../frontend/static/footvers) are checked in. Run `sh native/footvers/artwork/export.sh` from the repository root with ImageMagick 7 only when replacing the artwork. Normal builds need no image tools.

- iOS uses the opaque 1024 px emblem in AppIcon.
- Android uses the 512 px emblem with a 25% inset on each side of the adaptive foreground. Keep the black background so a circular mask preserves the outer green details.

Before distribution, check new installs and upgrades on iPhone, iPad and Android, including circular and rounded-square launchers. Confirm that the icon has no lettering, the logo includes the word FootVers, and account controls remain reachable at large text sizes.

## Startup artwork

Both native clients share the owner's original 660 × 660 [supporters animation](../../frontend/static/footvers/loader.gif) and its [first frame](../../frontend/static/footvers/loader.png). Keep both in the shared directory. The Android Gradle artwork task and iOS preparation script package them locally. Launcher icons and the club app stay separate.

The iOS launch screen and Android 12+ system splash use the still. The app plays the GIF on black during the initial load and skips motion when the system requests it. No successful request, empty result or error waits for the animation.

A five-second budget bounds automatic startup. On expiry the native clients leave the private feed, show the guest controls and offer a retry. Explicit sign-in and player confirmation stay separate. A timeout does not erase the saved session. Neither the network nor the OS splash screen can be given a five-second delivery guarantee.

Before distribution, verify portrait and landscape cold starts on both platforms, reduced motion, early completion, a stalled connection, valid and rejected player callbacks and backgrounding during load. Check that refresh and navigation never replay the intro.

## Feed and menu

The header keeps discovery, activity and the menu near the channel selector. The bottom bar offers **Feed**, **Γήπεδο** and **Σύνδεση** to guests. Signed-in fans can reach **Feed**, **Χάρτης** and **Προφίλ**, plus **Ανάρτηση** and **Μηνύματα** when enabled. Tap the outlined **Feed** button to scroll to the top. In a collection or topic, its arrow and **Πίσω στη ροή** caption take you to the last primary channel. **Μενού** groups the available community and account features and the manual update check. Automatic checks still run independently. Opening the menu suspends sponsored exposure tracking until the feed is visible again.

Each bottom button keeps its full caption, including **Ανάρτηση**. The app measures the icon, caption and padding, then shares spare width between the buttons. Short windows use side-by-side icons and captions when all of them fit. If stacked buttons still need more room, a bar underneath shows where to swipe horizontally. Resizing reveals the Feed or return button, or the focused button during keyboard navigation.

Signed-in fans can type in **Αναζήτηση στο μενού** to filter the tools available to their account. Try **μηνυματα**, **bookmarks** or **map ΛΕΜΕΣΟΣ**. The app matches Greek with or without accents and accepts either form of sigma. **Δραστηριότητα** and **Εξερεύνηση** open the same screens as the header controls. The query stays on the device. Pressing Return closes the keyboard. Tap a result to open it, or clear the search to restore the full menu including **Αποσύνδεση**.

Use the green bookmark and chevron beside the channels to open **Συλλογές**. Signed-in fans can switch between **Αποθηκευμένα**, **Αναδημοσιεύσεις** and **Θέματα που ακολουθείς** from any feed. The same choices are in **Μενού**. The checkmark shows the current collection.

The header arrow, **Πίσω στη ροή** and Android Back return to the original channel even after several switches. FootVers remembers only the channel and first visible item in memory for this account. It checks the post ID and revision or the public news key against a freshly loaded first page. If the item changed, disappeared or moved to a later page, start at the top and page normally. Returning never searches later pages, replays a failed request or asks for a new sponsored placement.

An empty feed offers shortcuts that match the channel and current account. Guests can open the stadium or refresh public news. Members can explore topics, return to **Για εσένα** or move between collections. If a filtered page still has a continuation, **Περισσότερα** keeps the same channel.

If a later page fails temporarily, **Συνέχεια φόρτωσης** keeps the visible posts and retries the same offset. A retry in the feed panel only reads data. It never repeats a post action or requests a sponsored placement. Changing feeds or accounts discards the old prompt. **Έλεγχος σύνδεσης** is a separate startup recovery action for an unverified session.

Signed-in fans can tap the bookmark below a post and return through **Μενού → Αποθηκευμένα**. Only the current fan can see their saved list. Saving never grants permanent access to the post or downloads a copy to the phone. For an eligible public post by someone else, the repost control asks for confirmation before sharing with followers. Use **Μενού → Αναδημοσιεύσεις** to review and remove reposts. Disabling new posts leaves the removal control available. Use **•••** on the post to report it or block the author when available.

On a photo post, swipe sideways or use the previous and next buttons. The counter shows the position within the album. A three-photo post with slots 1, 3 and 4 opens slot 3 as its second photo. Retry applies to the selected photo. The app checks the requested slot and current feed before displaying the result.

### Discovery and short videos

Open **Εξερεύνηση** to find a Greek or Latin hashtag, see popular topics or change personal choices. The two lists in `/social/my-topics` support up to 50 entries each. Follow, mute or clear one tag at a time. Both clients check the revision and the full returned lists. Refresh after a conflict. The OS uses those explicit choices for `view=topics`, `view=following` and tag results. Mute excludes recommendations with that topic. Visiting a specific member or a saved item still uses its own audience rules. The clients do not send watch histories or location signals to rank clips.

Open **Βίντεο** or tap an eligible video in **Για εσένα**, **Ακολουθείς** or **Θέματα**. Swipe up or down, or use the labelled controls. Playback starts muted and loops until paused or the viewer moves on. In portrait the actions sit to the right of the video. A compact layout keeps controls available in smaller windows. Like, bookmark, discuss, send to a friend or report when eligible.

The time bar shows elapsed time and duration. Drag the thumb to preview a position and release to seek, or use the labelled five-second controls. Seeking leaves pause and sound settings unchanged. The controls wait for a valid duration and stop just short of the loop boundary. The seek bar and clip swipe use separate touch areas.

Only a published regular post carrying a ready native video can enter this viewer. It checks up to three successive feed pages for clips before offering an explicit continuation. The viewer fetches media for the selected item only, checks the post revision, author and media identity again around transfer and periodically rechecks access. Leaving playback releases the player and its temporary media. The external video catalogue, advertising delivery and story lifecycle stay separate.

### Member profiles and messages

Tap an eligible author to read their current public identity and bio. The directory lookup, football card and `/social/feed?view=for-you&author=…` enforce independent permissions. A valid Basic projection still allows a permitted timeline. Hidden football details stay hidden. **Όλες**, **Φωτογραφίες** and **Βίντεο** filter the current page. Counts describe only that page.

Use **Μηνύματα** to search eligible friends, refresh, load older messages and send text or an authorized post. The server requires current mutual access and enabled messaging. A retry in the same conversation reuses its client identifier. Text delivery returns a thread page, so check for a newer outgoing text match. A shared post returns an explicit receipt tied to the recipient and attempt. These checks do not imply that the recipient has read a message. The inbox uses manual refresh.

Editing the friend search hides the previous results. Choose **Αναζήτηση** to apply the edit, **Επιστροφή στα αποτελέσματα** to undo it or **Όλοι οι φίλοι** to reset. Selecting someone opens a conversation or a share preview. It never sends a message. Back reloads the same applied query and page. Contacts can move when the server order changes. An empty later page still offers **Προηγούμενη σελίδα**.

Friend searches match parts of names and handles in recent-message order. If a valid first page for the handle has more results but misses the chosen contact, the app may read the original picker query and offset once. It requires the same member ID and handle on a fresh, enabled page. A conflict, rejected read, complete miss or direct profile link never triggers another search. If both reads miss, return to the picker and select the contact again.

Back from a typed draft asks before discarding it. An unconfirmed send gets a separate warning, even for a share without a note. **Παραμονή** keeps the attempt. Leaving does not retract a message. An eligibility check that fails before dispatch leaves a new draft editable. Reloading never sends it. An unavailable attachment clears its content and Back opens a fresh authorized thread. A session change or background privacy reset takes priority over preserving drafts.

### Navigation inventory

This is a source review of the native entry points. The dispatchers are Android’s `FootVersActivity` and `CommunityActivity`, and iOS’s `FootVersApp`, `FeedTools` and `MemberScreen`. The table follows their callers into the screens. Portable checks exercise routing, paging, picker validation and draft decisions. Visual layout, gestures and real account transitions still require device testing.

| Starting point | Destinations and gates | Return |
| --- | --- | --- |
| Launch, app link or sign-in | The loader restores a fan session or offers public news. Guests can tour the stadium, check for updates, sign in by phone or use player consent. Registration depends on settings. The launcher link and player callback have separate handlers. | Cancel sign-in to keep public access. Session recovery is a separate action. |
| Header, dock and menu | `FeedDestination` exposes the map and profile to members. Create, inbox and stories each require their own feature. Menu search filters enabled tools. Updates use the platform updater. Sign-out requires an explicit tap. | Dismiss without a selection to keep the channel. The app checks the account and feed again before routing. |
| Feed and collections | News, For You and Following are primary channels. Discovery opens tags and topic choices. Saved, reposts and followed topics share a switcher. Activity opens eligible events and replies. Predictions opens fixtures, score entry and standings. | Collections and tags return to the original channel. Activity and predictions close to the feed. |
| Post, photo, clip or story | Albums page by slot. Eligible clips open the player from the feed or **Βίντεο**. Android also indexes clips in the menu. Current permissions govern author profiles, likes, saves, reposts, comments, reports, blocks and shares. Story sources check their deadline. | Close the viewer or return from its child discussion. A protected or expired source must be read again. |
| Create and profile | `Creator` handles drafts, media selection, audience and submission. Profile links lead to details, cover, football card, plan requests and status, visibility, ad preferences, directory, follows, requests and blocked accounts. The author page checks identity and access separately. | Picker cancellation returns to the editor. A profile or directory conversation returns to its caller. |
| Inbox, share or device alerts | `NativeAlerts` manages notification choices and links to activity or enabled messages. Feed, clip and business shares enter `Conversations`. The picker checks the entire page. A text or post share requires a fresh match for the recipient ID and handle. An attachment opens its authorized source. | Attachment → thread → applied friend page → caller. A share preview returns to the same picker page. No automatic resend. |
| Map, meetings and scans | `World` and `WorldScreen` lead to the city, venues, boards, meetings, pages and scans. Sharing requires an explicit friend, time and permission. Camera, live scanning and photo selection have separate controls. Android offers scan history in the account menu. iOS includes scans in the map tabs. | Cancel a picker or permission request in its own window. Leaving the map ends active location sharing. |
| Teams, businesses and owner tools | Directory and venue links open official or business pages, follows, fixtures, posts and video. Owner access governs page editing, insights, promotions, audience, estimates, spending limits, wallet and funding history. | Return to the originating page or map. A stale page or campaign requires a fresh read before another change. |

**Device checks still needed.** Compare Android toolbar Back with system Back on API 32 and API 33 or later. Exercise iOS Back, edge swipe and sheet dismissal. Try an open keyboard, a confirmation dialog, a picker and a busy send. On each platform search, page forward, edit and undo, then open a thread or share and return. Repeat after contact removal, a network failure, an uncertain receipt, backgrounding and an account change. Check screen reader labels and large text on a compact display.

### Bottom bar device checklist

These checks require rendered builds. The portable tests below cover caption and selection rules, measured width allocation and when a resize should reveal a button.

- Try a guest and a member with each combination of posting and messaging permissions. Check all captions at default and maximum text sizes in portrait, short landscape and split view. Measure at least 48 × 48 dp per Android button and 44 × 44 pt on iOS.
- Swipe to the final action, scroll the feed and verify the bar stays put. Resize the window and switch between a primary channel and a collection. Check the first and last actions, bottom system insets and visible overflow hint.
- Navigate with a hardware keyboard, TalkBack and VoiceOver. Expect one spoken button per action. Only the primary Feed shows selected. Verify the plus opens creation, the return arrow opens the original channel and disabled controls cannot navigate.

### Feed checks

The portable checks run from the project root without a login or network connection.

```sh
out=$(mktemp -d)
(cd native/footvers/android && \
  p=src/main/java/cy/lefteria/footvers && \
  javac --release 17 -d "$out" "$p/FeedPolicy.java" "$p/DiscoveryPolicy.java" "$p/FeedDestination.java" \
    checks/FeedPolicyChecks.java checks/DiscoveryPolicyChecks.java checks/FeedDestinationChecks.java && \
  java -cp "$out" cy.lefteria.footvers.FeedPolicyChecks && \
  java -cp "$out" cy.lefteria.footvers.FeedDestinationChecks && \
  java -cp "$out" cy.lefteria.footvers.DiscoveryPolicyChecks)
(cd native/footvers/ios && \
  swiftc -swift-version 5 FootVers/FeedData.swift checks/FeedChecks.swift -o "$out/check-feed" && \
  "$out/check-feed" && \
  swiftc -swift-version 5 FootVers/FeedData.swift FootVers/DiscoveryData.swift \
    checks/DiscoveryChecks.swift -o "$out/check-discovery" && \
  "$out/check-discovery" && \
  swiftc -swift-version 5 FootVers/FeedData.swift FootVers/FeedDestination.swift \
    checks/FeedDestinationChecks.swift -o "$out/check-dock" && \
  "$out/check-dock")
```

Before release, verify both phones in portrait and landscape with large text and screen readers. Follow and mute a tag on different devices. Try a three-page gap, rapid swipes, a withdrawn video and a background interruption. Confirm one audible player at most, recovery after a failed transfer and cleanup after leaving. Check hidden and visible cards against the same author timeline. Repeat a send after losing the response, refresh, then block the peer and verify the conversation closes.

In the full menu, search with mixed accents, a disabled feature and a word with no matches. Verify that empty headings disappear, a screen reader announces no matches and clearing the field restores the full list. Confirm that Return leaves the menu open and dismissing it keeps the current feed. Check that the guest menu and the collection picker have no search field.

On both phones, try the five-second buttons at each end of a clip, scrub while paused and while playing, and check that sound and pause stay unchanged. Drag vertically from the slider and verify the clip stays selected. Switch clips during a seek, let a grant renew, interrupt playback, and verify a withdrawn clip cannot be resumed. Check the time readout and controls in landscape and at large text sizes with VoiceOver and TalkBack.

With a test account, start on **Ακολουθείς**, scroll to a post and switch from saved posts to reposts, followed topics and a tag. Use Back and check the same post is visible. Repeat after changing or withdrawing the post, losing connectivity and switching accounts. Verify that opening and closing the picker preserves the list, that a late response never overrides a scroll and that a guest sees no collection control.

On a test device, use two disposable fan accounts. Save 22 posts, remove one from the first page, then scroll through all 21 remaining posts. Check that the item that moved to the first page appears exactly once. Cancel a repost, confirm another, disable new posting and undo the repost. Check that a followers-only post cannot be reposted. Block its author, refresh the list and verify the post has disappeared. Repeat while switching accounts or sending the app to the background during a slow request. Test the photo counter, retry, vertical scrolling and action labels at large text sizes with VoiceOver and TalkBack.

## Stadium and map

Open **Νέα** and expand the stadium control. The app builds the scene on demand. Choose **Στάδιο**, **Γήπεδο** or **Πόλη** to change cameras. The scene is an imaginary football ground, rendered locally without GPS, venue records or friend data. The native clients use their own drawing APIs. No headset or motion permissions are needed.

The map can switch between perspective and flat views. Real markers remain subject to the existing access checks. Use 2D for exact placement. Opening the stadium never enables a location lease.

## Scope of this increment

| Surface | Server contract and behavior |
| --- | --- |
| Νέα | Public, credential-free `/app/fan-feed.json` on the registered app origin. Verify club, issuer, app and the exact list of editorial owners and mix scopes before displaying any card. Require positive weights for each news item, announcement, photo or event. A foreign owner, duplicate source, missing policy or disagreement rejects the response. No paid inventory, store or tracking. |
| Για εσένα and Ακολουθείς | The server's `/api/mobile/fan-community/social/feed` with `for-you` or `following`. Only published, non-story results are accepted. Scrolling near the end requests the next page. Manual paging and retry remain available. Cards support up to four photo slots or protected video playback. |
| Αποθηκευμένα and Αναδημοσιεύσεις | The same feed uses `view=saved` or `view=reposts` without an author override. A change sends `expected_revision` and `enabled` to `PUT /posts/{id}/save` or `PUT /posts/{id}/repost` under the social API. Both clients verify the returned post, revision and flag. Removing a post from the current collection restarts paging at offset zero. Collections contain no sponsored placements. |
| Δραστηριότητα | Signed-in members can read their own last 30 days of activity. Filter all events, conversations, mentions or reposts and load another page. Opening a row checks the current post revision. Replies to comments use the specific thread and keep the original post revision. |
| Σχόλια | Open a published regular post's discussion, including your own. Choose all comments or **Αναφορές σε εμένα**. The OS filters mentions and visibility, with up to 20 results per page. Approved top-level comments allow one level of replies. Pending text is shown only to its author. Sending requires the posts control. Reading and confirmed removal of your own text remain separate. Removing a root hides its replies. |
| Αναφορά ανάρτησης | Open the post menu, choose one of six reasons and confirm. Both clients send the displayed revision and reason to the OS even when the author's member ID is hidden. Reporting another fan's post is independent of blocking and publishing. A receipt confirms submission only. |
| SMS registration and sign-in | Fans can create an account with their name, birth date and mobile number via the dedicated FootVers `register-fan` route. Returning fans use `request-otp`. Both flows use `verify-otp` with the fan role. A verified account can edit its own profile. Listing and communication still depend on OS approval, safety rules and privacy settings. |
| Προφίλ | View a private profile, replace or remove an eligible cover, edit the display name, handle, city and bio, request or withdraw directory listing and control discoverability, follows and messages. Browse members, request or cancel follows, accept or decline requests and block or unblock accounts. |
| Δημιουργία | Save a private draft, optionally attach one photo (up to 5 MiB) or one eligible video (up to 50 MiB and 60 seconds), check processing status, revisit recent drafts and delete an owned post or story after confirmation. Publication needs a separate audience choice, confirmation and the OS decision. Both platforms use the system picker without requesting full library access. |
| Ιστορίες | Create stories, page through active stories, open a fresh revision and reply privately when eligible. Each local deadline is bounded by the OS time remaining and measured with a monotonic clock. |
| Μηνύματα | Select an eligible contact, page through history, send text or share a public post allowed by the OS. Attachments are opened through the current authorized source. Refresh manually for incoming messages. |
| Χάρτης | Native venue map with public pins, distance scale, accessible venue details and separate sponsored advertising. Coordinates are plotted locally without street tiles, routes or external map services. Public venues and invitations need no device location permission. |
| Συναντήσεις | Choose an eligible friend and time at a listed business. The invitation must be in the next 30 days and within the paid listing period. Recipients can accept or decline. Senders can cancel pending invitations and either participant can cancel an accepted meeting. |
| Επιχειρήσεις | A verified member aged 19+ with paid Dedicated can submit a public address and venue coordinates. Owners can publish reviewed posts, request a listing, ad or boost, check the EUR quote and withdraw using the latest revision. No card details or charge flow. |
| Στατιστικά σελίδας | Owners can check page, post and campaign totals over 7, 30 or 90 days or all available history. |
| Players | The system browser opens the OS authorization page. The OS decides eligibility and requires approval. The club remains signed in. If the browser lacks a current player session it may request sign-in first. |
| Logout | Revoke the independent tracked fan session through the OS before confirming sign-out. A failed request displays a retry message. The native clients do not log the player out of the OS. |

Both clients load `GET /api/mobile/footvers/settings` for the club before enabling signup, publishing, stories and private messages. They keep these features closed when settings are unavailable. The OS remains the authority for each operation. Protected videos are fetched over authenticated HTTPS, played from app-private temporary storage and discarded when the viewer closes. The apps do not cache conversations for offline use.

The initial clients use the deployed issuer's club registration. The server supplies the club ID, player sign-in label and eligible public organizations. There is no client-selected identity provider, organization or arbitrary callback. Onboarding another club requires its own approved issuer, member and content isolation, and matching client registration. No connection to a second club is enabled.

## Host configuration and app links

Use two distinct, lowercase DNS names with valid HTTPS certificates. The native settings take **hostnames only**. The OS uses complete origins with `https://` and no trailing slash. The app host must route the FootVers endpoint group, social and network reads and writes, tracked logout, and the public feed and public media to the correct OS deployment. Images from other origins are deliberately omitted. The issuer host must serve the existing player app and consent page. Do not copy tokens or set shared browser cookies.

| Native configuration | Corresponding OS setting |
| --- | --- |
| `FOOTVERS_HOST` on iOS and `footversHost` on Android | `FootVers:AppOrigin` |
| `FOOTVERS_ISSUER` on iOS and `footversIssuer` on Android | `FootVers:IssuerOrigin` |

Both clients begin with reserved, unconfigured hosts and reject login until their registration matches. Use the same values for the OS web origin settings. For each installation, the registration request is `GET /api/mobile/footvers/clients/ios` or `GET /api/mobile/footvers/clients/android`.

Prepare the following two files privately on the approved app host. Templates under `associations/` contain placeholders only. Serve JSON directly over HTTPS with no redirect or sign-in requirement.

- Publish `apple-app-site-association.template` at `/.well-known/apple-app-site-association`. Replace `APP_ID_PREFIX` with the Apple App ID prefix for the signed identifier. Enable Associated Domains on the App ID and in the provisioning profile. The exact paths are `/app/footvers/open` for opening the app and `/app/footvers/callback/ios` for player consent.
- Publish `assetlinks.json.template` at `/.well-known/assetlinks.json`. Use the SHA-256 fingerprint of the **Play app signing certificate** for store installs. Use a separate hostname for internal signing certificates. The Android manifest claims `/app/footvers/open` and the separate `/app/footvers/callback/android`.

Each login uses a fresh state and a random verifier held on the device. Only the S256 challenge, client, club and state reach the consent page. The exact HTTPS callback carries the one-time code and state in its fragment. The pending login expires locally after five minutes and is consumed before exchange. The OS enforces the shorter authorization-code deadline. The iOS Keychain and Android Keystore protect the isolated secrets. No URL receives a bearer token. Rebuilds configured for other origins cannot reuse the original credentials.

Both platforms validate the registered club, callback, issuer and public sources. The only approved primary club is `lefteria_fc`. Academy content is optional. The new Keychain service and Android encrypted files separate both pending logins and sessions by club and both origins. Older draft entries stay untouched and are never restored. Sign in again after upgrading. See [registration changes](../../docs/implementation/footvers-operations.md#changing-a-registration) before changing any host.

## Prepare installation and update settings

The listings are unpublished. Use the [launch settings template](../../deploy/footvers/launch.env.example) outside the checkout. Both publication switches start off. Supply only the two approved HTTPS origins and public product identifiers. Leave the other platform blank to prepare a single platform. Use the Play app signing fingerprint, never the upload certificate. For Apple, supply the App ID prefix and distinct numeric FootVers and ClubOS product IDs. Keep all private signing material separate.

Run from the root with Node 24. The offline tool rejects incomplete settings and existing destination directories. It never signs, uploads, changes a service or queries a store.

```sh
node deploy/footvers/prepare-launch.mjs "$SETTINGS_FILE" "$NEW_DIRECTORY"
node --test frontend/tests/footvers-launch.test.mjs
```

| Generated file | Use after review |
| --- | --- |
| `associations/` | Serve only the completed JSON documents on the app origin using `FOOTVERS_ASSOCIATIONS_DIR`. Preserve the other platform's approved file when preparing only one. Verify unauthenticated HTTPS 200 and JSON content types without redirects. |
| `web.env` | Merge the values into the club and isolated web configuration. Keep the existing API and deployment settings. The Apple product ID stays empty until `FOOTVERS_APP_STORE_PUBLISHED=true`. |
| `android.properties` | Supply these Gradle properties on the build runner for the two native projects. Keep the separate school host, signing and version settings. |
| `ClubOS.xcconfig`, `FootVers.xcconfig` | Apply each only to its own Xcode build with `-xcconfig`. When using `archive.sh`, provide the matching host, issuer and numeric ID as environment settings. |

Before each platform opens, check a signed test install from the club sign-in and member home. Exercise cold launch, warm launch, cancelled consent, switching back and no network. Remove FootVers and verify the unavailable message. Once the actual product is public for the intended audience, set just that platform's publication switch, regenerate into a new directory and use those settings for the club build and web processes. With FootVers absent, verify the correct product, install, tap **Open**, then retest the club button. A build distributed with a disabled switch needs a new club build to enable that link.

Each app checks its own store on startup and foreground when ordinary controls are visible. Google Play supplies the available version code for the installed package. Apple lookup uses the current storefront, validates product and bundle, compares numeric marketing versions and checks the minimum iOS version. The notice opens the store on request. **Later** defers that release for 24 hours. iOS can also skip that release. A manual check bypasses the routine six-hour interval. An unavailable store never blocks use of the app.

For subsequent updates raise the Play version code and the Apple marketing version and build number for the affected app. No separate latest-version entry is needed. Verify with a signed older install, an eligible store account and the actual release. Confirm equal and newer installed versions stay quiet. Test manual checks, deferral, device accessibility, return from the store, and the next release. Debug Android deliberately performs no Play lookup. To withdraw a link, disable its switch, clear the web target and issue a corrected club build. Retain the login associations. Manage a faulty rollout in the relevant store.

## First-team score predictions

Open **Προβλέψεις** from the signed-in feed. The same OS account holds the current prediction on iPhone and Android. The published first-team schedule uses Cyprus time. The OS decides when predictions close. There is no stake, purchase or prize.

- Pick a fixture and choose 0–20 goals for each team. A new 0–0 still needs an explicit save. The stored score is separate from changes in the editor. A subsequent accepted save for the same match replaces the earlier prediction.
- If a save is unconfirmed, reload before editing again. Closing or backgrounding the view discards unsaved changes. An in-flight save can still reach the OS. An unavailable fixture may have left the upcoming list.
- Open **Κατάταξη** for five points per exact score and two per correct outcome. The OS scores completed fixtures. The board contains up to 50 entries. Your own rank may be outside that list. Several members can appear as **Φίλαθλος**. The app does not open profiles or attempt to identify them.

## Personal activity

Open **Δραστηριότητα** from the signed-in feed. The OS returns at most 20 entries per page through `GET /api/mobile/fan-community/social/activity` with `filter` and `offset`. Refresh to pick up later changes. This is a private in-app view. It creates no OS subscription, notification permission or background delivery job.

- A post mention or repost opens read-only text from the current published regular post. The post ID and revision must match. The excerpt cannot authorize access. No embedded media or external links are opened from the activity item.
- A comment, reply or tagged comment also requires the focused `activity/thread` response for that post, revision and comment. A reply beneath another comment must include the approved root. The OS rechecks the member's eligibility, visibility, blocks and publication revision before accepting a reply.
- Send only through `PUT /api/mobile/fan-community/social/activity/thread/{commentId}/replies/{replyId}`. A retry of the unchanged submission in the same editor retains the same reply ID. Pending moderation is shown separately from publication. Do not retry through the ordinary comment endpoint after a conflict.
- On Android an unconfirmed reply is read-only. Retrying keeps the exact text, reply ID, post revision and thread. Cancelling abandons the local attempt and cannot undo a write that reached the OS. A new editor requires a fresh authorized read. The focused view shows the original thread, so absence of a new reply there cannot establish that the write failed.
- Closing the screen or leaving the app discards local activity and the editor. An in-flight request may have finished. Check the conversation before starting a new reply.

## Paid venues and invitations

The OS verifies a placement against its quote and independent finance evidence. A sponsored card, pin or regular invitation also needs a fresh authenticated response and an unexpired `paid_delivery_until`. Budget from the server clock and cap each snapshot at 25 seconds. Keep the actual campaign expiry for the date of a future booking. Once display permission lapses, remove paid material and prevent new invitations and acceptance. Owners can still manage and withdraw their own pages and campaigns.

Only a fresh server-provided `held_meetups` row permits a private withdrawal during a payment hold. It contains no venue details. The recipient can decline a pending invitation, the sender can cancel it, and either participant can cancel an accepted meeting. A new response is required for recovery. Check both platforms on device for interrupted updates, clock suspension, dismissing stale confirmations, withdrawal and restored coverage before enabling this feature.

## Profiles and pages

The signed-in profile reads the [current football card](../../docs/implementation/footvers-profiles.md). Eligible players receive Dedicated automatically. The member controls visibility and can withdraw permission while on Basic. The directory uses the existing public member reference. The reader never sees the reason for an upgrade. A refresh checks the current account and access before displaying a result.

Open **Σελίδες** to follow ΛΕΥΤΕΡΙΑ FC, ΛΕΥΤΕΡΙΑ FC Academy or a listed business. Official pages show staff-selected public fixtures and results. For a business, use **Αναρτήσεις σελίδας** to attach an existing approved public post. Choose a total EUR budget, duration, districts, adult age bands and football interests. Use **Υπολογισμός απήχησης** to preview a rounded range of distinct people. Recalculate after any change before requesting the quote. The same flow applies to standalone ads. [Audience controls](../../docs/implementation/footvers-business.md#choose-an-audience-and-preview-reach) are optional and advertising personalization starts off. Members can manage their own district, football interests and consent in **Προτιμήσεις διαφημίσεων**. The [business rules](../../docs/implementation/footvers-business.md) require a separate paid Dedicated term even when an eligible player receives the football card for free. All pages start with no followers.

Open **Απόδοση και διαχείριση** from an owned ad, boost or the advertising history. Compare unique paid reach with the original forecast, view settled spend and cost per interaction, pause or resume a current placement, or confirm a permanent stop. A [budget replacement](../../docs/implementation/footvers-business.md#manage-a-campaign) requires a fresh estimate, confirmation, separate approval and payment. Refresh the original report if a response is interrupted. The report links to the new request after a successful change.

## Private location on the map

The [FootVers staff console](../../docs/implementation/footvers-operations.md) controls listings, promotions, invitations and sharing independently. Only the server can authorize an active, reviewed adult profile and return eligible contacts. Both members must permit private contact, follow each other, select one another for a limited time and provide fresh samples. An owner, business or staff role does not provide access to private markers.

1. Open **Χάρτης** while signed into FootVers. Select a named friend, choose the duration and explicitly confirm. Speed starts off. A first system permission grant requires a new deliberate start. There is no background sharing or automatic restart.
2. The app binds sharing to the selected public member ID and device lease. Only matching fresh samples are displayed. Elapsed-time clocks enforce the earliest of both fixes, the OS expiry and the local consent deadline. The response time budget includes the network trip and HTTP Date precision. A missing time reference prevents activation.
3. Stop locally before waiting for revocation. Block also stops sharing before the block confirmation. Backgrounding, leaving the view or losing eligibility clears the private view. After an interrupted stop the last accepted sample may remain visible to the other device for up to 30 seconds. On reopening, revoke orphaned device leases without resuming them.
4. App-switcher protection reduces unintended previews. A participant can still capture another screen. iOS ends sharing when it receives a screenshot notification, which arrives after capture. Do not promise screenshot prevention.

Keep sharing disabled until both apps have been verified with synthetic locations, interruptions, stalled replies, changed system clocks, revoked permission, a blocked member, child accounts, sign-out and relaunch. Check overlapping account sessions and separate API processes before rollout. The API currently holds the latest sample in a single process.

### Device notifications

A signed-in fan can open **Ειδοποιήσεις** to review saved choices, enable messages or meetup invitations independently, or stop both. Opening this screen never prompts for permission. Each save requires an explicit selection. The app shows saved server preferences separately because they cannot establish current phone permission, token freshness or delivery. During a pause the stop action is still available. If the server cannot confirm removal, retry before changing accounts.

- **iOS** uses the development entitlement and sandbox token tag for Debug, production for Release. Enable the push capability on the approved app ID and match the provisioning profile before signing. Permission is requested on save. A late delegate callback cannot rebind the next session. A registration timeout may require relaunching the app and saving again.
- **Android** uses Firebase Messaging with automatic initialization and analytics disabled. The repository has no Firebase project configuration. A future approved build must supply the package-matched Firebase Android resources externally, including `google_app_id`, `google_api_key`, `gcm_defaultSenderId` and `project_id`. Keep provider authorization on the server. A generic data message must pass the local permission, sender, saved revision and current OS session checks before the app shows an alert.
- Save again after a token change. No automatic transfer between identities, browser subscriptions or installations. A five-second guest fallback preserves the saved session. On Android this fallback silences local notices. Review the saved choices and explicitly save again after signing in to resume notifications. Confirming a replacement first attempts to remove that session’s alert registration. Signing out revokes the tracked session. Previously handed-off notices may already have reached the phone.

Use the [OS delivery and rollback checklist](../../docs/implementation/footvers-operations.md#native-device-alerts) before enabling either transport. Approval for native notifications is independent of paid placement and location sharing.

### Source compilation

- In `android`, run `gradle --no-daemon --no-configuration-cache assembleDebug` with the Android SDK and unconfigured default hosts. On a credential-free build worker, set `androidComponents.finalizeDsl { it.buildTypes.debug.signingConfig = null }` through a local Gradle init script. Inspect the resulting APK with AAPT2 for package ID, launcher and merged permissions. A successful compilation does not establish signed bundle or device readiness.
- In `ios`, use the Swift compiler to parse `FootVers/*.swift` with the iOS 17 target. Full SwiftUI and Core Location type checking requires the Apple SDK. On a macOS runner generate the project with `sh prepare.sh` and compile a simulator build with `xcodebuild -project FootVers.xcodeproj -scheme FootVers -configuration Debug -destination 'generic/platform=iOS Simulator' CODE_SIGNING_ALLOWED=NO build`.

## Apple App Store packaging

Use a macOS signing runner with Xcode, XcodeGen, the iOS SDK accepted by App Store Connect and a locally provisioned Apple signing identity. The deployment target is iOS 17. Run from `native/footvers/ios`.

- `sh prepare.sh` copies the FootVers icon and logo, club crest and loading poster into the asset catalog, adds the GIF to the app resources and generates the Xcode project and shared scheme.
- Set `FOOTVERS_HOST`, `FOOTVERS_ISSUER`, `FOOTVERS_APP_STORE_ID`, `FOOTVERS_APPLE_TEAM`, `FOOTVERS_BUILD` and optionally `FOOTVERS_VERSION` in the signing environment.
- `sh archive.sh` regenerates the project and creates `build/FootVers.xcarchive`. Export locally with the command below or use Xcode Organizer after approval. Keep the archive and signing material outside source control.

```sh
xcodebuild -exportArchive -archivePath build/FootVers.xcarchive \
  -exportPath build/export -exportOptionsPlist ExportOptions.plist
```

## Google Play packaging

Use JDK 17, Gradle 8.13, Android SDK 36 and the pinned Android Gradle plugin. The minimum Android API is 28. Run from `native/footvers/android`. Configure the upload keystore outside the checkout. Supply `FOOTVERS_UPLOAD_KEYSTORE`, `FOOTVERS_STORE_PASSWORD`, `FOOTVERS_KEY_ALIAS` and `FOOTVERS_KEY_PASSWORD` through the private signing environment. Use the absolute keystore path. Set the approved hostnames, version and a new positive Play version code.

```sh
gradle --no-daemon --no-configuration-cache bundleRelease \
  -PfootversHost="$FOOTVERS_HOST" -PfootversIssuer="$FOOTVERS_ISSUER" \
  -PfootversVersionCode="$FOOTVERS_BUILD" -PfootversVersionName="$FOOTVERS_VERSION"
```

The signed Android App Bundle goes under `build/outputs/bundle/release/`. Release packaging requires configured hosts and signing inputs. There is no publishing plugin or automatic upload.

## Outstanding work before distribution

- On both devices, open and close **Μενού** from a scrolled feed with a live test placement. Confirm there is no reload or position jump. With isolated test accounting, interrupt a partial impression and confirm it needs a fresh continuous interval after dismissal. A previously counted impression must stay counted once and an expired placement must disappear. Repeat with large text, screen readers and a change of account.

- Verify comments on both devices with isolated accounts. Cover pending visibility, blocks, revoked access, posting disabled, mentions and page changes, failed replies and removal during review. A retry in the same editor with unchanged text and parent uses the same comment UUID. Only HTTP 204 confirms deletion. Backgrounding or closing discards local draft state. An in-flight submission may still finish. Refresh before resubmitting after reopening. The OS checks post visibility at request time. Regular comments use the post ID and do not pin a revision.
- Verify focused activity on both devices, including removal after selection, malformed pages, lost acknowledgements, account changes, revoked access, posting controls and pending moderation. Extend multiple-image galleries, clickable mentions, creator history beyond the first page, subscriptions, notifications and real-time message updates. This increment supports picker-based uploads and manual refresh. Camera capture, background uploads and validation of native delivery remain separate work.
- Check feature changes while screens are open, SMS signup and recovery, directory consent and withdrawal, contact authorization, rejected or unfinished media, story expiry, failed upload retries and temporary media cleanup after interruptions on both platforms. Keep the OS media and youth safety gates.
- Keep reporting inactive pending the [urgent case workflow](../../docs/implementation/footvers-operations.md#fan-reports). Verify on both platforms with synthetic posts across both feeds, hidden author IDs, blocked relationships, lost access, changed revisions, duplicate sends, rate limits, interrupted replies and session changes. Check that cancelling sends nothing, switching accounts clears the sheet and neither reporting nor blocking triggers the other. Requests already sent may complete after backgrounding.
- Extend reporting to members, stories, comments, messages and ads. Complete moderation follow-up, accessible contact and terms, and account deletion controls. Confirm the blocking workflow, age policy, privacy disclosures, age ratings, store data declarations and reviewer access before any public submission.
- Verify each signed app on physical devices, including cold and warm links, expired and replayed returns, wrong issuer and role, shared family phones, disabled members, retained player sessions, foreground privacy, failed logout, accessibility and offline recovery. Use isolated data and fake services.
- Validate archives, store artwork, names and identifiers, provisioning, app-link ownership and current store requirements before TestFlight or Play internal distribution. Store uploads and production activation are separate authorized actions.

Platform references include [Apple associated domains](https://developer.apple.com/documentation/xcode/supporting-associated-domains), [Android App Links](https://developer.android.com/training/app-links/configure-assetlinks), [Apple app distribution](https://developer.apple.com/documentation/xcode/distributing-your-app-for-beta-testing-and-releases/), [Android signing](https://developer.android.com/studio/publish/app-signing), [Apple review guidelines](https://developer.apple.com/app-store/review/guidelines/) and [Google Play user-generated content](https://support.google.com/googleplay/android-developer/answer/9876937).
