# PlayerX and ΛΕΥΤΕΡΙΑ FC OS

Two installable apps share native source and the OS API. The Android flavors render Android views. The iOS schemes render SwiftUI. Each app has a different identity, protected credential store and verified links. No embedded browser, shared cookie or shared login database on the phone is required.

| Application | Android flavor | Apple scheme | Provisional app ID |
| --- | --- | --- | --- |
| ΛΕΥΤΕΡΙΑ FC OS | clubOS | ClubOS | cy.lefteria.os |
| PlayerX | playerx | PlayerX | cy.lefteria.playerx |

## PlayerX player flow

The player and active subscriber dock opens Αρχική, Σχολή, Γήπεδο, Πρόοδος and Βραβεία. The header opens the account. The task menu retains search, classroom or subscriber lesson, and eligible school notices. The home card reads enrollment and the assigned unit without sending the lesson notice header. Opening the unit uses the school notice contract. The school controls the deadline, reminder setting, results and advancement.

The same three steps appear on Home and **Η διαδρομή μου**. Home only opens a fresh journey or ordinary guided practice. In the journey, complete the lesson at the end of the reading, then reread it without submitting again. The school’s readiness flags control assessment and the request to check for a new approved unit. A Cyprus time is informational. If it passes while the school still reports a lock, refresh to check again. Practice during the wait does not submit a test or earn verified Football IQ credit. Confirming a lesson award returns to the current unit. Try a new unit, the waiting period, an available assessment, a graded unit, no approved successor, reminder changes and an expired subscription.

A completed personal lesson or submitted test can reveal a pending award from the current collection. Class completions, weekly quizzes and practice use their own results and feedback. Acknowledgment needs an explicit action and a matching response. After an interrupted write, read the current state before taking another action. No score, celebration queue or subscription decision is stored on the device.

The personal assessment result keeps the confirmed score visible after award acknowledgment. Players can review all responses or just the ones to revisit, with original question numbers, chosen answers and the supplied explanations. Only show details on the current submission with matching question IDs, sequence, assignment, unit version, answer count and correct total. Missing or inconsistent optional feedback leaves the score and onward navigation. Review never resubmits, changes a grade, guesses an answer or writes a local history. Weekly classroom results stay separate. Check a mixed score, full marks, no feedback, deferral, acknowledgment and subscription expiry on device.

In **Τα βραβεία μου**, Όλα, Δικά μου and Στόχοι filter the current seven verified medals locally. Each category keeps its earned total. Select a shield for its requirements and a link to the lesson journey or Football IQ progress. Inside the album, only the new-award banner opens a deferred celebration. A later personal completion can also present the first pending award in catalog order. Αργότερα, Back, inspection and filter changes leave the server queue untouched. Το είδα consumes the displayed action before sending the exact medal code. An unavailable queue or uncertain response leaves the album readable and requires a fresh read before replay. Check two pending medals, zero and full collections, failed confirmation and large text on release devices.

To verify a release, sign in with a club player, active subscriber and inactive subscriber. Try both classrooms, turn reminders off and back on, edit a test answer, submit once, defer a pending medal and confirm it from the album. Check a lost response, sign-out during a delayed read, and subscription expiry when switching tabs. Confirm that voice controls, larger text, back navigation and media selection work on signed iOS and Android devices.

In **Πρόοδος**, each position opens its own current practice list. A review includes both scheduled and retry items, even when the most recent decision was correct. A topic can appear in more than one position. Counts never pool positions or credit a Football IQ run. The field highlights only the current point of attention until the server returns feedback.

After feedback **Άλλη φάση** reads the latest plan and opens a different topic within the selected filter. **Δοκίμασε ξανά** requires the same topic, revision and version. If a phase has changed or the list is exhausted, choose from the refreshed list. Both choices start with the tutor and observation steps. Only **Έλεγχος επιλογής** submits an answer.

## PlayerX artwork

The V2 position photos and seven award illustrations live in `playerx-art/res/drawable-nodpi`. The two PlayerX targets share these files. The icon license is in `playerx-art/Lucide-LICENSE.txt`. ClubOS does not package this directory.

