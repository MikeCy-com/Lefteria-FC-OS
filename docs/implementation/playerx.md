# PlayerX and the club apps

PlayerX is the online Football School. The Android and iOS club apps keep the member calendar, activity replies, announcements and parent learning. Academy coaching methodology, physical drills and the Training Planner stay in club operations. The two apps share the club API and PostgreSQL records. No separate copy of the roster, curriculum or ledger is created.

## Where each person works

| Person | Entry | Access |
| --- | --- | --- |
| Active Academy or First Team player | Άνοιγμα PlayerX in ΛΕΥΤΕΡΙΑ FC OS or the PlayerX sign-in page | Confirm the handoff in the club app. No subscription. Each class and lesson retains its organization and eligibility rules. |
| External learner | PlayerX on the web or phone | Register or verify by SMS. Access requires a current paid Academy player track. A parent-only plan, pending charge, expired term or refund does not qualify. |
| Parent | Education in the club app | Read and complete parent material with the original parent session, independent of PlayerX. Existing parent and dual-track subscribers retain their parent lessons through the club web member area. |
| School manager | PlayerX staff sign-in at `/admin/playerx` | Assigned learners, progress, school access, lessons, reviews, quizzes, curriculum, draft assistants, applicable school settings and own password. No club dashboard, staff directory, roster, finance or provider configuration. |
| Academy Super Admin | `/admin/settings/providers` | Change the PlayerX sandbox method with revision checks and an audit record. The existing OS billing ledger remains authoritative. |

The manager role is `school_manager`. Assign only the intended organization through the existing club user directory. The server requires the matching school permission and endpoint metadata. The database rechecks live authority. The school panel reuses the curriculum and review screens from #1056. Existing restrictions on publishing, visual review and age-specific release still apply.

## School administration

