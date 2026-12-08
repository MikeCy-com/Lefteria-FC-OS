#!/usr/bin/env bash
set -euo pipefail

repo=$(pwd)
scratch=$(mktemp -d "${RUNNER_TEMP:-/tmp}/wear-emulator.XXXXXX")
emulator_pid=''
fixture_pid=''
export ANDROID_AVD_HOME="$scratch/avds"
export ANDROID_SERIAL=emulator-5554
export PATH="$ANDROID_HOME/cmdline-tools/latest/bin:$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$PATH"
cleanup() {
  if [[ -n "$emulator_pid" ]]; then kill "$emulator_pid" 2>/dev/null || true; fi
  if [[ -n "$fixture_pid" ]]; then kill "$fixture_pid" 2>/dev/null || true; fi
}
trap cleanup EXIT

image='system-images;android-35-ext15;android-wear;x86_64'
timeout 8m sdkmanager 'platform-tools' 'emulator' 'platforms;android-35' 'build-tools;35.0.0' "$image"
emulator -accel-check
mkdir -p "$ANDROID_AVD_HOME"
profile=$(avdmanager list device -c | awk 'tolower($0) ~ /wear.*round/ && !choice {choice=$0} END {print choice}')
test -n "$profile"
printf 'no\n' | avdmanager create avd -n match-watch -k "$image" -d "$profile"
emulator -avd match-watch -port 5554 -no-window -no-audio -no-snapshot -no-boot-anim -no-metrics \
  -gpu swiftshader_indirect -accel on -cores 2 -memory 2048 > "$scratch/emulator.log" 2>&1 &
emulator_pid=$!

# Install test-only manifest and resources in a temporary copy. The distributable
# watch project keeps its own HTTPS origin and Android's normal trust configuration.
mkdir -p "$scratch/watch/src/androidTest/java/cy/lefteria/rotation" \
  "$scratch/watch/src/debug/res/raw" "$scratch/watch/src/debug/res/xml"
cp "$repo/wear/build.gradle" "$repo/wear/settings.gradle" "$scratch/watch/"
cp -R "$repo/wear/src/main" "$scratch/watch/src/"
cp "$repo/ops/wear/WatchSmoke.java" "$scratch/watch/src/androidTest/java/cy/lefteria/rotation/"
cat >> "$scratch/watch/build.gradle" <<'GRADLE'
android.defaultConfig.testInstrumentationRunner = 'cy.lefteria.rotation.WatchSmoke'
GRADLE
cd "$scratch"
umask 077
openssl req -x509 -newkey rsa:2048 -sha256 -nodes -days 1 -subj '/CN=Disposable Watch Fixture CA' \
  -addext 'basicConstraints=critical,CA:TRUE' -keyout ca.key -out watch/src/debug/res/raw/test_ca.pem 2>/dev/null
openssl req -new -newkey rsa:2048 -nodes -subj '/CN=localhost' -keyout tls.key -out tls.csr 2>/dev/null
printf '%s\n' 'subjectAltName=DNS:localhost' 'basicConstraints=CA:FALSE' 'extendedKeyUsage=serverAuth' > tls.ext
openssl x509 -req -days 1 -sha256 -in tls.csr -CA watch/src/debug/res/raw/test_ca.pem \
  -CAkey ca.key -CAserial "$scratch/ca.srl" -CAcreateserial -extfile tls.ext -out tls.pem 2>/dev/null
cat > watch/src/debug/AndroidManifest.xml <<'XML'
<manifest xmlns:android="http://schemas.android.com/apk/res/android">
  <application android:networkSecurityConfig="@xml/test_network" />
</manifest>
XML
cat > watch/src/debug/res/xml/test_network.xml <<'XML'
<network-security-config>
  <domain-config cleartextTrafficPermitted="false"><domain>localhost</domain>
    <trust-anchors><certificates src="@raw/test_ca" /></trust-anchors>
  </domain-config>
</network-security-config>
XML