The approved sources are `frontend/static/playerx/icon.webp` and `frontend/static/playerx/wordmark.webp` at the repository root. PlayerX uses the square icon for its launcher, the landscape wordmark across sign-in, loading and learning, and green `#3ffc10` on black. The sign-in and registration forms credit ΛΕΥΤΕΡΙΑ FC ACADEMY. The club app keeps its crest and gold palette.

Android copies the original files into the PlayerX flavor only. The adaptive icon insets the complete square on black to keep the artwork within the circular mask. The iOS PlayerX target owns the opaque 1024-pixel icon and the 2x and 3x wordmarks in `ios/PlayerX.xcassets`. Its static launch screen uses the same wordmark as sign-in. The included PNGs let Xcode build the app without extra image tools.

The PlayerX app plays the supplied five-second `frontend/static/playerx/intro.mp4` once on an ordinary cold launch. The native system launch screens stay static. The video uses the device’s current media volume. Use the phone’s volume keys to change it or **Παράλειψη** to continue immediately. Incoming links, reduced motion and restored app windows bypass playback. Leaving the app or losing playback stops it. The launch flow gives the player 1.8 seconds to get ready and six seconds overall. Session validation continues underneath.

After assembling both Android debug variants, run `python3 checks/intro.py android/build/outputs/apk` from this directory. This checks both packages and compares the embedded PlayerX video with the original file. On devices, test an ordinary launch, a cold login link, a link while playing, zero and nonzero device volume, hardware volume keys, headphone disconnection, skip, reduced motion, rotation and return from the background.

## Finding a task

The signed-in apps keep the header and bottom tabs in reach while the content scrolls. Open **Μενού εφαρμογής** for the full list and search in Greek with or without accents. Close it to keep the current screen. **Προφίλ** holds the account details, any other club roles returned for the member, and sign-out. The club bell opens the existing inbox. Its home badge uses the verified count for the current workspace and stays unnumbered on failures or when management has narrowed the view to one organization.

The menu places frequently used tasks above the sections. Search locally with terms such as **αποδειξεις**, **unread**, **χαφ** or **striker**. The result list includes only available tasks. Clear the query to restore the full menu. Closing the menu leaves the current screen in place. Pressing the keyboard action never opens a result.

- **Χωρίς απάντηση** opens the current month's calendar for a parent or player with the reply filter on. **Αδιάβαστες** opens the first page of the authorized inbox. Both filters apply to the visible page and stay on when loading more. Replies and read acknowledgements still require a separate explicit tap.
- **Οφειλές έως σήμερα** and **Αποδείξεις** load the selected child's verified Academy records. Changing filters within charges, retrying or reloading does not start a PDF export or a payment.
- In PlayerX, **Εξάσκηση ανά θέση** opens a position's current list after verifying the latest guide. External learners get a new subscription check. Back returns to the position list. No answer is submitted.

| App and role | Main action | Additional routes |
| --- | --- | --- |
| Club OS, parent | Παιδιά, child selector and two attendance choices | Χρεώσεις, Ανακοινώσεις, Μαθήματα |
| Club OS, coach | Παίκτες, participation and match or training details | Αποστολή when available or Σήμερα, Ανακοινώσεις, Παρουσίες |
| Club OS, player | Ομάδα, personal schedule counts and two attendance choices | PlayerX, Ανακοινώσεις, Στόχοι or Στολή |
| Club OS, management | Εποπτεία and the combined or selected organization | Χρεώσεις, Ανακοινώσεις, Τμήματα |
| PlayerX, club player | Next personal task and award | Four positions, progress, collection, and separate Ακαδημία and Πρώτη ομάδα classes |
| PlayerX, external learner | Current subscription | Practice, journey and the next lesson for active subscriptions. Account notices require a valid school code. |

Detail views keep a contextual Back action. Check menu dismissal, nested announcements, quizzes with unsent answers, account changes, document export, a subscription change during navigation, large type and rotation on both platforms. Opening a route must never enroll a learner, complete a lesson or mark an alert as seen. Run `sh native/member-apps/checks/run.sh` from the repository root for the portable role and route checks.

