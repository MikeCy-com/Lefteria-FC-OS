/* Installation support only. No private pages, API data or credentials are
   cached. Existing push subscriptions stay on /mobile/push-service-worker.js. */
const fallbackPolicy = "default-src 'none'; base-uri 'none'; frame-ancestors 'none'";
const reconnect = `const retry = () => location.reload();
document.querySelector('a').addEventListener('click', event => {
  event.preventDefault();
  retry();
});
window.addEventListener('online', retry, { once: true });`;
const offlineApp = '<!doctype html><html lang="el"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Λευτεριά FC · Εκτός σύνδεσης</title><style>html{color-scheme:dark;background:#080808;color:#f8f8f8;font:1rem/1.5 system-ui,sans-serif}body{box-sizing:border-box;display:grid;place-items:center;min-height:100vh;min-height:100dvh;margin:0;padding:24px;text-align:center}h1{font-size:clamp(1.55rem,5vw,2rem);margin:0 0 8px}p{color:#d5d5d5;max-width:34ch;margin:0 auto 24px}a{box-sizing:border-box;display:inline-grid;place-items:center;min-height:44px;padding:8px 18px;border-radius:8px;background:#f6bb38;color:#080808;font-weight:700;text-decoration:none}a:focus-visible{outline:2px solid #fff;outline-offset:4px}</style><body><main><h1>Είσαι εκτός σύνδεσης</h1><p>Η εφαρμογή της Λευτεριάς FC θα ανοίξει μόλις συνδεθείς ξανά.</p><a href="">Δοκίμασε ξανά</a></main><script>' + reconnect + '</script></body></html>';

self.addEventListener('fetch', event => {
  if (event.request.mode !== 'navigate' || event.request.method !== 'GET') return;
  if (/^\/footvers-admin(?:\/|$)/i.test(new URL(event.request.url).pathname)) return;
  event.respondWith(fetch(event.request).catch(() => {
    const path = new URL(event.request.url).pathname;
    const mobile = path === '/app' || path.startsWith('/app/');
    return new Response(
      mobile ? offlineApp : '<!doctype html><html lang="el"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Λευτεριά FC · Εκτός σύνδεσης</title><body><h1>Δεν υπάρχει σύνδεση</h1><p>Συνδέσου στο διαδίκτυο για να ανοίξεις την εφαρμογή.</p><a href="/app">Δοκίμασε ξανά</a></body></html>',
      { status: 503, headers: {
        'Content-Type': 'text/html; charset=utf-8',
        'Cache-Control': 'no-store',
        'Content-Security-Policy': mobile ? `${fallbackPolicy}; style-src 'sha256-wranGUIK445wzm9rUtH5B/2HYMXseB6ga+jddNsis+o='; script-src 'sha256-OYhlq6yIn/e7CoXolW4oX/aGoh1vPSo/fgpUFn40esU='` : fallbackPolicy
      } }
    );
  }));
});
