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
    android/src/main/java/cy/lefteria/member/ClubAgenda.java checks/ClubAgendaChecks.java \
    android/src/main/java/cy/lefteria/member/ClubAnnouncements.java \
    android/src/main/java/cy/lefteria/member/ClubDay.java checks/ClubDayChecks.java \
    android/src/main/java/cy/lefteria/member/ClubRoster.java \
    android/src/main/java/cy/lefteria/member/ClubChat.java checks/ClubDirectoryChecks.java \
    android/src/main/java/cy/lefteria/member/ClubPrivate.java checks/ClubPrivateChecks.java \
    android/src/main/java/cy/lefteria/member/ClubPolls.java checks/ClubPollChecks.java \
    android/src/main/java/cy/lefteria/member/ClubReports.java checks/ClubReportChecks.java \
    android/src/main/java/cy/lefteria/member/ClubCoachFeedback.java checks/ClubCoachFeedbackChecks.java \
    android/src/main/java/cy/lefteria/member/SchoolNotices.java checks/SchoolNoticeChecks.java \
    android/src/playerx/java/cy/lefteria/member/PlayerProgress.java checks/PlayerProgressChecks.java \
    android/src/main/java/cy/lefteria/member/MemberNavigation.java checks/NavigationChecks.java \
    android/src/main/java/cy/lefteria/member/MemberForm.java checks/MemberFormChecks.java \
    android/src/main/java/cy/lefteria/member/ClubFinance.java \
    android/src/main/java/cy/lefteria/member/ClubMatch.java checks/ClubMatchChecks.java \
    android/src/main/java/cy/lefteria/member/ClubLineup.java checks/ClubLineupChecks.java \
    android/src/main/java/cy/lefteria/member/ClubTraining.java checks/ClubTrainingChecks.java \
    android/src/main/java/cy/lefteria/member/ClubParticipation.java checks/ClubParticipationChecks.java \
    android/src/main/java/cy/lefteria/member/ClubAwards.java checks/ClubAwardsChecks.java \
    android/src/main/java/cy/lefteria/member/ClubRotation.java checks/ClubRotationChecks.java \
    android/src/main/java/cy/lefteria/member/Handoff.java checks/HandoffChecks.java \
    android/src/main/java/cy/lefteria/member/ClassroomOwner.java checks/ClassroomChecks.java
