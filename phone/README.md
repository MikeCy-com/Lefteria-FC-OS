# ZEV Android preview

This test APK opens the existing Greek admin overview at [Hostinger preview](https://srv1649602.hstgr.cloud:8443/admin). It requires a preview staff login and a network connection. Its own application ID and cookie store keep it separate from installed member or watch apps. Installing the APK does not update the server. The server must also have the matching overview deployed.

## Install and test

Use an Android 12 or later phone with current Android System WebView, an on-device speech recognizer and an installed offline text-to-speech voice for Greek or US English. Device support varies. The initial check detects the Android recognition service and offline output voice. Missing local speech models can still cause the first turn to fail. Install the language in Android speech settings and reopen the dashboard.

1. Install the debug APK on a test phone and open **ZEV · Preview**. Sign in with an authorized test account.
2. On **Επισκόπηση**, choose **Συνεχής συνομιλία**. Confirm the native prompt and grant microphone access while using the app. Check that the first turn starts when Android returns to the overview.
3. Ask a read-only question. Verify that recording stops before playback, resumes after each reply or silence and continues beyond five minutes. Stop, background, lock or leave the overview and verify that the microphone stays off. Repeat in five-minute mode and verify it expires. Cancel while the permission prompt is open and verify that a late permission result cannot restart speech.
4. Repeat with microphone permission denied, an unsupported voice and a missing language pack. Verify the written assistant remains usable. Check that actions requiring confirmation still require review on screen.

The native bridge accepts messages only from the preview origin's top-level dashboard. It uses Android on-device recognition and locally installed voices, with no background service. The recognized text goes to the existing assistant. The app does not save audio or transmit it to the club API. Continuous mode has no session time limit while turns continue. A minute without any active turn clears native consent, as do stopping, leaving the overview and errors other than silence.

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