After rollout the staff bookmark is [lefteriafc.cy/admin/playerx](https://lefteriafc.cy/admin/playerx). Staff sign in there with their assigned administrator credentials. The optional [playerx.lefteriafc.cy/admin](https://playerx.lefteriafc.cy/admin) shortcut answers GET and HEAD with a temporary redirect to the fixed club address. The overlay supplies `PLAYERX_ADMIN_ORIGIN` from `PUBLIC_ORIGIN`. The shortcut drops query strings and never handles a login form. Student sessions cannot open the panel.

| Section | Staff workflow |
| --- | --- |
| `#px-overview` | Check pending reviews, draft counts and available progress totals. Open a filtered list or start a lesson. |
| `#px-learners` | Find a learner by the PlayerX code shown in their web or mobile account. Check assignments, completed lessons, assessments and access history. |
| `#px-reading` | Preview match situations in **Διάβασε το παιχνίδι**, approve or withdraw each one for this school and check participation. |
| `#hub-create` and `#hub-library` | Start a player course or other draft. Search the entire assigned catalog, filter by status, type and audience, and open the review screen. |
| `#hub-curriculum`, `#hub-settings` and `/admin/playerx/quizzes` | Manage the available programmes, schedule, release settings and assessments within existing permissions. |
| `#px-agents` | Choose a subject, set ages and language, allow or pause new requests, request a draft and follow its status through review. |

Learners appear through school sign-in or enrollment. The directory uses school identifiers and does not expose a club contact list. A learner with no administrative pause still needs a qualifying playing role or current paid access. Confirming a pause requires a reason. It revokes PlayerX sessions and pending handoffs and records the action. Restoring access requires a fresh sign-in and the usual eligibility checks. Both actions leave club accounts, parent lessons and payment records intact. Reload the record if another operator changed it first.

Assistants cover confidence, teamwork, resilience, learning and wellbeing. The Academy also has passing decisions and passing execution. A manager can request a private draft for ages 6–18 in Greek or English. Only one managed request per subject and organization may be pending. Pausing an assistant stops new requests and allows earlier jobs to finish. The separate `#hub-ai` brief workflow retains its own controls. The provider stays off by default. Queued work needs an enabled worker, provider configuration, budget and permissions. Completed drafts require human review and a separate publication action.

## Διάβασε το παιχνίδι

On the web and in both PlayerX apps, choose **Διάβασε το παιχνίδι** next to the existing learning journey. A player can explore numbered players and spaces, select a decision and submit it for an explanation. The green team attacks to the right. Numbers refer to this situation only. A written description accompanies the pitch. The final question invites the learner to apply the idea in the next match. No child has to upload a video, write about themselves or share an answer.

| Focus | Three original situations |
| --- | --- |
| Πριν την υποδοχή | Check a blind side in midfield, turn into free space, pick a goalkeeper's first pass |
| Κίνηση χωρίς μπάλα | Leave a cover shadow, time a return run, combine through a third player |
| Αλλαγή παιχνιδιού | Recognise an open wing, use an intermediate pass, hold the far side |
| Μετάβαση | Cover a teammate who presses, delay a counterattack, play into a runner's path |

On the staff site, open [the practice library](https://lefteriafc.cy/admin/playerx#px-reading), choose the correct organization and inspect the diagram, vocabulary, answer explanations and reflection prompt. Each situation starts off. Enable only reviewed situations and confirm the change. Withdraw one at any time without erasing progress.

The server checks the current approver, school, edition and revision. If the approver loses authority in that school, players lose access and the board shows **Εκτός προβολής**. Another qualified manager can preview the situation and approve it again. A different edition requires fresh approval. For available situations the board shows participation and attempt totals after at least five distinct learners have tried the situation. Individual decisions stay private.

Practice is optional and separate from graded Football IQ passing, curriculum completion, exam timing, Academy drills and parent education. The server keeps the latest choice, attempt count and time by school member, topic and edition. It recommends a return after 24 hours for a missed decision and 72 hours after a correct one. These are PlayerX product defaults. The web player prioritizes due reviews, then unseen situations. Opening a reminder never creates an attempt or sends a notification. A retry after an uncertain submission starts with a fresh read. Duplicate or stale answers cannot increment the count twice.

### Position academies and personal tutor

Open **Διάβασε το παιχνίδι** and choose a position. The web app starts with midfield selected. A position is a study perspective that the learner can change, independent of the club roster. Each of the four tracks has four core situations and applies its own coaching questions to the rest of the approved catalogue. A midfielder and a goalkeeper may study the same play from different perspectives. The question on the pitch still names the player making the decision.

| Academy | What the learner looks for |
| --- | --- |
| Τερματοφύλακες | A first pass, the angle of approach and how to guide the defence |
| Αμυντικοί | Cover, the space behind a teammate and how to buy time |
| Μέσοι | Pressure before receiving, a passing angle and the opposite side |
| Επιθετικοί | A run off the ball, timing and space for the next action |

The tutor uses rules and original Greek prompts. It starts with due reviews, oldest first. When a recent choice was missed, a new situation about the same concept takes priority over unrelated new material. More distinct missed situations in a topic give that topic more weight. Previous mistakes on a situation stop counting when the latest answer is correct. The track sequence breaks ties. Once no new situations remain, a learner can revisit a missed decision or try a variation on a successful one. A due date never blocks practice.

For example, after a missed shoulder check the tutor can offer a different receiving situation and a single observation cue. After a successful choice it can ask what would change under different pressure. Learners can ask for a hint, a question or a challenge, then choose another approved situation. Viewing a prompt, changing position or studying footage cannot record a result. Only the existing answer action changes progress. Switching positions reuses the same learner progress.

Managers continue to control availability for their school in **Διάβασε το παιχνίδι**. Withdrawing one situation removes it from all four paths at the next authorised read, including its effect on recommendations. Empty schools get no sample lessons. A partial catalogue keeps the original core assignments. Coaches cannot see a learner's individual mistakes, selected position, video or private markers through this feature.

### Private match analysis

Choose **Ανάλυση δικού μου βίντεο** or **Ανάλυσε δικό σου βίντεο** inside a situation. Select an on-device MP4 you have permission to use, up to 100 MiB and three minutes. The system picker may also display cloud locations. Choose a file already on the device. Playback depends on the device's decoder.

1. Pause before the decision and follow the tutor's observation prompt.
2. Set the decision point, then watch the outcome at normal or half speed.
3. Compare **Πριν**, **Απόφαση** and **Μετά**. On the web, click or use the arrow keys to position a target in the paused frame. Mark the three moments in chronological order and replay up to the decision or through the outcome.

PlayerX uses a temporary local media handle for manual playback. The clip, its name and the learner's marks are excluded from requests, analytics and the progress record. Leaving the analysis, losing school access or backgrounding the player clears the viewer. Reopen the file to start again. Prompts are based on the situation and the player's answers. No service watches, uploads or grades footage. No conversational provider has been activated.

### Guided reading contract and checks

`GET /api/playerx/reading/guided` returns the eligible lessons and all four ordered tracks together. It takes no learner, position or clip input. Every step must match the topic, edition, revision and attempts in that same read. Existing clients can keep using `GET /api/playerx/reading` and the original answer contract. A new recommendation is read from the server after responding. A failed refresh never causes an automatic resubmission. Roll back clients first if retiring the guided route. There is no new database migration.

Run the isolated `--playerx-auth-fixture`, both native model checks and `node --test tests/playerx-{reading,guided}.test.mjs` from the web project for the web checks. For device testing, use a short synthetic MP4 with no identifying footage. Test a valid clip, an audio-only file, an unsupported codec, a clip over the limits and a cancelled picker. Check the three markers, replay, rotation, backgrounding and school revocation while choosing a video. Confirm the player stops and its previous marks disappear. Use test accounts only.

### Teaching references

These public materials informed the teaching approach. The situations, Greek text, answer explanations and graphics are original to PlayerX. This feature uses no third-party media, branded scenarios, tracking or runtime integrations.

| Reference | PlayerX application |
| --- | --- |
| [FIFA Training Centre on receiving under pressure](https://www.fifatrainingcentre.com/en/practice/training-perspectives/session-design-tool/receiving-under-pressure.php) and [England Football on receiving skills](https://learn.englandfootball.com/sessions/resources/2022/receiving-skills-take-a-picture) | The player looks for pressure, space and a supporting option before choosing. |
| [FIFA Football Language](https://www.fifatrainingcentre.com/en/game/performance-analysis/football-language-analysis/landing-page.php) and [FIFA Football for Schools](https://inside.fifa.com/advancing-football/football-for-schools/coach-educators) | Each lesson pairs a plain-language football term with an objective and a closing question. |
| [Be Your Best](https://www.beyourbest.com/scenarios) and [Train Effective](https://www.traineffective.com/en/tactics) | Read a situation from a position, commit to an option and inspect the reasoning step by step. |
| [Techne Futbol for coaches](https://www.technefutbol.com/group-pricing) | A manager can choose what to make available and check participation while protecting small groups. |

### Access and verification

`GET /api/playerx/reading` and `POST /api/playerx/reading/answer` use the PlayerX identity and recheck school access. Academy learners need the existing delivery and age rules. Adult access also requires the enabled, approved adult pathway. First Team uses its own current-player check. External access requires the existing paid Academy player track and applicable eligibility and guardian checks. A school manager or authorized super admin uses `GET` and `PUT` on `/api/admin/playerx/reading` with club staff authentication. Keep the two identities separate.

Use the isolated `--playerx-auth-fixture` to check two schools, paid and unpaid accounts, paused delivery, publication, withdrawn access, simultaneous answers, reminders and the five-learner threshold. From `frontend`, run `node --test tests/playerx-reading.test.mjs`. For a rehearsal, enable one situation, answer it, reopen on a second client, withdraw it and check that the old form cannot submit. Run these steps with test accounts only. For rollback, withdraw the affected topics first. The migration refuses a destructive downgrade after use.

## Access and payments

PlayerX starts an S256 challenge. The logged-in player approves a single-use code for a registered client and the fixed HTTPS callback. Web sign-in uses `/app/playerx/web-approve` and `/auth/web-callback`. Keep both paths outside native associations so an installed app cannot intercept the browser flow. Native handoffs retain `/app/playerx/authorize` and `/auth/callback`. The verifier stays with the requesting client. The callback never carries the OS bearer. A separate, revocable school credential can call only the named learner operations. Shared-phone ambiguity, loss of a current playing role and revoked club sessions fail closed. Web storage is tab-scoped. The native clients use device-protected storage. Never log query strings from either side of the handoff.

External sign-in uses the OS identity and existing OTP delivery with a school-only session. The school shows the current price, state and expiry as available. Subscription decisions come from the existing paid player plan, including provider reconciliation and refunds. The OS payment switch affects new Academy player checkouts after cutover, independently of existing paid access. Only the existing Payabl sandbox adapter is wired. Neither PlayerX client collects card details or redirects to hosted payment pages. Self-service purchasing in PlayerX and production charges remain unavailable.

### External registration, plans and payment enquiries

External learners use **Δημιουργία λογαριασμού** on the PlayerX web sign-in screen. The registration details stay in that form until completion or exit. Requesting another SMS keeps the registration flow. Correct the details to issue a fresh challenge after the cooldown. Enter eight local digits for Cyprus or a full international number. The form rejects explicitly prefixed numbers with just eight digits because the shared SMS service would treat those as local. Account verification, age approval, programme availability and paid access remain separate decisions.

- An Academy super admin opens **Settings → Providers → Συνδρομές PlayerX**. Save an immutable 30-day EUR draft, then confirm publication. There can be 30 unarchived plans and one published plan. To change price or title, publish a replacement. The previous publication returns to drafts. Pause stops the associated Academy player price, and only drafts can be archived.
- Publishing also changes the existing shared Academy player price for new orders in other enabled channels. No other subscription track, outstanding payment amount, previous receipt, expiry, provider secret or release switch is edited. The migration seeds no plans. An existing price is still shown through the subscription view until a named offer is published. A different underlying price suppresses the named offer.
- An eligible learner can request payment instructions after checking the exact amount. Each request records the displayed edition, price through its immutable plan and a random request ID. A retry of that ID does not create another request. There is one open request per member. A changed price, age or delivery decision requires a fresh read. Withdraw only affects this correspondence.
- Staff see the oldest 40 open requests and total count, school code, quoted offer and time. They can start a review, decline or finish the review. New requests for superseded editions can only be declined or withdrawn. Staff can finish an already started review after retirement. The queue does not approve age, capture payment, change access or send payment instructions externally. Existing authorised payment handling remains separate. Only a reconciled active player receipt grants paid access.
- The private learner inbox shows up to 30 latest updates. Request changes are recorded in the same transaction. Payment, age and expiry notices reflect the most recently observed state on a membership read, including the final 72 hours. The school refreshes while visible and on return. No scheduled SMS, email, push or guaranteed background delivery is implied. Marking read through the last displayed item leaves newer messages unread.
- The practice bell is local to the current take. It holds up to 12 recent contacts in the 24-second recording. Open a moment to pause on its exact frame. Restarting clears that take. A retry and the original have independent read states. No student, payment or registration information goes to the standalone pitch.

Apply migration `20261229090000_PlayerXMembership` and the existing separate role grants before enabling the new UI. For upgrades use `ops/postgres/playerx-manager-grants.sql` as the migration owner with the existing mobile and admin roles. Validate both permission checks and the rollback-only `playerx-manager-checks.sql` on a disposable database. Keep the existing Academy MVP, age, delivery, provider and club boundaries. The reviewed preview gateway adds only WebAdmin GET and POST on `/api/admin/settings/providers/playerx/plans`. The external learner endpoint `/api/playerx/subscription/center` uses only the dedicated PlayerX credential.

To roll back, first pause the affected offer or restore the previously authorised price, then revert the client and API together. Preserve all requests, notices and price history. Downgrade refuses to drop a populated ledger. No live price, paid entitlement or provider is activated by deploying this code alone.

## PlayerX identity

The original wordmark and square icon are in `frontend/static/playerx`. Both files contain WebP data. The school website and the Android PlayerX build use those bytes directly. Keep the 3:2 wordmark on black and the 1:1 icon in the launcher. The iOS catalog contains matching PNG sizes.

The learner app uses `frontend/static/playerx/intro.mp4`, the original five-second 720 × 1280 film with stereo sound. Keep the whole frame visible on black. The native OS launch screen stays static, followed by the in-app video. Audio follows the device’s media volume. At zero the film is silent. **Παράλειψη** is the only control.

The web player tries once per eligible tab. If the browser denies autoplay with sound, continue directly to the school. Web session restoration, pending club handoffs, reduced motion, data saving and hidden tabs bypass playback. The video ends on navigation, interruption or error. A six-second limit protects startup if playback stalls.

Run `node --test tests/playerx-intro.test.mjs tests/playerx-brand.test.mjs` from `frontend`. Check zero and low media volume, hardware volume buttons, browser autoplay denial, skip, return from club sign-in and backgrounding. Verify that only PlayerX mobile packages contain the video. To roll back the intro, remove its entry hooks, bundled resources and the exact proxy path together. Retain the static launch artwork.

The school website, its callbacks and the two school panel routes use the PlayerX tab icon. The club handoff shows the destination icon beside the crest and keeps the club browser identity. The parent workspace, POS and other club pages keep their existing theme. Each new school asset needs an explicit path in `deploy/playerx/school.caddy`.

Run `node --test tests/playerx-brand.test.mjs tests/app-install.test.mjs` in `frontend` to check the original files, browser sizes, school paths, manager header and club defaults. Check a narrow screen and desktop after a build. On a branding rollback, restore the previous frontend, native resources and school host paths together. Account access, billing settings and school data need no changes.

## Browser route checks

Run `npm run build` and `node scripts/playerx-routing-check.mjs` from `frontend`. The latter runs the compiled SvelteKit handler in memory with reserved origins. It checks the fixed club-to-school redirect, correct and wrong hosts, callback isolation, admin pages and no-store headers. It makes no sign-in requests or payments.

## Controlled rollout

1. Apply all eight PlayerX migrations in timestamp order to an isolated copy, from `PlayerXPaymentMethods` through `PlayerXSignIn`, `PlayerXManager`, `PlayerXLearners`, `PlayerXAgents`, `PlayerXCatalog`, `PlayerXReading` and `PlayerXMembership`. Apply the standard identity and web-admin grants for distinct, restricted database principals, including `ops/postgres/playerx-manager-grants.sql`. Run the matching permission checks. Run `ops/postgres/playerx-manager-checks.sql`, `ops/postgres/playerx-catalog-checks.sql` and the identity integration fixture `--playerx-auth-fixture` only on disposable databases.
2. Keep the existing club origin as `PUBLIC_ORIGIN` and `PLAYERX_CLUB_ORIGIN`. Register a different bare HTTPS origin in `PLAYERX_WEB_ORIGIN`. The proposed school host is `playerx.lefteriafc.cy`. Confirm ownership and signing identities before use. Build the [native targets and verified links](../../native/member-apps/README.md) with the matching hosts. Publish signed, host-specific associations only after review.
3. For an isolated deployment, validate `docker compose -f compose.yaml -f compose.playerx.yaml config --quiet`. The optional overlay adds a second web process with its own fixed origin. Its Caddy site serves the school, limited sign-in endpoints and named learning operations. It strips cookies and returns 404 for unrelated routes. Admin remains on the club host. The original preview site and its release switches stay independent.
4. The defaults are closed. Enable mobile authentication and tracked club sessions first. Set `MOBILE_TRAINING_SESSION_TRACKING_ENABLED=true` and require fresh player sign-in. Enable `TRAINING_HUB_ENROLLMENT_ENABLED` and `TRAINING_HUB_DELIVERY_ENABLED` for the reviewed curriculum. External learners also need `TRAINING_HUB_FAN_ENROLLMENT_ENABLED=true` outside the Academy-only pilot. Keep existing age-pathway, authoring, content-release and provider gates independent. Set `PLAYERX_ENABLED=true` only for a coordinated test of the club, API and school hosts.
5. Check on actual phones with both apps installed, one app missing, the browser fallback, a shared device, return from background, network loss and logout. Verify separate parent completion, free player progress, refund revocation, source role changes and wrong-organization denial. Confirm deep links for signed builds before distribution.

The public club entry now uses a native link. The existing browser member pages remain available during migration. The separate POS terminal retains its installation support. Existing browser installations are not forcibly removed. Native parity for the remaining club workspaces, rich simulator interactions, device push, signed iOS builds and store distribution requires further validation or implementation.

## Rollback

Turn off PlayerX on both web processes and the API. Remove the optional overlay and school ingress together. This restores the original club learning entry. Deactivate test manager accounts and revoke sessions using the existing administration workflow. Do not delete learning history, subscription records or audit events. Some database downgrades intentionally refuse to run after use. Restore a verified snapshot for a full rehearsal rollback.

This work tracks #626, #947 and #996. No production service, payment account or store listing is activated by a source merge.
