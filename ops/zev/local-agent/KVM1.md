# Running the ZEV reader on a shared one-core preview VPS

The [standalone Compose file](compose.kvm1.yaml) runs one private reader. Voice and ordinary chat keep their existing separate worker. The reader runs one task at a time even when nobody has the admin page open.

An optional [operator review](../astra/README.md) can supply verified exercise
IDs for later studies. Only local, versioned catalog entries can appear in
the reader. Leave `PREVIEW_ZEV_KVM1_REVIEW` empty to use the original study
plans. The reader has no hosted inference client, paid subscription or key.

## What appears in the owner panel

- The first idle step checks the installed reader and answer retry logic in disposable test directories. An applicable tested patch can appear for human review. The board keeps one current code proposal. The existing retrieval controls check early and late matches, Greek, short text and missing terms before activating the bundled focused selector. A changed build must be checked again.
- Each study checks nine page, GET and handler links across Lefteria FC OS, PlayerX and FootVers in the packaged OS map. The target rotates by project and route. The map can reveal missing static links. It cannot establish uptime, request latency or live database health.
- Each study reads at most one fixed official entry from the [eight-topic curriculum](tools/documentation.py). Websites see the VPS address and the public documentation path. No search service, private questions, application data, logs or source code go out. Failed reads do not create a draft. Bounded retries let the queue move on.
- A reference draft lists matched terms and a suggested local test. The test idea comes from the reader. A matching term does not verify the idea. The reader compares the opening and focused passages and reuses the matched terms only for the same document, build and profile. It keeps a digest and fixed vocabulary per topic. The board tracks successful steps and selector changes, separate from software releases or model training.
- A confirmed manual web question can return a labelled excerpt and citation from a matching cached manual. Unsupported questions, cache misses and requests for generated drafts return unavailable. The API still charges its normal request quota for failed attempts. The full reader supports broader search and authored drafts.

This mode does not start inference, search, training, repair, the OS twin or release workers. It grants no database or repository access. The shared eligibility endpoint remains closed to other automatic jobs. The full reader retains its measured startup reserve requirement.

## Resource limits

The container has a 160 MiB memory limit with no extra swap allowance, a 0.20 CPU quota, low CPU shares, 16 process slots and a 16 MiB temporary filesystem. Temporary files count toward the memory limit. The limit covers the reader only. A host running the existing voice worker and both environments still needs capacity for their peaks.

For a 3,915 MiB host the fixed small-host policy requires **608 MiB available** to start. It reserves the larger of 512 MiB or 12% of host memory plus 96 MiB for startup. During work it checks the underlying reserve again. CPU use must be below 35% to start and below 60% to continue. All configured API instances must report continuously with five quiet minutes and signals less than ten seconds old. Missing signals, user requests and resource pressure defer the current assignment. The next check is at least one minute later. A paused or interrupted test cannot activate a new profile.

On a shared machine, CPU and memory measurements cover the host. Request counts cover only publishing API instances. A preview-only signal cannot establish production inactivity. Measure production and testing response times under representative load before leaving the worker enabled.

The initial studies are spaced five minutes apart after the first code check. After the first rotation, studies run at most once per 45 minutes on success. A full pass spans the six-hour cache lifetime. On cache hits no fetch process starts. The manuals stay in a capped SQLite cache in the container's temporary filesystem. The persistent board retains at most 20 items within 128 KiB of item data, a 32-step diagnostics window and one rolling checkpoint. The SQLite database and its transaction files add overhead.

## Preview setup and rollback

1. Use a reviewed build with authenticated API activity reporting. Verify the preview reader network and the existing `lf-zev-research-local_creations` volume identity. For an existing installation, back up and verify the journal first using the [recovery procedure](README.md#pacing-and-recovery). Record the previous image, configuration and worker pins. Stop the previous reader before switching. Check the old project's model, repair and search services separately. Changing Compose files leaves existing containers running.
2. Obtain the separate `zev-kvm1-<sha>` artifact from the successful preview images workflow for the exact merged commit. Validate its digest, `SHA256SUMS`, image ID and source and revision labels. The Linux AMD64 build runs the installed checks in a network-disabled container under the reader limits. Load the reviewed archive on the preview host and set `PREVIEW_ZEV_KVM1_REVISION` to that SHA. Use the existing dedicated `PREVIEW_ZEV_WEB_BRIDGE_TOKEN` in the API and worker, and list all preview publishers in `PREVIEW_ZEV_ACTIVITY_SOURCES`. Their individual IDs come from `PREVIEW_ZEV_ACTIVITY_SOURCE`. Keep credentials outside the repository. The reader needs no model path or search configuration.
3. For an authorized preview change, set `PREVIEW_ZEV_WEB_ENABLED=true` on both sides and `PREVIEW_ZEV_PUBLIC_CYCLE=true` on the reader. Both opt-ins default off in this file. Validate with `docker compose -f compose.kvm1.yaml config -q`. Use that file alone. The `full-local` deployment validator still requires the full model stack.
4. Start only the reviewed reader with `docker compose -f compose.kvm1.yaml up -d --no-deps zev-reader`. Follow the existing preview procedure to verify its network, worker and image pins. Verify the deployed revision, liveness, readiness and homepage. The web container probes the server's robots route so scheduled checks do not trigger homepage API calls. Keep the owner panel closed through the quiet period. Inspect the private journal read-only for a completed code check on the current checkpoint and a new improvement with a matching document fetched after startup. Check `docker stats --no-stream`, available host memory, restarts and both environments' response times. Then verify the owner board.
5. For immediate rollback, stop the reader with `docker compose -f compose.kvm1.yaml stop zev-reader`. Restore the previous image, configuration, worker pins and previous service selection. Recheck both environments. If the reader was previously off, leave it off. Never remove the creations volume. The small reader uses its own `kvm1/` subdirectory on that volume. Full-reader history and pending assignments remain at the volume root.

## Offline verification

Run `python -B -m agent.os_map --check` and `PYTEST_DISABLE_PLUGIN_AUTOLOAD=1 python -B -m pytest -q -p no:cacheprovider tests` from this directory with the pinned dependencies. The [small-host tests](tests/test_kvm1.py) use disposable directories, a loopback bridge, synthetic activity, sample documents and the actual isolated regression checks. They do not measure Linux cgroups or hosted application latency.
