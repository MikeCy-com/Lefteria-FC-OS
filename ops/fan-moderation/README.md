# Fan content moderation worker

This opt-in worker initially accepts text-only submitted fan-post revisions. The database and worker independently hold all new photo/video publication private before any generic provider request. A mandatory child-safety signal is retained by the database outside ordinary approval; resubmission of that post cannot clear it. A literal match still requires the mandatory semantic text check. The image/video analyzer below is retained for isolated synthetic codec and adapter tests only. It is not a qualified visual safety workflow or production publication capability. The database verifies the lease, revision, policy, content snapshot, audience and author before committing text results.

This directory is independent of the existing fan video upload/transcode worker.
The existing upload/transcode, private-media and historical published-media visibility rules remain authoritative. New visual submissions are not admitted to this worker.

## Delayed mandatory results

The database keeps a bounded hashed receipt of an issued claim; it consumes
that receipt once and may record a minimal, private late mandatory signal
separately from ordinary publication. A stale completion still returns
`discarded`; it cannot authorize publication. A valid late signal on an
identical current snapshot retains the private hold, while a changed revision,
withdrawn or deleted post is not restored or overwritten. No new worker
permissions, raw tokens, media, provider payload or extra provider requests are
required. See the implementation document for the proposed correlation window
and the outstanding qualified safeguarding, retention and operational gates.
The live worker/provider remains unapproved for activation.

## The `fan-content-v1` analyzer profile (visual stages are isolated-test only)

| Input | Check | Stored evidence |
| --- | --- | --- |
| Caption | Normalized literal words/phrases, then semantic moderation of the original text. Empty text is explicitly accounted for. | `text` after the text stage completes. |
| Attached photos | Every attached sanitized JPEG, at most four, is included in the moderation request. | `images` after the complete attachment batch returns a valid result. |
| Video visuals | Fully decode/probe the processed MP4 timeline. Select the first decoded frame at or after each one-second point, plus the first and final decoded frames; at most 61 images for 60 seconds. Moderate all selected JPEGs in batches of at most eight. | `video_frames` only when all batches complete; actual sample count, interval and timestamps in milliseconds. |
| Video speech | Decode the complete AAC track to bounded mono 16 kHz PCM WAV. Transcribe it, then check both literal rules and semantic text categories. | `video_audio` and `audio: transcribed` after all speech checks complete. |
| No audio / digital silence | Verify no audio stream exists, or stream-decode every original channel at its native sample rate and verify every finite float PCM sample is zero. | `video_audio` and `audio: silent`. The extractor distinguishes the two cases before this summarized database value. |

Sampling does **not** inspect every video frame. Short events between samples can
be missed. Transcription checks speech recognized in the mono mix; it does not
certify every overlapping voice or classify music, non-speech sounds or inaudible
speech. A non-silent source that cancels to digital silence in the mono mix, or a
non-silent track returning an empty transcript, is held as
`video_analysis_unavailable`. These results are signals under the declared
policy, not exhaustive safety certification.

The provider supports these image categories: `sexual`, `violence`,
`violence/graphic`, `self-harm`, `self-harm/intent`, `self-harm/instructions`.
Harassment, hate, illicit activity, and `sexual/minors` are text-only in this
model. Images and video samples do not acquire coverage for those categories.
A policy without any supported image category cannot clear visual media. Known
or suspected CSAM must not be sent to this general moderation endpoint; a
positive caption flag stops processing before media is submitted.

Literal rules use NFKC, Unicode casefold (including Greek final sigma), accent and
format-character removal, and whole alphanumeric tokens or adjacent token
phrases. Punctuation and whitespace separate tokens. This avoids substring
false positives such as a rule for `block` matching `blocking`. Greeklish must be
entered as a separate literal rule; no transliteration, fuzzy matching or admin
regular expressions are performed. Original display content is preserved.

## Provider contract