### Adaptive bottom navigation

Club OS and PlayerX measure each label at the current text size. Short landscape and wider windows can put icons beside their labels. A compact row gives up spare spacing before it scrolls. A visible scroll indicator signals more destinations. The selected tab has an outline. **Σήμερα** selects the calendar unless it has its own tab. Screens found only in the menu leave the bar unselected.

Check the following on both platforms before release.

- Try a narrow split view, portrait and short landscape with standard and enlarged text, including 200% where available. Check the crest or wordmark and the role in the header. If a word cannot fit next to the controls the role moves below them. Each tab needs at least 48 × 48 dp on Android and 44 × 44 pt on iOS.
- Swipe to the final tab, refresh without navigating and verify the row stays in place. Rotate or resize and check the active or keyboard-focused tab is in view. Confirm both ends of a scrolling bar remain reachable.
- Use TalkBack and VoiceOver to verify names and selection. Change role or subscription and verify only the allowed destinations remain. Moving focus, scrolling or resizing must never activate a task.

## Native screens and Back navigation

This inventory follows the dispatchers in Android's `MemberActivity` and `Learning` and in Apple's `MemberSession`, `MemberApp` and `ReadingView`. In each client the portable tests check 96 combinations of product, role, agenda availability, subscription and school code. They cover the role-specific routes and shortcuts, including label search, disabled routes, duplicate actions and tab membership. Test layout, screen readers and physical gestures on devices separately.

| Starting point | Available screens and checks | Return or recovery |
| --- | --- | --- |
| Launch and sign-in | Registration where available, phone, SMS, identity selection, handoff consent, session check and blocked access | Cancel before consent or return to sign-in. Retry a failed check or explicitly sign out. |
| Home, dock and menu | The current role supplies tabs, searchable tasks, account and eligible app links. Management selects a permitted organization before opening its agenda. | Dismiss search to keep the current page. Tab names remain visible in a scrollable row when space runs out. Account changes refresh access. |
| Club schedule | Today, month, day, child, pending replies, participation, match squad and training attendance | A fresh read restores the previous calendar selection from a detail. Attendance opened directly has no saved calendar. |
| Club notices and parent account | Announcements, alerts, unread items, dues, receipts and document export honor the current scope. Parents can also open their Academy lessons. | Close a detail or export before switching tasks. Recheck the selected child on each finance read. |
| PlayerX access and classes | Check the external subscription, school updates, or the club player's selected classroom, lessons and weekly assessment. | A changed subscription or organization requires a new read. Keep weekly work separate from the personal course. |
| PlayerX journey | Enrollment, assigned unit, timed assessment, questions, review and score | Edit before submitting. Read the current status if a response is missing. Leaving the session clears temporary choices. |
| PlayerX progress | Guided decision counts and 30-day verified passing samples are independent. | Refresh failed cards. Show percentages only for sufficient evidence within a single scenario version. |
| PlayerX awards | The player's seven goals, completion dialogs and pending celebrations. | Back or Αργότερα keeps pending medals. Only Το είδα acknowledges the displayed award. |
| PlayerX practice | Guide refresh, positions, filtered track, tutor, local video, observation, decision and feedback | Return to the current track or positions. Revalidate the guide after the picker or an access change. |

## Home and calendar

Home shows the earliest confirmed future start in the first visible page of the current Cyprus month. It skips cancelled or finished activities, missing times and ambiguous local times. On a partial page, the first-page label applies to both the activity preview and reply count. Use **Πρόγραμμα** and **Συνέχεια** to check additional pages even if the current filter has no matches.

For a parent or player, the next eligible activity offers two responses above the three compact Home shortcuts. The app checks the same child, activity and current answer again before posting **going** or **not_going**. If the event changed or another person changed the answer, check the fresh calendar before replying. A legacy **maybe** is treated as awaiting a definite reply and is never resubmitted. Opening the detail or changing the child sends no reply.

