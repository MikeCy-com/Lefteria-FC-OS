---
name: seo-optimization
description: Check Lefteria FC OS public SEO, canonical URLs, robots, and sitemap privacy. Use when changing a public page, metadata, `/robots.txt`, or `/sitemap.xml`.
---

# SEO optimization

## Required inputs

- The public path.
- The origin under test. Preview and local origins are not indexable.
- Whether the record is public, first-team, and, for a player, age 18 or older.

## Specialists

`frontend-engineer` owns the SvelteKit public routes and metadata. `backend-engineer` owns the anonymous public projection. `security-engineer` checks that robots rules are not treated as access control.

## Steps

1. Read `docs/implementation/public-seo-parity.md`. Canonical sitemap links use `https://lefteriafc.cy` only for the indexable production origins. A preview, local host, HTTP origin, or nonstandard port must stay `Disallow: /` and must not publish the sitemap.
2. Use the trusted SvelteKit origin. Do not build the sitemap from a user-supplied Host header.
3. Include only implemented public paths. Do not add pending shop, registration, checkout, or polling URLs.
4. Exclude Academy youth and players with unknown age, even if a public DTO exists. Exclude family data, phone numbers, and account identities.
5. Keep one canonical URL for the public document. Legacy ID aliases that already return 301 stay 301. Do not invent a new redirect map.

## Testing

- The existing frontend tests for robots, sitemap, and public pages through `npm test` in `frontend/`.
- `npm run smoke:web` in `frontend/`.
- A direct GET of `/robots.txt` and `/sitemap.xml` on the origin under test. On a non-production origin, sitemap 404 with noindex is the expected result.

## Acceptance

- The public page has one canonical URL and no private fields in the HTML or sitemap.
- Preview robots output disallows indexing.
- A missing public projection returns the documented non-cacheable 503 rather than an empty successful sitemap.

## Failure recovery

- If a youth profile appears in sitemap output, remove it and add the existing age and organization guard. Do not publish the preview to clear the result.
- If the origin check uses a forwarded host, stop and use the trusted event URL.
- Robots and noindex headers are not a substitute for authorization.
