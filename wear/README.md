# Lefteria match clock for Wear OS

This standalone Android watch app connects to the club API over HTTPS. It supports Wear OS devices running Android API 30 or later. The authenticated coach starts the match on the phone. The watch displays elapsed time, the next substitution and its players, and sends a one-tap confirmation back to the same match.

## Build and pair

Install Android SDK Platform 35, JDK 17 and Gradle 8.11.1. Build with the HTTPS origin of the intended club installation.

```sh
gradle -p wear assembleDebug -PclubOrigin=https://your-club.example
adb install -r wear/build/outputs/apk/debug/wear-debug.apk
```

The APK filename can reflect the Gradle root project name. Use the generated APK under `wear/build/outputs/apk/debug/` when installing on a test watch. The default origin deliberately has no server. Release signing and store distribution are handled by the club.

1. Enable existing mobile OTP session tracking in the target environment. The coach signs in with a fresh tracked session and starts the match timer.
2. Open **Λευτεριά · Αγώνας** on the watch, select **Σύνδεση αγώνα** and allow notifications. Enter the six groups of four characters shown on the watch in **Ρολόι προπονητή** in the phone's active match. Only this fingerprint is displayed. The 256-bit credential stays encrypted with an Android Keystore key.
3. During the match the watch checks the authoritative state every five seconds while its user-started foreground service is running. A notification announces a due substitution. Tap **Έγινε** on the unlocked watch to send its exact step and version. The phone can confirm the same step safely.
4. Use **Αποσύνδεση ρολογιού** on the phone to revoke immediately. Stopping on the watch erases its credential. The next pairing generates a new code. Full time, coach sign-out, team authorization changes and the earlier of four hours or coach session expiry also end access.

Notifications show generic text. Player names and shirt numbers appear in the open app. Connectivity and Wear OS background scheduling affect how quickly changes arrive. An unavailable server clears the player display and disables confirmation. The service refreshes the match after reconnecting. There is no native push provider credential or background auto-start requirement.
