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
// The installed worker can open this local guest view even if no document
// arrives. It has no scripts, club data, remote resources or automatic retry.
function guestHome() {
  return new Response(`<!doctype html>
<html lang="el"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>FootVers · Εκτός σύνδεσης</title>
<style>
  html{color-scheme:dark;background:#080808;color:white;font:1rem/1.5 system-ui,sans-serif;--accent:#83ff16}
  body{display:grid;place-items:center;min-height:100vh;min-height:100dvh;margin:0;text-align:center}
  main{width:min(88vw,26rem);padding:1.5rem 0}
  strong{font:italic 900 2rem system-ui;letter-spacing:-.05em}
  span{color:var(--accent)}
  h1{font-size:1.4rem;margin:1.25rem 0 .4rem}
  p{margin:0 auto 1.25rem;max-width:32ch;color:#ddd}
  a,label{display:inline-flex;align-items:center;justify-content:center;min-height:48px;cursor:pointer}
  a{background:var(--accent);color:black;font-weight:750;border-radius:.75rem;padding:0 1.25rem;text-decoration:none}
  input{accent-color:var(--accent);width:1.2rem;height:1.2rem;vertical-align:middle}
  a:focus-visible,input:focus-visible{outline:2px solid white;outline-offset:4px}
  .pitch{width:80%;aspect-ratio:105/68;margin:1.5rem auto .5rem;position:relative;
    background:linear-gradient(90deg,transparent 49.6%,white 49.6% 50.4%,transparent 50.4%),
      repeating-linear-gradient(90deg,#174c2b 0 10%,#1d5b32 10% 20%);
    border:2px solid white;box-shadow:0 0 0 7px #174c2b,0 0 32px #83ff1633;
    transform:perspective(540px) rotateX(46deg)}
  .pitch::before,.pitch::after{content:"";position:absolute;top:20%;bottom:20%;width:16%;border:2px solid white}
  .pitch::before{left:-2px}.pitch::after{right:-2px}
  .pitch i{position:absolute;top:50%;left:50%;transform:translate(-50%,-50%);width:17%;
    aspect-ratio:1;border:2px solid white;border-radius:50%}
  input:checked~.pitch{transform:none}
</style>
<body><main>
  <strong>Foot<span>Vers</span></strong>
  <h1>Λειτουργία επισκέπτη</h1>
  <p>Δεν υπάρχει σύνδεση με το FootVers. Μπορείς να δεις το γήπεδο όσο περιμένεις.</p>
  <a href="/app">Δοκίμασε ξανά</a>
  <div>
    <input id="angle" type="checkbox"> <label for="angle">Προβολή από ψηλά</label>
    <div class="pitch" aria-hidden="true"><i></i></div>
  </div>
</main></body></html>`, {status:503,headers:{
    'Content-Type':'text/html; charset=utf-8','Cache-Control':'no-store','Referrer-Policy':'no-referrer',
    'Content-Security-Policy':"default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'"
  }});
}

async function openHome(request) {
  const controller = new AbortController();
  const cancel = () => controller.abort();
  request.signal.addEventListener('abort', cancel, {once:true});
  let timer;
  try {
    const deadline = new Promise(resolve => {
      timer = setTimeout(() => {
        cancel();
        resolve(guestHome());
      }, 5000);
    });
    const network = fetch(request, {signal:controller.signal}).then(async response => {
      // Headers alone do not open the app. Bound the document body too,
      // keeping the original redirect, status, headers and response URL.
      if (response.body) await response.clone().arrayBuffer();
      return response;
    });
    return await Promise.race([network, deadline]);
  } catch {
    return guestHome();
  } finally {
    clearTimeout(timer);
    request.signal.removeEventListener('abort', cancel);
  }
}

// FootVers owns this origin. Never store private screens, callback URLs or API content.
self.addEventListener('fetch', event => {
  if (event.request.method !== 'GET' || event.request.mode !== 'navigate') return;
  const home = self.location.origin + '/app';
  if (event.request.url === home || event.request.url === home + '/') {
    event.respondWith(openHome(event.request));
    return;
  }
  event.respondWith(fetch(event.request).catch(() => new Response(
    '<!doctype html><html lang="el"><meta charset="UTF-8"><meta name="viewport" content="width=device-width, initial-scale=1">' +
    '<title>FootVers</title><style>body{background:#080808;color:white;font:18px system-ui;display:grid;place-content:center;min-height:90vh;padding:1rem}a{color:#f6bb38;padding:1rem 0}</style>' +
    '<body><h1>FootVers</h1><p>Δεν υπάρχει σύνδεση στο διαδίκτυο.</p><a href="/app">Δοκίμασε ξανά</a></body></html>',
    {status:503,headers:{'Content-Type':'text/html; charset=utf-8','Cache-Control':'no-store',
      'Content-Security-Policy':"default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'"}}
  )));
});