timeout 10m gradle --no-daemon -p watch assembleDebug assembleDebugAndroidTest -PclubOrigin=https://localhost:18443
python3 "$repo/ops/wear/match-fixture.py" &
fixture_pid=$!
if ! timeout 5m bash -c 'adb wait-for-device && until [[ $(adb shell getprop sys.boot_completed | tr -d "\r") == 1 ]]; do sleep 3; done'; then
  tail -45 "$scratch/emulator.log"
  exit 1
fi
# A booted Wear emulator defaults to its charging cradle. On Wear OS 5.1 the
# charging Activity takes the foreground even on an unlocked interactive screen.
# Simulate a coach wearing an unplugged, charged watch before finishing setup.
adb emu power ac off
adb emu power capacity 85
adb emu power status discharging
adb shell dumpsys battery unplug
adb shell dumpsys battery set level 85
adb shell dumpsys battery set status 3
adb shell pm list features | tr -d '\r' | grep -Fx 'feature:android.hardware.type.watch'
adb shell settings put global device_provisioned 1
adb shell settings put secure user_setup_complete 1
adb shell settings put secure wearable_setup_complete 1
adb shell settings put global heads_up_notifications_enabled 0
adb shell settings put system screen_off_timeout 600000
adb shell input keyevent KEYCODE_WAKEUP
adb shell wm dismiss-keyguard
adb reverse tcp:18443 tcp:18443
adb install -g watch/build/outputs/apk/debug/*.apk
adb install watch/build/outputs/apk/androidTest/debug/*.apk
# sys.boot_completed can precede the current user's unlocked, credential-ready state.
timeout 60s bash -c 'until adb shell am get-started-user-state 0 | tr -d "\r" | grep -q RUNNING_UNLOCKED; do sleep 1; done'
adb shell dumpsys battery | tr -d '\r' > battery.txt
grep -Eq '^[[:space:]]*AC powered:[[:space:]]*false[[:space:]]*$' battery.txt
grep -Eq '^[[:space:]]*USB powered:[[:space:]]*false[[:space:]]*$' battery.txt
grep -Eq '^[[:space:]]*Wireless powered:[[:space:]]*false[[:space:]]*$' battery.txt
grep -Eq '^[[:space:]]*status:[[:space:]]*3[[:space:]]*$' battery.txt
adb shell input keyevent KEYCODE_WAKEUP
adb shell wm dismiss-keyguard
# On a cold Wear 5.1 image, the first-run wizard asynchronously opens its
# own ExitActivity and returns to the system watch face after user setup. A
# foreground app launched earlier loses focus even when the screen is unlocked.
if ! timeout 2m bash -c 'until adb shell dumpsys window | grep -E "mCurrentFocus=.*com.google.android.wearable.sysui/.*SysUiActivity" >/dev/null; do sleep 1; done'; then
  adb shell dumpsys window | grep -E 'mCurrentFocus=|mFocusedApp=' || true
  exit 1
fi
if ! timeout 5m adb shell am instrument -w -r cy.lefteria.rotation.test/cy.lefteria.rotation.WatchSmoke | tee result.txt ||
   ! grep -F 'INSTRUMENTATION_CODE: -1' result.txt; then
  # Record foreground components and lifecycle events only. Never dump the pairing code or HTTP headers.
  adb shell dumpsys window | grep -E 'mCurrentFocus=|mFocusedApp=' || true
  adb logcat -d -b events -s wm_on_create_called wm_on_resume_called wm_on_paused_called wm_on_destroy_called | tail -30 || true
  exit 1
fi
grep -F 'pairing and one substitution confirmed' result.txt
test "$(cat confirmation-count)" = 1
test "$(cat training-confirmation-count)" = 1
for screenshot in wear-next-change.png wear-training-break.png wear-training-drill.png; do
  adb exec-out run-as cy.lefteria.rotation cat "files/$screenshot" > "$RUNNER_TEMP/$screenshot"
done
python3 - "$RUNNER_TEMP/wear-next-change.png" "$RUNNER_TEMP/wear-training-break.png" "$RUNNER_TEMP/wear-training-drill.png" <<'PY'
from pathlib import Path
import struct
import sys
for path in sys.argv[1:]:
    image = Path(path).read_bytes()
    assert image[:8] == b'\x89PNG\r\n\x1a\n' and min(struct.unpack('>II', image[16:24])) >= 200, path
PY
