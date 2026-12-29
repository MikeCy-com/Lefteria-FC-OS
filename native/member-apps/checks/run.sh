#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
cat > "$temp/BuildConfig.java" <<'JAVA'
package cy.lefteria.member;
final class BuildConfig {
    static final String CLUB = "https://club.example.invalid";
    static final String SCHOOL = "https://school.example.invalid";
}
JAVA
java --module jdk.compiler/com.sun.tools.javac.Main -d "$temp" "$temp/BuildConfig.java" \
    android/src/main/java/cy/lefteria/member/Handoff.java checks/HandoffChecks.java \
    android/src/main/java/cy/lefteria/member/ClassroomOwner.java checks/ClassroomChecks.java
java -cp "$temp" cy.lefteria.member.HandoffChecks
java -cp "$temp" cy.lefteria.member.ClassroomChecks
java --module jdk.compiler/com.sun.tools.javac.Main -d "$temp" \
    android/src/clubOS/java/cy/lefteria/member/FootVersEntry.java android/checks/FootVersEntryChecks.java \
    android/src/clubOS/java/cy/lefteria/play/PlayDecision.java android/checks/PlayDecisionChecks.java
java -cp "$temp" cy.lefteria.member.FootVersEntryChecks
java -cp "$temp" cy.lefteria.play.PlayDecisionChecks
python3 - <<'PY'
from pathlib import Path
import json, plistlib, xml.etree.ElementTree as ET
for path in Path('android/src').rglob('*.xml'): ET.parse(path)
for path in ['ios/Info.plist','ios/Member.entitlements']: plistlib.loads(Path(path).read_bytes())
for role in ['os','playerx']:
    folder=Path('associations')/role
    app='cy.lefteria.'+role
    apple=json.loads((folder/'apple-app-site-association.template').read_text())['applinks']['details'][0]
    assert apple['appIDs']==['APP_ID_PREFIX.'+app]
    assert [entry['/'] for entry in apple['components']]==(['/auth/start','/auth/callback'] if role=='playerx' else ['/app/open','/app/playerx/authorize'])
    assert json.loads((folder/'assetlinks.json.template').read_text())[0]['target']['package_name']==app
    assert app in Path('android/build.gradle').read_text() and app in Path('ios/project.yml').read_text()
assert '/app/open' in Path('android/src/clubOS/AndroidManifest.xml').read_text()
assert '/app/open' not in Path('android/src/playerx/AndroidManifest.xml').read_text()
print('Application identity and link manifests passed')
# A submitted answer can change the next coaching prompt. The result screens
# must use server feedback and fetch a new plan before showing the tutor again.
for path,anchor,source,refresh in [
    ('android/src/playerx/java/cy/lefteria/member/Reading.java','ReadingLesson.Feedback answer =','answer.',
     'ui.primary("Ενημέρωση διαδρομής",() -> load(step.position()))'),
    ('ios/PlayerX/ReadingView.swift','private func feedback(','result.',
     'action("Ενημέρωση διαδρομής",true) { model.readingList(item.position) }'),
]:
    earlier,feedback=Path(path).read_text().split(anchor,1)
    feedback=feedback.split('\n    }',1)[0]
    assert '.challenge' in earlier and '.challenge' not in feedback, path
    assert all(source+field in feedback for field in ('explanation','reminder','reflection')), path
    assert refresh in feedback, path
print('PlayerX post-answer feedback and tutor refresh passed')
PY
python3 checks/branding.py
python3 checks/intro.py

java --module jdk.compiler/com.sun.tools.javac.Main -d "$temp" \
    android/src/playerx/java/cy/lefteria/member/PitchPlan.java \
    android/src/playerx/java/cy/lefteria/member/FilmPoints.java checks/ReadingChecks.java
java -cp "$temp" cy.lefteria.member.ReadingChecks
if command -v swiftc >/dev/null 2>&1; then
    swiftc -D PLAYER_X ios/Sources/MemberAPI.swift ios/PlayerX/ReadingLesson.swift ios/PlayerX/ReadingGuide.swift \
        checks/ReadingLessonChecks.swift -o "$temp/reading-checks"
    "$temp/reading-checks"
    swiftc ios/Sources/AppStoreRelease.swift checks/StoreReleaseChecks.swift -o "$temp/store-checks"
    "$temp/store-checks"
fi