java -cp "$temp" cy.lefteria.member.HandoffChecks
java -cp "$temp" cy.lefteria.member.ClassroomChecks
java -cp "$temp" cy.lefteria.member.ClubAgendaChecks
java -cp "$temp" cy.lefteria.member.ClubDayChecks
java -cp "$temp" cy.lefteria.member.ClubDirectoryChecks
java -cp "$temp" cy.lefteria.member.ClubPrivateChecks
java -cp "$temp" cy.lefteria.member.ClubPollChecks
java -cp "$temp" cy.lefteria.member.ClubReportChecks
java -cp "$temp" cy.lefteria.member.ClubCoachFeedbackChecks
java -cp "$temp" cy.lefteria.member.SchoolNoticeChecks
java -cp "$temp" cy.lefteria.member.MemberFormChecks
java -cp "$temp" cy.lefteria.member.PlayerProgressChecks
java -cp "$temp" cy.lefteria.member.NavigationChecks
java -cp "$temp" cy.lefteria.member.ClubMatchChecks
java -cp "$temp" cy.lefteria.member.ClubLineupChecks
java -cp "$temp" cy.lefteria.member.ClubTrainingChecks
java -cp "$temp" cy.lefteria.member.ClubParticipationChecks
java -cp "$temp" cy.lefteria.member.ClubAwardsChecks
java -cp "$temp" cy.lefteria.member.ClubRotationChecks
if command -v swiftc >/dev/null 2>&1; then
    swiftc ios/PlayerX/PlayerProgress.swift checks/PlayerProgressChecks.swift -o "$temp/playerProgress"
    "$temp/playerProgress"
    swiftc ios/Sources/MemberNavigation.swift checks/NavigationChecks.swift -o "$temp/navigation"
    "$temp/navigation"
    swiftc ios/Sources/SchoolNotices.swift checks/SchoolNoticeChecks.swift -o "$temp/notices"
    "$temp/notices"
    swiftc ios/Sources/MemberForm.swift checks/MemberFormChecks.swift -o "$temp/forms"
    "$temp/forms"
    swiftc ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift ios/Sources/ClubAnnouncements.swift checks/ClubAgendaChecks.swift -o "$temp/agenda"
    "$temp/agenda"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        checks/ClubDayChecks.swift -o "$temp/day"
    "$temp/day"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubChat.swift checks/ClubDirectoryChecks.swift -o "$temp/directory"
    "$temp/directory"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubChat.swift ios/Sources/ClubPrivate.swift checks/ClubPrivateChecks.swift -o "$temp/private-chat"
    "$temp/private-chat"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubPolls.swift checks/ClubPollChecks.swift -o "$temp/polls"
    "$temp/polls"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubCoachFeedback.swift ios/Sources/ClubReports.swift checks/ClubReportChecks.swift -o "$temp/reports"
    "$temp/reports"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubCoachFeedback.swift checks/ClubCoachFeedbackChecks.swift -o "$temp/coach-feedback"
    "$temp/coach-feedback"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubMatch.swift checks/ClubMatchChecks.swift -o "$temp/match"
    "$temp/match"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubMatch.swift ios/Sources/ClubLineup.swift checks/ClubLineupChecks.swift -o "$temp/lineup"
    "$temp/lineup"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubMatch.swift ios/Sources/ClubRotation.swift checks/ClubRotationChecks.swift -o "$temp/rotation"
    "$temp/rotation"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubTraining.swift checks/ClubTrainingChecks.swift -o "$temp/training"
    "$temp/training"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubParticipation.swift checks/ClubParticipationChecks.swift -o "$temp/participation"
    "$temp/participation"
    swiftc -whole-module-optimization ios/Sources/MemberAPI.swift ios/Sources/ClubAgenda.swift \
        ios/Sources/ClubAnnouncements.swift ios/Sources/ClubFinance.swift ios/Sources/ClubDay.swift \
        ios/Sources/ClubCoachFeedback.swift ios/Sources/ClubReports.swift ios/Sources/ClubAwards.swift checks/ClubAwardsChecks.swift -o "$temp/awards"
    "$temp/awards"
else
    echo "Swift calendar checks skipped (swiftc unavailable)"
fi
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
android = '{http://schemas.android.com/apk/res/android}'
for client in ('clubOS', 'playerx'):
    manifest=ET.parse(f'android/src/{client}/AndroidManifest.xml')
    entry=manifest.find('./application/activity[@'+android+'name="cy.lefteria.member.MemberActivity"]')
    assert entry is not None
    paths={item.get(android+'path') for item in entry.findall('./intent-filter/data')}
    assert ('/app/open' in paths) == (client=='clubOS')
    assert entry.get(android+'enableOnBackInvokedCallback')=='true'
    if client=='clubOS':
        assert entry.get(android+'exported')=='true'
    else:
        assert '/auth/start' in paths
print('Application identity and link manifests passed')
# A submitted answer can change the next coaching prompt. The result screens
# must use server feedback and fetch a new plan before showing the tutor again.
for path,anchor,source,refresh in [
    ('android/src/playerx/java/cy/lefteria/member/Reading.java','ReadingLesson.Feedback answer =','answer.',
     'ui.button("Ενημέρωση διαδρομής",() -> load(step.position()))'),
    ('ios/PlayerX/ReadingView.swift','private func feedback(','result.',
     'action("Ενημέρωση διαδρομής") { model.readingList(item.position) }'),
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
