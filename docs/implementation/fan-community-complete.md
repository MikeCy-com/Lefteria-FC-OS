# Fan community implementation — owner request, 19 December 2026

See [Fan posts, discovery and sharing](fan-social-distribution.md) for hashtags, mentions, reposts, saves and protected share links.

See [Feed ranking and operator controls](fan-feed-ranking.md) for the draft continuation in #1055.

## Published continuation — PR #983

The owner approved publication of the recovered implementation on 19 December
2026. All 96 source paths were restored from the saved patch and independently
matched against its manifest. The local recovery and initial GitHub commit have
the same tree, `75415dae56ee723a4970706affe368212e0f5b9e`.

The implementation is now published in
[PR #983](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/983), initially at
`f58b97cf55aa76edfe515d784d964db3de653f2d`, based on
`905ff6fb3faec8f309ef96e84f117bb21c71a837`. The local-only and uncommitted status
statements below describe the earlier implementation checkpoint; current
publication, exact-head CI and merge disposition are tracked by that PR.

Recovery checks passed: the complete frontend suite (2,096 pass with the
build-dependent case subsequently accepted in the three-case compiled SSR run),
58 focused community/advertising/workflow/edge checks, 25 video checks, type
checking, production build and local production-only smoke. This continuation
did not establish a deployed worker or physical-device acceptance. Video
admission remains default-off under the rollout gates below.

## Owner direction and implementation gate

The owner authorizes implementation of the complete fan experience described in the 19 December fan audit: profiles and names/usernames, photo/video capture and upload, explicit publication, following fans/official pages/eligible public players, friends messaging, one social feed with club content, events, public announcements, matches/votes, sponsor placements and attractive real shop products. TikTok creator payments, coins and gifts are excluded. Existing store/payment journeys remain the store's responsibility.

Work item: `fan-community-complete` (owner request; no new external issue or PR created). OS main/base is `905ff6fb3faec8f309ef96e84f117bb21c71a837`, freshly read from GitHub. Original source baseline is `91eafcc9efd01ad177b4f13a869cd5af7041e5b2`; its pinned source was retrieved in the prior fan audit. The sole observed open PR is draft #981, stadium-only head `d3e670520ee386702172ff01308a49edec02c838`; it is not assigned to this work. The previous 94-path football candidate remains in its separate untouched checkout.

New dedicated worktree/branch: `/workspace/scratch/3203b30b5cff/fan-community-complete`, `codex/fan-community-complete`. Head remains the baseline until an authorized publication action. Deployment and live-provider operations are not part of this local implementation gate.

### Manager discussion and decision

Engineering proposed extension of the existing fan post/profile/network and official-content systems, preserving old owner-private rows and introducing explicit owner publication, revision checks and moderation. Delivery challenged unintended publication of existing private content, exposing internal player identities, and confusing a follower directory with a real content feed. Engineering answered with an append-only migration defaulting to private, server-authorized audience checks, pending-review publication and an approved public-player projection.

Engineering challenged camera codec compatibility and actual processing; Delivery accepted bounded MP4/WebM capture/upload with processed-only output and a rootless isolated processor, not decoder execution in the API. Both agree that existing mutual accepted follows and messaging consent are reused for friends messaging. Existing shop, club-content, match and voting data remain authoritative.

**Engineering GO and Delivery GO: implement the full defined feature in reviewable slices and test the complete actual paths.** This does not certify PostgreSQL, processor orchestration, physical devices or production before those checks run. The independent reviewer has supplied specific audience/media/role/lease-race challenges and retains final acceptance responsibility.

### Owned paths

| Owner | Files and responsibility |
| --- | --- |
| Engineering/backend agent | New/extended backend fan endpoints, domain/application contracts, appended EF migrations, backend policy and real HTTP tests, `ops/postgres` fan checks and function grants. Owns the canonical JSON and SQL worker contract. |
| Delivery/frontend agent | Frontend fan types/controller/components/routes/navigation, camera capture, actual UI and focused frontend/browser tests. Owns frontend implementation except generated API schema. |
| Root | `ops/fan-video` isolated worker/processor and its tests; this handoff and deployment/acceptance documentation; existing integration-runner wiring; OpenAPI/schema generation; validation orchestration, artifacts and source preservation. |
| Independent reviewer | Read-only design/source/evidence review; scratch review record only. Does not approve its own implementation. |

No two writers share an owned source file. Field-level API/worker contracts are agreed before dependent bindings. If scope or safety assumptions change, managers resolve them before proceeding.

## Acceptance

1. Fan A creates a real persisted draft with text/photos/video; private old/new rows remain owner-only. Camera capture and file selection follow actual supported MIME capability.
2. Processing validates/rebuilds media in an isolated rootless worker, with durable claim, retry, cancellation and processed-only publication. Unauthorized, revoked or blocked callers cannot read source, output, thumbnail or range content.
3. Explicit publication and review produce a permitted post; Fan B follows the creator and reads/plays it in Following after reload. Deletion, withdrawal, block and profile changes revoke affected reads.
4. Official pages and eligible public adult player profiles are real target types; internal player/guardian records remain private. Existing fan identity and published club sources are reused.
5. Friends exchange actual persisted messages through the existing mutual acceptance/consent model; revocation blocks further delivery and inaccessible history.
6. Club posts/reels, events, public announcements, fixture/vote entries, clearly marked promotions and real shop product cards compose one responsive feed. Existing voting and store navigation remain authoritative.
7. Type/build/policy checks, focused unit tests, real route browser acceptance, isolated PostgreSQL/HTTP tests, migration recovery and independent review are recorded separately. Synthetic API screenshots are never database/production acceptance.

## Environment limitations recorded before implementation

The current host has .NET 10.0.402, Chromium, Node24 and FFmpeg/FFprobe. PostgreSQL18, sudo and Docker/Podman are not currently present. The approved integration runner previously stopped before database setup. Its permissions, database major, loopback isolation and required tests must not be bypassed or weakened. Implementation evidence and unexecuted runtime gates will remain distinct until a supported environment executes them.

## Progress

Implementation started after the explicit manager GO. Actual contract, changed files, commands and final limitations are appended as work completes.

### Integrated media and announcement decisions

The root-owned worker now handles actual MP4/MOV and browser WebM, including
missing-duration recordings, with Full HD portrait/landscape output. Native
codec and disposable-adapter orchestration checks pass locally; this does not
claim rootless Podman or database execution. A separate CI codec job, rootless
user service/timer templates and deployment instructions are included. The
approved integration runner and workspace provisioner now include the fan
SQL checks and explicit app/admin grants, without changing PostgreSQL18 or
the runner's isolation and privilege boundaries.

Public announcements reuse already-public news with an announcement category.
The existing private group announcements are never read by the fan feed: their
`both` audience means parents and players, not all users. Existing public events,
shop products, fixtures, polls and sponsors keep their original data sources.

The independent review found and the implementation corrected a media-read
race, stale protected-audience viewer eligibility, a nullable moderation DTO
field, legacy-video mutation mismatch and a terminal worker quota result.
Each correction still requires the applicable runtime verification; source
review alone is not release acceptance.

Engineering and Delivery accepted the reviewer's worker-availability challenge:
video uploads have a server-side admission capability, defaulting off until the
separate processing service is installed and validated. This configured signal
is shown accurately by the app; it does not pretend to be a live worker heartbeat.
The operator can stop new admissions without removing existing processed video.

Existing fan profile and network authority also requires tracked mobile sessions.
At rollout, set `MOBILE_TRAINING_SESSION_TRACKING_ENABLED=true` using the existing
reviewed authentication configuration and require a fresh login. The new feature
does not weaken the generation/session checks or silently change that global
authentication default. Confirm both tracked sessions and the separately
enabled fan messaging policy in staging before declaring the fan role live.

## Final local implementation and verification

The fan home now combines creator posts, official reels, published club news,
explicitly public announcements, events, upcoming fixtures, existing voting and
prediction flows, marked sponsor placements and real merchandise cards. The
store cards use canonical images, descriptions, prices, stock and sizes and link
to the existing catalog. Its existing online checkout is not activated by this
feature and must not be described as a completed payment journey.

The app exposes editable existing identity, follows by canonical target type,
reciprocal friends, consent-guarded messaging, photo capture, file selection,
native camera recording, versioned drafts, processing states, audience selection
and explicit moderation submission. The current policy permits eligible adult
fan publishing and public adult first-team player targets; Academy children and
private parent/player announcements are not made public. This is the existing
club identity and messaging model, not an independent account system.

Final local checks:

| Check | Observed result and scope |
| --- | --- |
| Frontend full tests | 2,096 passed, 0 failed, 1 existing build-dependent skip; 2,097 total. That compiled SSR case passed separately after the production build. |
| Frontend type check and production build | 0 errors; 71 pre-existing warnings; build passed. |
| Generated API client | Regeneration is byte-identical to the generated candidate schema. |
| Frontend production smoke and compiled Academy SSR | Passed. |
| Backend Release API and integration project | Passed; final integration compile has 0 warnings and 0 errors and includes final migration/range/concurrency sources. |
| Backend policy checks | 91 passed. |
| Preview routing/security inventory | 79 passed, including all seven advertising admin operations and two protected mobile operations. |
| Release-gate unit/source fixtures | 55 passed; not actual production authorization. |
| Processor and orchestration | 25 passed: actual local codecs, mocked database/container adapters. |
| Advertising image codec | Actual native 1920 × 1080 and EXIF-oriented 1080 × 1920 JPEG processing passed, with metadata/size/invalid-input checks and unchanged 1024 px avatar behavior. |
| Dependency audits | Frontend and API-client lockfiles report zero known vulnerabilities at audit time. |
| Workflow validation | Pinned, checksum-verified actionlint 1.7.12 passed both changed workflows; CI itself has not run. |
| New fan UI browser scenarios | Five integrated cases passed: community at phone 390 × 844, desktop 1440 × 900 and compact 320 × 740; advertising at phone and desktop. APIs/identities remain synthetic. |
| Existing fan UI | Official reels and match-prediction browser scenarios passed against synthetic APIs. |
| Actual camera media processing | Final phone browser capture reencoded and fully decoded by native FFmpeg at 1920 × 1080. |
| Previous candidate preservation | All 94 earlier football candidate source hashes remain unchanged. |

The phone browser scenario really invokes native camera/microphone APIs and
MediaRecorder using Chromium's synthetic capture devices. Desktop and compact
scenarios select a deterministic media fixture. The browser report records this
provenance and preserves its original execution results. No browser scenario
establishes real database persistence or physical device acceptance. Local
H.264/AAC playback is unsupported in the available working headless build; its
failure state, authenticated delivery and object-URL revocation were checked.
A strict supported-Chrome CI job requires successful playback and advancing
time and is included in the existing browser aggregate gate.
The final generated API contract adds 27 paths and 28 schemas without changing
or removing existing definitions; export/client generation is byte-idempotent.

The final independent review closed the observed source findings, including
current audience/author eligibility, snapshot-consistent protected data reads,
legacy mutation/quotas, suspended root-comment visibility, bounded media reads,
camera cleanup, mobile navigation overlap, exact edge routes and unknown-rate
WebM capture. Review does not substitute for the unexecuted runtime gates.

### Remaining release gates

The approved PostgreSQL18 integration runner was attempted and stopped before
database setup because `sudo` is unavailable. PostgreSQL18 and Docker/Podman are
also absent. No bootstrap, privilege, version or isolation guard was weakened.
The compiled SQL/function/grant/HTTP/concurrency suites, migration recovery and
actual rootless worker lifecycle still require a supported disposable/staging
environment. Physical Android/iOS recording, playback, permissions and background
cleanup must also be checked. Video admissions stay default-off until the real
service is installed and these checks succeed; tracked sessions and the existing
messaging policy must be configured for rollout.

This is an uncommitted local implementation candidate on
`codex/fan-community-complete`, based on main
`905ff6fb3faec8f309ef96e84f117bb21c71a837` (rechecked against GitHub).
No commit, push, merge, deployed migration, provider change or live release has
occurred. The prior 94-path football candidate is separate and preserved.

## F06 completion gate — explicit fan advertising controls

The final requirements comparison found that canonical sponsor cards and fixed
interleaving did not fulfil F06's scheduled, manager-controlled advertising.
The 69-path core snapshot is retained in scratch as an intermediate checkpoint;
its green local tests do not certify full requirement coverage.

Engineering proposed one revisioned placement referencing a current approved
sponsor, current public in-stock product or published official reel. The
placement stores its own explicit fan-channel schedule and cadence, without
publishing any private marketing planning fields or creating a second shop or
social account system. Current creative eligibility is rechecked on projection.
Delivery challenged the read-only existing media picker; Engineering accepted
an actual bounded sanitized creative upload, private until explicit publication.
Creative processing must preserve useful advertising image detail and aspect
ratio rather than accidentally applying avatar cropping.

Both managers agreed on the existing `/admin/sponsors` surface and marketing
read/write authority; publish and withdraw additionally require the existing
manager/super_admin publication role. The contract uses revisioned draft,
image and publication actions, start-inclusive/end-exclusive server time,
cadence 3–20 and priority 0–100. The fan feed applies cadence after its ordinary
content mix, clearly labels the advertisement, replaces automatic sponsor-as-ad
insertion with explicit placements, and renews the active projection every
25 seconds while visible plus on returning to the page. Each observation has a
hard 30-second monotonic authorization lease, so a failed refresh cannot keep an
advertisement visible indefinitely. Known end times also remove the card locally;
request transit must not extend them. This refresh latency must be stated honestly.

**Engineering GO, Delivery GO and Director GO: implement this missing F06 slice
as completion of the owner's existing full scope.** No new business approval is
needed. Root owns generated contracts, exact edge routes and common runner/grant
wiring; Engineering owns the backend/migration/checks; Delivery owns its admin
and fan UI/tests; independent review remains read-only. The exact interface is
recorded in scratch `fan-community-build/ads-contract.md` before dependent edits.
No ad payments, bidding, tracking or analytics platform is introduced.

### F06 completion and final review

The agreed placement and actual creative-upload paths are implemented and
integrated. The final feed admits up to 200 currently eligible placements across
the two organizations while retaining 100 per organization. An eligible campaign
becomes due after its configured initial organic count and, subsequently, at
least that many organic cards since its own last appearance. Never-shown or
least-recently-shown due campaigns rotate first, with priority and stable ID as
tie-breakers. At least three organic cards separate any two advertisements.
No persisted impression/click tracking is added. Recomputing the same organic
prefix preserves insertion keys and pagination order.

Final browser acceptance exercises the actual manager and fan routes together,
including image-file submission, separate private/public snapshots, future
activation, revision conflicts, wrong publication receipt, current source
withdrawal, local expiry, protected Blob cleanup and marketing-role denial.
The configured 30-second monotonic lease was observed removing a stalled-refresh
advertisement at 30,256 ms in the final run (within the 31-second test allowance).
This is normal browser timer scheduling evidence, not an exact real-time SLA.
The server always rechecks source, revision and window on a new protected read.

The final full frontend, type/build, compiled SSR, production smoke, backend
compile, policy and exact edge checks passed. The 71 Svelte warnings originate
from 32 files byte-identical to base; no candidate warning source was added.
Independent review has closed the concrete source findings. The live-release
gates above remain mandatory and unexecuted where stated.
