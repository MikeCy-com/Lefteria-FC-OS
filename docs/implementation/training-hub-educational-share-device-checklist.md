# Training Hub badge sharing: device acceptance

Tracks [#682](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/682). If file sharing is supported but the browser says the original tap is no longer active after the fresh authorization response, the preview stays open and offers **Αποθήκευση εικόνας**. Saving is a separate action with its own authorization check. The app does not download, copy, or share automatically. A generic browser denial does not prove that the tap expired. See the [Web Share API activation requirement](https://www.w3.org/TR/web-share/#share-method).

## Before enabling sharing on a release candidate

Physical-device checks: **not run**. Use isolated preview only, a synthetic verified adult Fan with an earned badge, and an eligible guardian test account where that flow is available. Do not use real member details, upload an image, or publish externally.

| Device | Browser and launch mode | Native sheet, installed targets, Save fallback |
| --- | --- | --- |
| iOS | Safari and installed PWA | Not run |
| Android | Chrome and installed PWA | Not run |

For each case, record OS/browser versions, launch mode, the preview release SHA, measured authorization delay, and observed outcomes:

1. With a normal response, open Story and Post previews and tap **Κοινοποίηση**. Record whether the sheet opens and whether installed Instagram or TikTok is offered. Dismiss without posting; confirm there is no download or clipboard action. Availability varies by device and installed apps.
2. Hold the fresh authorization response in an isolated test until the original activation has ended. Confirm there is no automatic export. If the browser exposes lost activation, confirm the save guidance and retained preview. Tap **Αποθήκευση εικόνας** explicitly and verify a new authorization request and the expected PNG dimensions, with no learner details. Do not expect native platform availability to be inferred by the app.
3. Repeat with permission withdrawn or the simulated paid entitlement refunded while authorization is in progress. Verify the denied preview is cleared and no share, download, or clipboard action occurs. Repeat while switching roles or backgrounds, then explicitly retry only with the correct authenticated test account.

Automated tests use synthetic activation and authorization, not a physical share sheet or a platform connection. The feature remains off where it was off before.
