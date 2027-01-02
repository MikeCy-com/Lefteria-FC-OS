# Optional Astra exercise reviews

The operator can ask GPT-6.3 Astra to choose one of three synthetic regression
exercises for a public engineering topic. This is separate from the KVM 1
reader. Neither the reader nor the club API has a provider key. No chat,
voice sample, website text, project name, file, log, private record or test
evidence goes to the provider. The provider can see the fixed prompt, account
and originating IP. The tool requests `store=false`. Provider retention rules
still apply.

## Set up the operator

Use an isolated Linux operator environment with Python 3.11 or later. Copy
the reviewed operator files and the [offline catalog](../local-agent/tools/astra_catalog.py)
from the same revision. Do not mount the repository, Docker socket, user
directories or an application database into a networked job. Set
`PYTHONPATH` to the directory containing the reviewed `tools` package.
With a development checkout, the commands below run from this directory.

Use a private durable directory for the ledger, outside the application
rollback set. Never replace a missing ledger automatically. Keep its backups
private and check them against the provider account before resuming spending.

```sh
export PYTHONPATH=../local-agent
umask 077
ledger=/state/reviews.sqlite3
python3 -B review.py --ledger "$ledger" --initialize 1
```

Initialization is explicit and refuses to replace a file. Choose 0 for
offline work, or a lifetime limit of 1 through 7 requests for this ledger.
Resetting or restoring the ledger can invalidate the limit. Set a separate
monthly limit in [Hostinger AI Router](https://hpanel.hostinger.com/ai-router/api-keys)
before enabling requests. A request limit alone cannot constrain the price
of each call. Check usage and shared credit balance separately. No automatic
top-up, model routing, scheduled call or provider fallback is configured here.

For an authorized call only, mount the dedicated key read-only as
`/run/secrets/zev_astra_token`, owned by the operator UID with mode 0400 or
0600. A Hostinger Router key goes only to
`https://router.hostinger.com/v1/responses` with model `gpt-6.3-astra`.
Never put key material in command arguments, a Compose environment, source,
shell history or test output. The synthetic choices are identical for all
three projects. A paid suggestion is reusable across them without sending
the project ID.

```sh
ZEV_ASTRA_ENABLED=true python3 -B review.py --ledger "$ledger" --project os --review python
```

The tool commits a ticket before a request. Concurrent requests, interrupted
jobs, timeouts and rejected replies cannot cause an automatic repeat. Only a
validated selection ID is retained. A previously spent ticket is never
refunded by feedback or a catalog revision. Do not treat a suggestion as an
executed test. The paid operation accepts no free-form prompts and grants
no application privileges.

## Retain a verified lesson and disconnect

After running the selected local regression and checking the evidence, an
operator can attest to the result. The fixed scenario ID comprises the
catalog version, topic and choice. Use the actual 40-character tested Git
revision and SHA-256 of the test evidence. The tool checks their format.
It relies on the operator to establish that the test ran and the evidence
belongs to it. Never fabricate a passing outcome. Local choices can be
recorded even with zero paid tickets.

```sh
python3 -B review.py --ledger "$ledger" --project os --attest python "$choice" pass "$tested_sha" "$evidence_sha256"
python3 -B review.py --ledger "$ledger" --export
python3 -B review.py --ledger "$ledger" --project os --review python
```

Use `os`, `playerx` or `footvers` for the project. Each of the seven
engineering topics keeps one current compact outcome per project. A later
`fail` or `revoke` replaces that outcome and blocks reuse and paid retry.
Greek-language studies remain entirely local. Export only the resulting
`PREVIEW_ZEV_KVM1_REVIEW` setting through an approved testing rollout.
Refresh the reader with the latest export after every change, including an
empty export to withdraw all earlier suggestions. Running readers retain
their previous configuration until refreshed. The export contains no
evidence, source, operator identity or credentials.

The reader still checks the current build, resource availability and official
reference before recommending a local exercise. When its documentation cache
is missing or expired it needs internet access to produce a fresh study.
The disconnected operator lookup above needs neither the cache nor internet.
A historical result never
certifies a new build. The operator can consult verified choices offline
without a key. To disconnect, stop issuing reviews, unmount the secret and
revoke the dedicated key when authorized. Preserve the ledger and the
approved export. This is reusable local memory. It does not update model
weights or authorize a deployment.

Run `PYTHONPATH=../local-agent python -B -m pytest -q -p no:cacheprovider`
in this directory for offline tests with synthetic requests and temporary ledgers.