The dock holds **Αρχική**, **Πρόγραμμα**, the role tab, **Μηνύματα** and **Μενού** once a workspace is available. Charges and announcements are Home actions, outside the dock and task list. **Χωρίς απάντηση** opens the current month's unanswered activities. Only a parent sends a child selector. **Αλλαγή** switches to another listed child on page one and keeps **Σήμερα** or the reply filter. A date picked from the strip resets when the child changes.

**Μηνύματα** opens the member's searchable group directory. Incoming invitations appear below the groups. **Ιδιωτικά** lists the member's invitations and accepted conversations. Parents can invite available staff and continue approved family conversations. Players can respond to eligible staff invitations. Only eligible roles see the player channel. A private thread requires participation even for management. The app checks outstanding invitations and the selected contact again before sending. If a reply is lost, reload before trying again. Test expired communication sessions, switching the management filter and leaving the app during a read or a send.

**Μενού → Δημοσκοπήσεις** shows active polls for the selected child's club or an eligible staff organization. The signed-in member owns the vote. Choosing a child only determines the club. Review a single choice or several answers and confirm. The app checks the question, options, expiry and previous vote again. Totals can move during review. A changed ballot or a competing vote requires another decision. If the reply is missing, refresh to see the recorded choice. Polls use text labels and the bundled club photo.

**Εποπτεία** uses the current management scope. The **Τμήματα** action opens a native directory of assigned groups. Search or filter by organization, then choose a row to enter its shared chat. Back returns to the directory. Test a renamed group and a removed assignment before opening a conversation. The office links, including **Πλήρης διαχείριση**, open the configured club admin site after confirmation. The browser uses its own sign-in and administrator permissions. No native credentials, member identifiers or organization selectors are appended. Verify full club access with a management account assigned to both organizations and repeat with a single-organization account.

**Παίκτες → Οι παίκτες μου** lets a coach search assigned players, choose an organization and inspect the player's development goals. **Ιδιωτική καθοδήγηση** creates a draft for that player. Review the final text, approve it and explicitly confirm delivery. Approval alone leaves it unsent. The native client cannot resume a draft after closing the editor. Each step verifies the assignment again. If two assigned players have the same displayed name in one organization, the coach must wait for the office to distinguish the names. Test a new collision during sign-off, delivery or publication. If confirmation is lost, check the outcome before starting a new message.

**Αναφορά στην οικογένεια** starts a separate text. Preview the report for the named child and publish it for linked guardians. **Παιδιά → Αναφορές προπονητή** shows up to 20 published reports for the selected child, including paragraphs. **Ομάδα → Καθοδήγηση προπονητή** shows the player's own delivered messages in pages of 20. Both readers confirm the calendar selection again. Search applies to the visible page. Test two siblings, a removed link and switching roles during a read.

**Παρουσίες → Αγώνες** for coaches and **Εποπτεία → Αναφορές και εγκρίσεις** for management show completed matches by month on the authorized calendar page. Management can inspect both clubs together when its workspace permits it or narrow the list from Home. Open a match and switch between all reports and **Σε εκκρεμότητα**. Each player's proposed score stays separate from the confirmed result. The coach view is read-only. Check a cancelled or rescheduled match before opening, a denied staff read, paging and Back to the filtered calendar.

**Διοίκηση → Εποπτεία → Αναφορές και εγκρίσεις** lets authorized managers approve or reject a pending player report. Check the player, minutes, goals, assists and score before confirming. Rejection needs a reason. Approval can confirm a private match score, including 0–0. A missing proposal leaves the score unchanged. Public results remain in **Γραφείο συλλόγου → Διαχείριση αγώνων**.

Each decision checks the calendar and staff record again. A new approved score, changed player, changed host or competing review requires a fresh decision. Conflicting scores block approval while allowing rejection. The server checks the manager's grants, roster and self-review restrictions. After a lost reply, refresh to read the outcome. The app does not resubmit. Verify that another manager's decision, an unbound older record or a change of workspace cannot cause a second write.

### V4 training, individual reports and awards

