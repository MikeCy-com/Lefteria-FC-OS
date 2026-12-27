# Browser edge security — audit slice

Source-only change. No staging, live site, certificate, provider or database access.

## Controls

- Production HSTS: only when Caddy receives actual TLS. Start at `max-age=86400` (one day); do not include subdomains or preload. Verify certificate renewal and every affected hostname before increasing duration. Rolling back a header does not instantly clear a browser's existing HSTS cache.
- Production CSP enforces only same-origin framing and base URI; preview enforces no framing and same-origin base URI. Outgoing iframe loads are not prohibited by these directives. Append policies so a narrower upstream policy is never replaced.
- Broader CSP candidate is report-only, with no report-uri/report-to destination. Inspect console violations on controlled synthetic browser journeys; no private URLs or content leave the environment. It is not complete XSS protection.
- Existing nosniff, framing/referrer, private no-store and noindex policies remain. Remove Server from ordinary responses and proxy failures, retain real HTTP status and existing authentication challenges. No broad cache rewrite on ordinary public pages.
- Do not set HSTS on the shared preview hostname's alternate port; HSTS is host-wide. Do not restrict camera, microphone, geolocation, fullscreen or payment feature permissions blindly.

## Evidence and release hold

The isolated edge workflow runs the actual tracked production Caddyfile and actual generated preview Caddyfile against synthetic upstreams on a disposable Docker network. All published ports are ephemeral loopback TCP; TLS uses a trusted disposable CA or self-signed fixture with exact SAN. The test checks HTTP does not emit HSTS even with a spoofed forwarding header, HTTPS does, both CSP policies coexist with stricter upstream CSP, private denials/cache controls, redirects, not-found, preview route denial and reverse-proxy failures. Existing full Compose checks remain.

Before promotion of the broader candidate, test public pages, admin login and sessions, optional SMS 2FA, mobile PWA installation and offline path, camera/video uploads, official external embeds, 3D training, notifications, invoice/PDF, payments and provider redirect journeys in isolated staging with fake or explicitly authorized sandbox providers. Resolve script nonces/hashes and exact origin allowlists. No production deployment or automatic merge is authorized. This slice does not fix runtime CVEs or close the audit release gates.
