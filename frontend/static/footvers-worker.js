// Wake-ups are deliberately payload-free. Never render remote text, a friend's
// identity, a venue, a position, or a destination supplied by a sender.
self.addEventListener('push', event => {
  event.waitUntil(self.registration.showNotification('FootVers', {
    body:'Υπάρχει νέα δραστηριότητα. Άνοιξε το FootVers.',
    icon:'/footvers/icon-192.png',tag:'footvers-activity',renotify:false
  }));
});
self.addEventListener('notificationclick', event => {
  event.notification.close();
  // Both event types use one authenticated destination. Never inspect a push
  // payload or put a member, venue, or conversation identifier in this URL.
  const url=new URL('/app?tab=home&channel=community&view=activity',self.location.origin);
  event.waitUntil(self.clients.openWindow(url.href));
});
// FootVers owns this origin. Never store private screens, callback URLs or API content.
self.addEventListener('fetch', event => {
  if (event.request.method !== 'GET' || event.request.mode !== 'navigate') return;
  event.respondWith(fetch(event.request).catch(() => new Response(
    '<!doctype html><html lang="el"><meta charset="UTF-8"><meta name="viewport" content="width=device-width, initial-scale=1">' +
    '<title>FootVers</title><style>body{background:#080808;color:white;font:18px system-ui;display:grid;place-content:center;min-height:90vh;padding:1rem}a{color:#f6bb38;padding:1rem 0}</style>' +
    '<body><h1>FootVers</h1><p>Δεν υπάρχει σύνδεση στο διαδίκτυο.</p><a href="/app">Δοκίμασε ξανά</a></body></html>',
    {status:503,headers:{'Content-Type':'text/html; charset=utf-8','Cache-Control':'no-store',
      'Content-Security-Policy':"default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'"}}
  )));
});