| Entry | Who can use it | What to verify on both devices |
| --- | --- | --- |
| Πρόγραμμα → Πλάνο προπόνησης | Academy coach on the training day in Cyprus | Open a published plan. Start the server clock, pause, resume, advance at a break and review a skip or finish. Change the step from another device during confirmation. The phone must refresh before sending another command. |
| Ρολόι προπονητή | Eligible coach from the plan or a confirmed Academy match | Read status, confirm a code from the watch and revoke the link. Verify a finished session cannot start a pairing. Background the app with the code entered and confirm it is gone on return. |
| Πρόγραμμα → Στοιχεία αγώνα | Player or parent linked to a confirmed participant | Choose the child first. Submit minutes, goals and assists with or without a score. A submitted 0–0 differs from an omitted score. The ballot is per account and match across siblings. Confirm any replacement. Check joint winners after close. |
| Μετά τον αγώνα → Ατομικές αναφορές | Authorized coach or management | Verify the existing deadline. Only when the server explicitly reports an unopened window, confirm the actual end time in Cyprus for a completed Academy match with frozen attendance. This fixes the deadline at 48 hours after the finish. No extensions. Test missing and repeated local times at daylight saving transitions. |
| Παιδιά or Ομάδα → Διακρίσεις | Parent with a selected child or the linked player | Inspect the collection, match evidence, ties, verified attendance periods and paged history. The server pages the whole family. Each page shows only the selected profile. Only the player can acknowledge the exact new awards shown with **Τα είδα**. |

Management keeps the club-wide or single-organization view granted by the server, including team statistics and individual review. Personal ballots, child-specific awards and coach clock credentials stay with the relevant accounts. The mobile app uses existing endpoints. No new permissions or background notification delivery are required for these flows.

Use test accounts and disposable fixtures for writes. Interrupt the network after posting, then refresh and verify that the application reads the result without sending the operation again. Switch roles or children during a delayed read and check that no stale result survives.

### V4 matchday on Android and iOS

| Entry | Who can use it | What to verify |
| --- | --- | --- |
| Πρόγραμμα → Διαχείριση αγώνα → Αποστολή και αρχική ομάδα | Coaches edit their open fixtures. Management can inspect its authorized teams. | Search the eligible roster by name or number. Review the pitch and bench, go back without losing choices, save a draft and confirm a squad. Academy rotation uses the server ranking. A repeated starter and repeated reserve together require a note. The first team needs eleven starters with positions. |
| Παρουσίες στο γήπεδο | Academy coach, on the fixture date in Cyprus | Check only those present, review the names and confirm once. The service freezes the timing and returns the opening order. Verify a missing starter and a promoted reserve. |
| Χρονόμετρο αλλαγών | Academy coach with confirmed attendance | Start at kickoff. Pause, resume and confirm a due substitution. Synchronize after a change on the watch. Run out the clock and check that only a separate confirmation ends the match. The whistle opens the existing private 48-hour reporting window once. |
| Μετά τον αγώνα → Στατιστικά αποστολής | Coach | Review minutes, goals and assists for every selected player. An absent player stays at zero. A player with zero minutes cannot score or assist. Submit, check a returned reason and resubmit corrected figures. |
| Εποπτεία → Αναφορές και εγκρίσεις → αγώνας → Στατιστικά αποστολής | Management | Check the roster and figures, then approve internally or return with a reason. Verify Back to the individual reports. The server enforces the organization, conflicting individual figures and self-review rules. Team approval never publishes a score. |

Use disposable fixtures and separate coach and manager identities. Switch teams, change a fixture or save from a second device before confirming. The app checks the calendar and team sheet again. Clock changes also check the independent clock version, players, intervals and confirmed step. After an interrupted reply, refresh to inspect the result before taking another action. No automatic replay is scheduled. Check large text, screen readers and leaving the app with a pending confirmation on both platforms. A parent or player keeps their own calendar and report access without staff tools.

Swipe the date strip and tap a day to see the activities on that Cyprus date. Counts include activities spanning the date and apply to the visible page only. An asterisk marks dates with cancellations. **Όλος ο μήνας** clears the date. **Σήμερα** follows the current Cyprus date on refresh. A date picked from the strip stays fixed when paging, refreshing, replying or returning from a staff detail. Switching to another month, changing the child or leaving the calendar clears it.