Only the fixed text moderation endpoint is used by production run_once in the restricted rollout. The following lists the retained adapter capabilities; visual/transcription calls occur only with synthetic test transports. No configured URLs, redirects,
cookies, proxy environment or remote media-fetch URLs are used:

- `https://api.openai.com/v1/moderations`, model `omni-moderation-latest`, explicit
  text parts or base64 JPEG data URLs. All expected category booleans, finite
  scores, applied input types and the overall flag are validated.
- `https://api.openai.com/v1/audio/transcriptions`, model `gpt-transcribe`, JSON
  response, complete bounded WAV file. No language is forced, translated text is
  not substituted, and the transcript is capped at 8,000 characters.

The configured review-category booleans decide flags. A score threshold is not
invented. The adapter checks modality support rather than interpreting an
unsupported category's false flag as visual clearance. Provider credentials and
content are never logged or copied into the codec environment. Only category
names, declared coverage, bounded sampling metadata and safe technical error
codes reach the completion function. Provider request IDs, full responses and
transcripts are not persisted by this worker.

Primary documentation consulted for this implementation:

- [Moderation guide and supported modalities](https://developers.openai.com/api/docs/guides/moderation)
- [Moderation model](https://developers.openai.com/api/docs/models/omni-moderation-latest)
- [File transcription guide](https://developers.openai.com/api/docs/guides/speech-to-text)
- [Transcription HTTP reference](https://developers.openai.com/api/reference/resources/audio/subresources/transcriptions/methods/create/)

Those documents describe `gpt-transcribe` as the current file-transcription
model. No existing education-generation credentials or enabled flag are reused.
The source does not establish that an operator has enabled the worker or that a
particular provider account can access either model.

## Queue and completion

The dedicated `lefteria_fan_moderation_worker` PostgreSQL service uses only the
separately granted functions. It must not be an API or owner database account.

```sql
SELECT club.claim_fan_content_check()::text;
SELECT club.finish_fan_content_check(
  job_id, lease, outcome, reasons, coverage, error, details
);
```

A production claim contains IDs/revisions, caption and the policy's literal terms/categories; its images array is empty and video is null. Unexpected visual claims fail closed before any provider or codec call.
Completion has seven arguments. `details` uses profile `fan-content-v1`, optional
`audio`, `video_sample_interval_ms`, `video_frame_count`, and
`sample_timestamps_ms`. Partial checks never receive complete coverage labels.

- `clean`: the required text assessment completed with no configured positive signal.
- `flagged`: a required text assessment plus applicable literal checks produced a positive signal. SQL may return unavailable instead for mandatory child-safety signals, preserving the hold.
- `retry`: transient provider/network/timeout failure. SQL bounds attempts and
  schedules retry; there are no hidden provider retries inside one job.
- `unavailable`: disabled/misconfigured provider, rejected provider request,
  malformed response, unsupported coverage, or invalid/incomplete media evidence.

SQL may return `discarded` for stale work or `retry` after a concurrent policy
edit. The worker accepts those results. A lost completion receipt never triggers
a second completion call. Lease expiry provides recovery for uncommitted work.

## Execution and resource boundary

The trusted host runs `worker.py`, `policy.py`, and `provider.py` with Python 3.10
or later and `psql`. The codec image contains only `extractor.py`, Python, FFmpeg
and FFprobe. It has no provider or database dependency.

The host requires a private, worker-owned, dedicated tmpfs scratch mount with
at least 96 MiB free and a total capacity no greater than 256 MiB. It refuses
symlinks, unsafe ownership/permissions, shared worker locks, and abandoned job
directories. Media output opens use `O_NOFOLLOW`, reject hard links/devices, and
validate the exact allowlisted output names, lengths, timeline and WAV data.

Rootless Podman runs a **locally built immutable image ID** (`sha256:...`) with
`--pull=never`, no network, a read-only root filesystem, all capabilities dropped,
no new privileges, a private bounded tmpfs, no inherited environment, no HTTP
proxy and no host socket. The only job mounts are one read-only MP4 input
directory and one output directory. Container cleanup must be confirmed before
scratch is removed; otherwise the next invocation blocks for operator review.

Limits include 25 MiB processed MP4, 1 MiB per JPEG, 2 MiB WAV, 48 MiB database
response, 12 MiB HTTP request and 64 KiB HTTP response. Each provider request has a
wall-clock timeout including DNS/TLS/body reads (20 seconds for moderation,
45 seconds for transcription). At most 12 provider requests are possible for
the largest post. The provider budget is 480 seconds, the isolated codec is
limited to 150 seconds, and the service hard timeout is 540 seconds, within the
database's ten-minute lease. A timeout cannot yield `clean`.

The original-channel silence scan admits only mono/stereo AAC at native rates
from 8 to 48 kHz. It streams at most the declared duration plus 120 ms of decoder
padding, validates complete sample/frame counts and finite float values, and
has a 15-second wall-clock and CPU bound within the existing codec limit. It
does not persist PCM or add provider requests. The private codec manifest must
include a strict `source_silent` boolean before the host accepts an audio result.

## Operator configuration

These are configuration names, not an instruction to activate or deploy this
worker. Keep credential files private and outside the repository. Any provider
activation, image build/install and service enablement use the deployment
process's existing authorization.

| Environment variable | Purpose |
| --- | --- |
| `FAN_MODERATION_ENABLED` | Must be exactly `true` to permit provider calls; otherwise claimed work becomes unavailable. |
| `FAN_MODERATION_API_KEY` | Dedicated operator-provided OpenAI key; host only. |
| `FAN_MODERATION_PGSERVICEFILE` | Private libpq service file defining `lefteria_fan_moderation_worker`. |
| `FAN_MODERATION_PGPASSFILE` | Private libpq password file for that role. |
| `FAN_MODERATION_SCRATCH` | Private bounded tmpfs mount. |
| `FAN_MODERATION_IMAGE_ID` | Locally installed immutable rootless extraction image ID. Required for video checks. |

The provided user service expects the three trusted-host modules under
`/opt/lefteria-fan-moderation/`, the environment file under the service user's
private configuration directory, and Podman/psql at their fixed `/usr/bin` paths.
It runs one job per invocation; the timer waits until the previous invocation
finishes. No service is installed or enabled by the code or tests.

## Validation and recovery

Run the focused checks from the repository root:

```bash
python3 -B -m unittest discover -s ops/fan-moderation -p 'test_*.py' -v
```

The codec-only suite is self-contained in the image. CI can override its entry
point without mounting host modules or secrets:

```bash
docker run --rm --network none --read-only --cap-drop ALL \
  --security-opt no-new-privileges --pids-limit 64 --memory 512m --cpus 2 \
  --tmpfs /tmp:rw,noexec,nosuid,nodev,size=128m \
  --entrypoint /usr/bin/python3 lefteria-fan-moderation-check \
  -I -B -m unittest discover -s /opt/fan-moderation -p test_extractor.py -v
```

Provider and database calls in tests are fakes. Codec tests generate tiny local
MP4s and execute the real FFmpeg/FFprobe extraction code; they do not consume fan
media. Separate tests inspect the rootless container command, absence of secrets
from its environment, all-photo/late-frame/audio flags, incomplete coverage,
stale completion, lost receipts, and cleanup failures. Real Podman containment and
provider availability require separately authorized environment validation.

Stop the timer to pause processing; stored jobs/history remain intact. Missing
or failed checks stay unavailable or retryable and cannot publish. Do not edit
job rows to clear an unavailable check. After resolving ordinary text configuration failures, use the application's authorized resubmission flow. Visual and mandatory safety holds are not ordinary retries and cannot be cleared by admin approval or repeated submission. Qualified safety handling and actual rollout remain separately gated. For abandoned
scratch, confirm the named decoder has stopped before an operator removes that
job directory; do not blindly clear it while the container may still be alive.
