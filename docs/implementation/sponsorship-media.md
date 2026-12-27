# Sponsor and partner media

Reuse the existing PostgreSQL registry and separate sponsor/partner owner
kinds. The exact organization and original item ID identify the record.
Imported identities must remain current. Native records must already exist
and cannot shadow a current imported item.

Upload stages a private image via the exact WebAdmin multipart route
`POST /api/admin/website/sponsorships/{kind}/{id}/media?organization_id=...`.
The existing origin guard, fresh cookie/credential check, sponsors:write
capability, organization grant, shared bounded sanitizer and idempotency
key apply. The private readers and staging wrapper are restricted to the
admin runtime, and the public runtime receives only the approved projection.

Draft save does not publish an image. Only the existing manager-approved
published snapshot authorizes anonymous reads. Replacement and withdrawal
revoke prior public image access. The public reader requires the existing
ready public-sections source and exact bounded approved projection.

The Greek editor reuses the shared picker for sponsor logo (1200 × 1200,
transparent PNG recommended) and partner cover (1600 × 900), local preview,
replacement, cancellation, retry and removal. The existing external URL
and legacy published-media picker remain available; record-owned managed
references are not added to the cross-record published library.

Disposable SQL and real-cookie HTTP fixtures cover imported/native scope,
private staging, manager-only approval, replacement, readiness and
withdrawal. Contracts, route inventory and permissions are updated; fresh
CI and actual browser interaction verification are required. No extra
banner/headshot fields, automatic publication, orphan cleanup or deployment.