Use **Είδος δραστηριότητας** to narrow the page to training, matches or events. Search the visible card text by activity, venue, time or cancellation without matching Greek accents. Search only reads the authorized page. Paging retains the filter. Changing month or child clears the query and type. For coaches opening **Παρουσίες** from the calendar button, tab or menu, **Πίσω στην επιλογή μου** reloads the original page, date and filters even after changing the report month or retrying. **Πρόγραμμα μήνα** opens the report month instead. When a coach opens attendance from a future calendar month via the tab or menu, the report starts at the current month and Back still restores the future selection.

Parents can select a child from **Αρχική**, **Πρόγραμμα** or **Χρεώσεις**. Only a confirmed choice follows them across these views and **Σήμερα**. Each calendar read checks the player and organization. The charges screen checks Academy membership again. If the selected child is absent or belongs to the first team, no family totals are shown. Pick another child from Home or explicitly choose **Όλα τα παιδιά της Ακαδημίας**. On a failed Home read, **Ανανέωση προγράμματος** retries with the same child. Only **Επιλογή από την αρχή** clears that choice. A role change, sign-out or session refresh clears the choice.

On both devices, check a changed activity during a read, a parent with multiple children, switching role with the picker open, a narrowed management view, the Cyprus midnight boundary and a partially filled final page. Check scrolling to the matching card, returning to the top, changing month and large text wrapping for each response.

## Member journeys

- In the club app, request an SMS code and select a current club role. Switch roles using the server's available roles. Management can select an assigned organization. Members can read announcements and navigate the monthly calendar. Parents can switch children. Players and parents can respond to a current activity, then see the server's refreshed record.
- Parents can read and complete their own Academy materials directly in the club app. No PlayerX session or subscription is required.
- Players select **Άνοιγμα PlayerX**. For a fresh sign-in, PlayerX opens the club's verified link. The player explicitly approves access in the club app. A one-use code returns to PlayerX. Only PlayerX holds the verifier. On a shared device, sign out of an existing PlayerX account before starting a different player's handoff.
- External learners can register or sign in by SMS. The school shows the current subscription decision and any quoted monthly price. Only a paid, current player track opens the external learning menu. The server independently checks access on each operation. There is no native checkout, receipt approval or payment configuration in these clients.
- The school supports personal enrollment, released lessons, server-controlled assessment timing, answer submission and results. Club players can separately select **Ακαδημία** or **Πρώτη ομάδα** for their classroom, lessons and weekly quiz. Each read, completion and quiz submission must match that organization. Both assessments show one question at a time. Skip ahead, return to a skipped answer or edit an answer from review. Only a complete review allows submission. The client preserves the original question order and closes the attempt before sending. If confirmation is lost, check status without repeating the submission. Confirm before discarding unsent choices with Back. The personal journey, parent materials and paid external track remain Academy-only. Parents and learners share no local lesson cache. Returning from the background refreshes the session. Unsaved answers are not persisted.

## Διάβασε το παιχνίδι

Open this practice area from the PlayerX menu after club sign-in or an eligible active player subscription. The server chooses the school and sends only the exercises enabled for this learner. The personal journey and graded activities stay separate.

Choose goalkeeper, defender, midfielder or forward. Each track follows the server's personal order across the currently approved lessons. The Greek guide explains the recommendation, offers an observation cue, asks a question and suggests a match challenge. Choosing a position does not change your club profile.

After choosing a position, return to **Αρχική**. **Προτεινόμενη φάση** opens the latest recommendation. The second button names the current list and opens that filter. Both paths fetch the approved guide again and check active external access. Back navigation preserves the filter for the same position. Choosing another position restores **Όλες**. A failed submission offers a fresh read without sending the answer again. The position and filter live only in the current session.

