# ZEV Android preview

This test APK opens the existing Greek admin overview at [Hostinger preview](https://srv1649602.hstgr.cloud:8443/admin). It requires a preview staff login and a network connection. Its own application ID and cookie store keep it separate from installed member or watch apps. Installing the APK does not update the server. The server must also have the matching overview deployed.

## Install and test

Use an Android 12 or later phone with current Android System WebView, an on-device speech recognizer and an installed offline text-to-speech voice for Greek or US English. Device support varies. The initial check detects the Android recognition service and offline output voice. Missing local speech models can still cause the first turn to fail. Install the language in Android speech settings and reopen the dashboard.

1. Install the debug APK on a test phone and open **ZEV · Preview**. Sign in with an authorized test account.
2. On **Επισκόπηση**, choose **Συνεχής συνομιλία**. Confirm the native prompt and grant microphone access while using the app. Check that the first turn starts when Android returns to the overview.
3. Say “Zev” alone and wait for the personalized English greeting. Ask a read-only question within 20 seconds. Repeat “Zev” before the next request. Verify that recording stops before playback, resumes after each reply or silence and continues beyond five minutes. Stop, background, lock or leave the overview and verify that the microphone stays off. Repeat in five-minute mode and verify it expires. Cancel while the permission prompt is open and verify that a late permission result cannot restart speech.
4. Repeat with microphone permission denied, an unsupported voice and a missing language pack. Verify the written assistant remains usable. Check that actions requiring confirmation still require review on screen.

The native bridge accepts messages only from the preview origin's top-level `/admin` and `/admin/zev` pages (with optional trailing slash). On-device mode uses Android recognition and locally installed voices. Only recognized text goes to the assistant. Continuous mode has no session time limit while turns continue. A minute without any active turn clears local consent, as do stopping, leaving both allowed conversation pages and errors other than silence.

The optional private server mode requires a configured preview service and a separate native consent prompt even if Android already allows microphone access. In this mode the app sends each spoken turn and the reply text to the club server for recognition and speech playback. The capture limit is 20 seconds per turn. Both modes are foreground only.

On the updated overview, choose a language and select **Αυτόματη ακρόαση** once. Confirm the native disclosure and grant microphone access. In a quiet room, say “Zev” once. The device saves a sound pattern for this account, discards the recording and greets you. Ask a question within 20 seconds. Check that unrelated sounds after the reply produce no server calls. The device remembers the account and selected language. Automatic mode compares short sounds locally. It cannot verify speaker identity, and similar words may wake it. Return to the visible overview as the same authorized user and verify that capture resumes without another prompt. Locking, switching apps or leaving the overview must end recording. If playback is blocked, tap **Μίλησε στον ZEV** to unlock it. Say “Zev”, wait for the greeting, then say “stop listening” or “σταμάτα”, or press **Διακοπή φωνής**, and verify that another visit stays silent. Try a different user, revoked microphone permission and expired login. None may silently reactivate the previous user's choice.

Verify private mode separately. Cancel the private prompt and confirm no capture starts. Start again, accept, grant microphone access, then say “Zev”, wait for the greeting, then test a short spoken question and playback. Stop, background, or leave the overview and confirm the microphone indicator disappears. Reopening requires fresh consent. The WebView must deny other origins, child frames, settings/nested/lookalike paths, cameras and mixed camera/microphone requests. A full reload ends the native session; an eligible same-document transition between the two allowed conversation pages can preserve it. Native speech presentation begins on Android’s actual utterance-start callback, not when speech is merely queued. Test late callbacks after cancellation, backgrounding and route exit on the device.

## Build

Use JDK 17, Gradle 9.6.0 and Android SDK Platform 36 with Build Tools 36.0.0. From the repository root run

```sh
out="$(mktemp -d)"
javac -d "$out" phone/src/main/java/cy/lefteria/zev/preview/VoicePolicy.java phone/checks/VoicePolicyChecks.java
java -cp "$out" cy.lefteria.zev.preview.VoicePolicyChecks
gradle --no-daemon -p phone assembleDebug
"$ANDROID_HOME/build-tools/36.0.0/apksigner" verify --verbose --print-certs phone/build/outputs/apk/debug/*.apk
adb install -r phone/build/outputs/apk/debug/*.apk
```

The **ZEV Android preview** workflow verifies the package signature and retains the debug APK for 14 days. A new CI runner can sign with a different temporary key. If Android rejects an upgrade because of that signature, uninstall only **ZEV · Preview** before installing the new test APK. This clears its test login.
