# Mobile launch and installed crest

## Scope and compatibility

#996 • Local branch `codex/admin-workflows` at base and HEAD `a8aa13ab5d4d290e84e61100cb3368b900d5efde`, plus earlier uncommitted admin changes. At scope review GitHub main matched that revision. No open PR was returned. The baseline policy, rewrite build and browser UI push workflows had succeeded. New changes have no hosted CI or release sign-off.

Both Engineering and Delivery managers agreed to the crest and launch change. Their timing review required immediate session bootstrap, an animation only on the initial bare `/app` entry, direct access for sign-in and deep links, and offline recovery without replay. The coordinator owned the app layout and motion, visible brand copy, published icons and the tests. No grants, service worker scope, payment behavior, providers, database, deployment or device storage changes were authorized by this change.

## Installed icon

The deployed member manifest already used crest artwork. The testing site still returned the old block-letter artwork at `/os/icon-192.png` and `/os/app-icon.svg`. The three legacy icons in the checkout included `/os/icon-512.png`. The POS manifest and terminal explicitly selected the old icons. The exact image cached on an individual phone was not inspected.

- Both install manifests and the Apple touch link now select the official dove crest with a content revision in the URL. The two PNG assets use the existing opaque black surround. The 512 px entry supports maskable launchers.
- Both legacy PNG files are byte-for-byte copies of the corresponding official assets. The legacy SVG matches the club SVG. The embedded artwork is checked against the club logo. Previous icon addresses remain valid for older launchers.
- The member and cashier install IDs, start destinations, scopes, names and push registrations remain stable. Internal package, token, test and database identifiers retain their original names. User-visible references to the old brand have been removed from the frontend copy and titles.

## Opening sequence

The original transparent club crest stays in its own layer. A separate SVG draws the pitch behind it. The field markings fade in as a football rolls across the grass. Its travel and rotation use the same easing and the rotation follows distance divided by ball radius. Portrait and landscape paths keep the ball clear of the crest. The existing 900 ms reveal and 160 ms exit stay unchanged.

The sequence starts on the initial bare `/app` entry. Hydration counts elapsed motion. The existing session check starts immediately. The ball continues to roll during a slow reply while the crest stays in place. The app fades straight into the destination. Covered controls are inert. Once ready, a tap, the keyboard skip button or Escape dismisses the welcome. The accessibility name and focus outline remain available without visible promotional copy. Query destinations, sign-in, reduced motion, backgrounding and connectivity loss bypass the animated hold.

A failed request before or after hydration releases the welcome. While authentication is pending the standard loading view uses the byte-identical official crest from `/club/logo512.png`. A failure of both assets shows a plain loading status until the application is ready. Offline instructions still take priority. There are no new external assets, analytics, dependencies or changes to the authentication or installation contracts.

## Verification

The local production build passed. Chrome checked the pitch and crest at 320 × 568, 390 × 844, 844 × 390 and 1440 × 900. The earlier production browser exercise covered guest entry, actual tap and Escape, delayed session, reduced motion, failed image, failure of both images, sign-in, query links and reconnection. Duplicate online signals caused one session check. A separate run covered service worker restart and offline deep links. The icon regression checks compare the image bytes.

The updated mobile browser check verifies the unchanged crest, background pitch and independent ball travel and rotation during a delayed session. The local preview in `.runtime/field/Welcome.html` replays on click. Its WebM uses 27 frames at 25 fps from the server-rendered app with JavaScript disabled for capture, advancing the CSS animation at each sampled time. The clip fades to black and returns to a still crest for inspection. The actual app fades into the current destination. Chrome decoded the 780 × 1688 clip and replayed it. The comparison gallery is in `.runtime/overview/Review.html`. See [the role review](role-ui-refresh.md) for role coverage and limitations.

## Release boundary

This change is local and uncommitted. Hostinger still has the earlier deployment. No persistent data or production services were changed. Verify both a new and an existing installation on physical Android and iOS devices after an approved testing deployment. An existing launcher may retain an earlier image until it refreshes or the shortcut is added again. A fragment-only link can show the initial server frame before the browser supplies the hash at hydration. No animated hold is applied to those links once the app mounts.