The position cards use the first step of each approved track. **Ξεκίνα** opens that step in the tutor. Back returns to the refreshed track. **Όλες οι φάσεις** offers **Όλες**, **Βασικές** for position-specific work, and **Ξανά** for due or retry steps in server order. A filtered list never promotes a different lesson to the top recommendation. The progress bar counts distinct exercises attempted in the current catalogue.

Read the scene, follow three numbered observations on the pitch and choose one of the three responses. During observation and decision, tap a player, the ball or a marked space to see its cue. The numbered buttons provide the same information for screen readers and overlapping markers. The gold ring stays on the guided point while green shows another point being inspected. Exploring never advances a step or changes an answer. After submission, the server's target stays fixed. **Η φάση σε κείμενο** describes every marker, including its position and who has the ball. **Έλεγχος επιλογής** submits the choice once. The server returns the explanation, a point to notice, a question for the next match and a review time. **Ενημέρωση διαδρομής** fetches a fresh recommendation after an answer.

For private video practice, select **Ανάλυση δικού μου βίντεο** and choose an on-device MP4 you can use, up to 100 MiB and three minutes. The system picker grants temporary read access. PlayerX checks that the same exercise is still available before opening the clip. This request sends no file, location, name or playback details. Use the phone's media volume, scrub or step by a quarter second, and select normal or half speed. Adjust the **Πριν**, **Απόφαση** and **Μετά** points in order. Replay from the first point to the second, pause and use the guide's prompts to discuss what you see. Leaving the exercise or backgrounding the player closes the clip and clears all three points.

On both platforms, test an empty school, a due review, large text, screen reader and keyboard navigation. Tap the edge of a marker, scroll vertically from the pitch, check the holder via the ball and test two close markers using the buttons. Return to the guide, change steps and inspect another marker after choosing a response. Leave before submitting to check that no answer was sent. Disable a topic, pause the learner or expire their subscription between reading and submitting. Check that the old choice is discarded and that refreshing after a lost response only reads the current state.

On devices, test a cancelled picker, a local playable file, unsupported or oversized media, revoked access during selection, headphone disconnection and background cleanup. Confirm that replay stops at the decision and that selecting a new clip discards previous points. The portable checks cover shirt numbers, accessible descriptions, clip constraints and pause point order. With Swift installed, they also exercise lesson parsing, position plans, the answer request and rejection of stale feedback.

## Configuration

Both clients send API requests only to the configured HTTPS club origin. Set the same two hosts as the API registration. The proposed hosts are `lefteriafc.cy` and `playerx.lefteriafc.cy`. Defaults use reserved invalid hosts. Release builds require real configuration. Confirm the application identifiers and signing teams before enabling links.

| Host | Exact path | Recipient |
| --- | --- | --- |
| Club | /app/open | Club home or sign-in only |
| Club | /app/playerx/authorize | Player approval in ΛΕΥΤΕΡΙΑ FC OS |
| PlayerX | /auth/start | PlayerX session or start sign-in |
| PlayerX | /auth/callback | One-time exchange in PlayerX |

Use the corresponding templates in `associations/os` and `associations/playerx`. Replace the app ID prefix and SHA-256 fingerprint with the correct values for each signing identity. Merge the corresponding entries into each host's existing `/.well-known/apple-app-site-association` and `/.well-known/assetlinks.json`. Preserve the other app associations. Serve verified files as JSON with no redirects. Never publish templates as-is. Ensure the edge does not retain callback queries in logs. With missing association or expired state, restart in PlayerX. Neither app opens an arbitrary return URL.

Android 12 and newer check verified domain state as well as the intended package. Earlier Android versions require the system resolver to select the intended app. iOS requires Universal Links. The one-time verifier stays in memory for up to five minutes. Process termination requires a fresh handoff. Session credentials use Android Keystore and no-backup storage, or a device-only Keychain item. Local deletion during a network failure removes the local credential only. Successful club logout revokes the tracked education session. Existing stateless club credentials retain the OS expiry policy.

## Open FootVers from ClubOS

