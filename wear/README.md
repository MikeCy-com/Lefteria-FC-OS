# Lefteria match clock for Wear OS

This standalone Android watch app connects to the club API over HTTPS. It supports Wear OS devices running Android API 30 or later. The authenticated coach starts the match on the phone. The watch displays elapsed time, the next substitution and its players, and sends a one-tap confirmation back to the same match.

## Build and pair

Install Android SDK Platform 35, Build Tools 36.0.0, JDK 17 and Gradle 9.6.0. Build with the HTTPS origin of the intended club installation.

```sh
gradle -p wear assembleDebug -PclubOrigin=https://your-club.example
adb install -r wear/build/outputs/apk/debug/*.apk
```

The default origin deliberately has no server. Release signing and store distribution are handled by the club.

The GitHub Actions **Rewrite build** workflow provides a debug-signed APK for isolated staging as `lefteria-match-watch-staging-debug-<commit>` for 14 days.

1. The club enables mobile session tracking before the coach signs in. With root Compose use `MOBILE_TRAINING_SESSION_TRACKING_ENABLED=true`. The isolated preview already enables tracking and requires separately provisioned staging OTP delivery. The assigned Academy coach signs in with a fresh OTP, selects today's match and confirms the children who are present.
2. Open **Λευτεριά · Αγώνας** on the watch, select **Σύνδεση αγώνα** and allow notifications. On the phone, open **Ρολόι προπονητή** in the match clock and enter the six groups of four characters shown on the watch. The watch waits at 00:00 until the coach taps **Έναρξη στη σέντρα** on the phone. Pairing also remains available during play and at a pause that day. Only the fingerprint is displayed. The 256-bit credential stays encrypted with an Android Keystore key.
3. During the match the watch checks the authoritative state every five seconds while its user-started foreground service is running. A notification announces a due substitution. Tap **Έγινε** on the unlocked watch to send its exact step and version. The phone can confirm the same step safely.
4. Use **Αποσύνδεση ρολογιού** on the phone to revoke immediately. Stopping on the watch erases its credential. The next pairing generates a new code. Full time, coach sign-out, team authorization changes and the earlier of four hours or coach session expiry also end access.

Notifications show generic text. Player names and shirt numbers appear in the open app. Connectivity and Wear OS background scheduling affect how quickly changes arrive. An unavailable server clears the player display and disables confirmation. The service refreshes the match after reconnecting. There is no native push provider credential or background auto-start requirement.

## Run an Academy training session

Open the published training session for today in the assigned coach’s phone calendar. Open **Χρονόμετρο προπόνησης και ρολόι**, then **Ρολόι προπονητή**. On Wear OS choose **Προπόνηση**, then **Σύνδεση προπόνησης**. Enter the watch’s six groups of characters on the phone.

The clock uses the saved session builder sequence, including each exercise title and its allocated minutes. It takes a snapshot at the start so other edits do not reorder a live training. A coach can start, pause, resume, skip a drill, or finish from either device. At the end of a timed exercise the watch alerts the coach and waits in a break until the coach starts the next exercise. A recovery exercise in the plan runs for its saved duration. The final exercise prompts the coach to complete the session.

If the coach advances to another drill on the phone, the paired watch announces the name saved in the builder when it receives the new running step. When the preceding break already named that drill, or the coach advanced it on the watch, the transition is quiet. Joining halfway through a drill, repeated polls and resuming the same drill also stay quiet.

Training uses its own limited credential, notification channels and server clock. The watch polls every five seconds while monitoring is active. The private, expandable break notification names the next saved drill, and a recovery alert names the current recovery exercise. The lock-screen version uses generic text and carries no action. Offline devices cannot submit changes. Reopening the session retrieves the server's current step; disconnection, cancellation, a revoked session or a changed team assignment remove access.