**Άνοιγμα FootVers** appears on ordinary club sign-in and member home screens. It leaves SMS, consent and PlayerX links alone. On Android it opens only the installed `cy.lefteria.footvers` package matching the Play app signing certificate. On Apple devices it first opens the verified FootVers Universal Link at `/app/footvers/open`. Neither action carries a member identity. If the app cannot open, the club app offers the published product on the same platform. With publication off it explains that installation is unavailable. After installation tap **Open** in the store or the club button again.

The launcher shows the FootVers icon and the next available action. On return from Google Play, Android rechecks the signed package before offering **Άνοιγμα**. On iOS, the user can retry the Universal Link after visiting the App Store. Returning from a store never opens the app automatically or counts as proof of installation. The icon and launcher are scoped to ClubOS.

Keep the following release settings separate from PlayerX. FootVers registration and the association files are prepared in [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055). The offline preparation tool there produces an Android properties file and a ClubOS Xcode configuration using the same product identities.

| ClubOS build | Required inputs |
| --- | --- |
| Android | `-PfootversPlaySigningSha256` with the Play app signing certificate fingerprint for FootVers, 64 hex digits or colon-separated bytes. Set `-PfootversPlayPublished=true` only after the listing is available. Use `-PclubVersionCode` and `-PclubVersionName` for the club release. |
| iOS | `FOOTVERS_HOST` must be a distinct approved app hostname with the FootVers association. Set distinct numeric `FOOTVERS_APP_STORE_ID` and `CLUBOS_APP_STORE_ID`. Leave `FOOTVERS_APP_STORE_PUBLISHED=NO` until the FootVers listing is available, then set it to `YES`. Increment `MARKETING_VERSION` and `CURRENT_PROJECT_VERSION` for each public club release. |

Both store links default off. Enable them independently in the corresponding club build. Changing a switch requires a new club build. Each app checks for its own published updates automatically on opening or returning to ordinary screens. Google Play reports eligibility for the installed package. Apple uses the current storefront, the club product and bundle, marketing version and required iOS version. The user can check manually, update through the store or defer the notice for 24 hours. iOS also offers skipping a release. No push permission is needed.

Before rollout test absent, installed, unverified and offline states on signed devices. Verify repeat taps after returning, normal SMS and PlayerX sign-in, and use an eligible store account to check an upgrade from an older version. Confirm a current version stays quiet. Android debug reports that Play checks are unavailable. To withdraw a store link, disable that publication switch and distribute a corrected club build.

## Local checks and builds

From this directory, the portable handoff, classroom, FootVers launcher, Play update, manifest and artwork checks require a JDK and Python.

```sh
sh checks/run.sh
```

Android requires Gradle 8.13, Java 17 or 21 and Android SDK 36. Both variants target API 36 with minimum API 28. Use approved test hosts and their own verified test signing identities for real-device checks.

```sh
cd android
gradle assembleClubOSDebug assemblePlayerxDebug -PclubHost=club.example.invalid -PplayerxHost=school.example.invalid
```

On macOS with XcodeGen, generate the two targets against iOS 17 and later. Supply the two host settings on both schemes for device testing. The crest comes from the approved OS static assets.

```sh
cd ios
xcodegen generate --spec project.yml
for scheme in ClubOS PlayerX; do
  xcodebuild -project MemberApps.xcodeproj -scheme "$scheme" -configuration Debug -destination 'generic/platform=iOS Simulator' CODE_SIGNING_ALLOWED=NO build
done
```

## Verification before replacement

Exercise the real devices on approved staging. Test shared-phone role selection, revoked roles, organization changes, explicit approval and cancellation, callback expiry or replay, denied external access, current and lapsed subscriptions, lesson progress across native and web, a switch between Academy and First Team with a pending quiz, wrong-organization denial, offline retry, child selection, cancellation and refreshed attendance. Verify large text, screen readers and restoration. Only a fully verified native replacement should retire the corresponding club web paths.

This source covers the journeys listed here. Native delivery of club notifications, complete finance and staff tools, the simulator and all remaining web workflows need separate verification or implementation. Final club store artwork, signed links, provisioning, release builds and distribution are pending. Recovery is to leave links and the PlayerX service disabled and keep the existing club entry points available. No provider, production or store change is part of these sources.
