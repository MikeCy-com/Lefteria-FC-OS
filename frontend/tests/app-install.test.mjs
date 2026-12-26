import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import vm from 'node:vm';
import { createInstallController, isAppleMobile } from '../src/lib/mobile/app-install.ts';

function browser(options = {}) {
  const events = new EventTarget();
  const display = Object.assign(new EventTarget(), { matches: options.standalone ?? false });
  const registrations = [];
  Object.assign(events, {
    matchMedia: () => display, isSecureContext: options.secure ?? true,
    navigator: { userAgent: '', platform: '', maxTouchPoints: 0, ...options.navigator,
      serviceWorker: { register: async (...args) => { registrations.push(args); } } }
  });
  return { events, display, registrations };
}
function promptEvent(prompt = async () => {}, outcome = 'dismissed') {
  return Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
    prompt, userChoice: Promise.resolve({ outcome })
  });
}
function observe(controller) {
  let current; controller.subscribe(value => { current = value; });
  return () => current;
}

test('install calls the browser prompt in the original gesture and consumes it once', async () => {
  const controller = createInstallController(), state = observe(controller);
  const { events } = browser(); const stop = controller.start(events);
  let called = 0;
  const event = promptEvent(() => { called++; return Promise.resolve(); });
  events.dispatchEvent(event);
  assert.equal(event.defaultPrevented, true); assert.equal(state().available, true);
  const pending = controller.install();
  assert.equal(called, 1); assert.equal(state().busy, true);
  assert.equal(await controller.install(), 'busy');
  assert.equal(await pending, 'prompted'); assert.equal(state().installed, false);
  assert.equal(await controller.install(), 'help'); assert.equal(called, 1);
  events.dispatchEvent(promptEvent()); assert.equal(state().available, true);
  stop();
});

test('accepted prompt waits for actual installation; appinstalled removes the old prompt', async () => {
  const controller = createInstallController(), state = observe(controller);
  const { events } = browser(); controller.start(events);
  events.dispatchEvent(promptEvent(async () => {}, 'accepted'));
  assert.equal(await controller.install(), 'prompted'); assert.equal(state().installed, false);
  events.dispatchEvent(new Event('appinstalled'));
  assert.equal(state().installed, true); assert.equal(state().available, false);
  assert.equal(await controller.install(), 'installed');
});

test('unsupported and rejected prompts provide guidance without redirecting or retrying', async () => {
  const controller = createInstallController(), state = observe(controller);
  const { events } = browser(); controller.start(events);
  assert.equal(await controller.install(), 'help');
  events.dispatchEvent(promptEvent(async () => { throw new Error('not permitted'); }));
  assert.equal(await controller.install(), 'help'); assert.equal(state().busy, false);
  assert.equal(state().available, false);
});

test('iPhone, iPad desktop UA and standalone modes select the correct install state', () => {
  assert.equal(isAppleMobile('iPhone', 'iPhone', 1), true);
  assert.equal(isAppleMobile('Macintosh', 'MacIntel', 5), true);
  assert.equal(isAppleMobile('Macintosh', 'MacIntel', 0), false);
  assert.equal(isAppleMobile('Android', 'Linux', 5), false);
  const controller = createInstallController(), state = observe(controller);
  const { events, display } = browser({ navigator: { userAgent: 'iPhone', standalone: true } });
  controller.start(events); assert.equal(state().installed, true); assert.equal(state().ios, true);
  events.navigator.standalone = false;
  display.dispatchEvent(new Event('change')); assert.equal(state().installed, false);
  display.matches = true; display.dispatchEvent(new Event('change')); assert.equal(state().installed, true);
});

test('install worker registration preserves push scope and cleanup removes prompt listeners', () => {
  const controller = createInstallController(), state = observe(controller);
  const { events, registrations } = browser(); const stop = controller.start(events);
  assert.deepEqual(registrations, [['/app-service-worker.js', { scope: '/', updateViaCache: 'none' }]]);
  stop(); events.dispatchEvent(promptEvent()); assert.equal(state().available, false);
  const insecure = browser({ secure: false }); controller.start(insecure.events);
  assert.equal(insecure.registrations.length, 0);
});

test('navigation worker never intercepts API requests and returns a noncached generic offline page', async () => {
  let handler, requests = 0, response;
  const source = readFileSync(new URL('../static/app-service-worker.js', import.meta.url), 'utf8');
  vm.runInNewContext(source, {
    self: { addEventListener: (name, fn) => { assert.equal(name, 'fetch'); handler = fn; } },
    fetch: async () => { requests++; throw new Error('offline'); }, Response, URL
  });
  handler({ request: { mode: 'cors', url: 'https://example.test/api/mobile/profile' },
    respondWith: () => assert.fail('API fetch was intercepted') });
  handler({request:{mode:'navigate',method:'POST'},respondWith:()=>assert.fail('Must not replay a submitted form')});
  assert.equal(requests, 0);
  handler({ request: { mode: 'navigate', method:'GET', url: 'https://example.test/academy' }, respondWith: value => { response = value; } });
  const offline = await response;
  assert.equal(offline.status, 503); assert.equal(offline.headers.get('Cache-Control'), 'no-store');
  assert.match(await offline.text(), /Δεν υπάρχει σύνδεση/);
  assert.doesNotMatch(offline.headers.get('Content-Security-Policy'), /style-src/);
  for (const appPath of ['/app', '/app/login', '/app?tab=family']) {
    handler({ request: { mode: 'navigate', method:'GET', url: 'https://example.test' + appPath }, respondWith: value => { response = value; } });
    const mobileOffline = await response;
    const html = await mobileOffline.text();
    assert.equal(mobileOffline.status, 503);
    assert.equal(mobileOffline.headers.get('Cache-Control'), 'no-store');
    assert.match(html, /Είσαι εκτός σύνδεσης/);
    assert.match(html, /href="">Δοκίμασε ξανά/);
    const [, style] = html.match(/<style>(.*?)<\/style>/);
    const digest = createHash('sha256').update(style).digest('base64');
    const [, script] = html.match(/<script>([\s\S]*?)<\/script>/);
    const scriptDigest = createHash('sha256').update(script).digest('base64');
    const connection = new EventTarget();
    const link=new EventTarget();
    let retries=0;
    vm.runInNewContext(script,{window:connection,document:{querySelector:()=>link},location:{reload(){retries++;}}});
    assert.equal(retries,0);
    connection.dispatchEvent(new Event('online'));
    connection.dispatchEvent(new Event('online'));
    assert.equal(retries,1);
    assert.equal(link.dispatchEvent(new Event('click',{cancelable:true})),false);
    assert.equal(retries,2);
    assert.equal(mobileOffline.headers.get('Content-Security-Policy'),
      `default-src 'none'; base-uri 'none'; frame-ancestors 'none'; style-src 'sha256-${digest}'; script-src 'sha256-${scriptDigest}'`);
    assert.doesNotMatch(html, /token|tab=family/);
  }
  assert.doesNotMatch(source, /caches\.|localStorage|sessionStorage|pushManager/);
});

test('installed OS manifest is distinct from original app and has valid PWA icon sizes', () => {
  const manifest = JSON.parse(readFileSync(new URL('../static/manifest.webmanifest', import.meta.url)));
  assert.equal(manifest.start_url, '/app');
  assert.equal(manifest.scope, '/');
  assert.equal(manifest.id, '/lefteria-fc-os');
  assert.equal(manifest.display, 'standalone');
  assert.equal(manifest.name, 'ΛΕΥΤΕΡΙΑ FC · Επίσημη Εφαρμογή');
  assert.equal(manifest.short_name, 'ΛΕΥΤΕΡΙΑ FC');
  assert.equal(manifest.description, 'Η επίσημη εφαρμογή ΛΕΥΤΕΡΙΑ FC για αθλητές, γονείς, προπονητές και φιλάθλους');
  const asset = path => readFileSync(new URL('../static/' + path, import.meta.url));
  const pos = JSON.parse(asset('pos.webmanifest'));
  const iconPath = (size, app) => app.icons.find(icon => icon.sizes === size+'x'+size)?.src;
  for (const size of [192,512]) {
    const crest = asset('os/crest-'+size+'.png');
    const revision = createHash('sha256').update(crest).digest('hex').slice(0,8);
    assert.deepEqual([crest.readUInt32BE(16),crest.readUInt32BE(20)],[size,size]);
    assert.deepEqual(asset('os/icon-'+size+'.png'),crest,'old bookmarks must also serve the crest');
    for (const app of [manifest,pos]) assert.equal(iconPath(size,app),'/os/crest-'+size+'.png?v='+revision);
  }
  const svg = asset('club/app-icon.svg');
  assert.deepEqual(asset('mobile/club-logo.png'),asset('club/logo512.png'),
    'the launch and recovery paths must use the exact same official crest');
  assert.deepEqual(asset('os/app-icon.svg'),svg);
  assert.deepEqual(Buffer.from(svg.toString().match(/base64,([^"]+)/)[1],'base64'),asset('club/logo512.png'));
  const shell=readFileSync(new URL('../src/app.html',import.meta.url),'utf8');
  assert.ok(shell.includes('rel="apple-touch-icon" sizes="192x192" href="'+iconPath(192,manifest)+'"'));
  const component = readFileSync(new URL('../src/lib/public/AppInstallButton.svelte', import.meta.url), 'utf8');
  assert.match(component, /Εγκατάσταση επίσημης εφαρμογής/);
  assert.doesNotMatch(component, /Εγκατάσταση επίσημης εφαρμογής OS|εφαρμογή (?:Λευτεριά|Lefteria) FC OS/);
  assert.match(component, /<dialog[^>]*aria-labelledby=\{titleId\}[^>]*aria-describedby=\{descriptionId\}/);
  assert.match(component, /<h2 id=\{titleId\}/);
  assert.match(component, /<p id=\{descriptionId\}/);
  assert.match(component, /Προσθήκη στην οθόνη Αφετηρίας/);
  assert.ok(component.includes('lockPageScroll(document)'));
  assert.ok(component.includes('void installCurrentSite()'));
  assert.equal(component.includes('api/app/android'), false);
  assert.doesNotMatch(component, /official-android-apk|emergentagent/);
  const mobileLogin = readFileSync(new URL('../src/routes/app/login/+page.svelte', import.meta.url), 'utf8');
  const mobileApp = readFileSync(new URL('../src/routes/app/[...path]/+page.svelte', import.meta.url), 'utf8');
  assert.match(mobileLogin,/data-testid="mobile-login-os-install"/);
  assert.match(mobileApp,/data-testid="mobile-more-os-install"/);
});

test('Android uses native OS PWA prompt while iOS and desktop retain their own install flow', () => {
  const controller = createInstallController(), state = observe(controller);
  const android = browser({ navigator:{userAgent:'Mozilla/5.0 (Linux; Android 15)'} });
  const stop = controller.start(android.events);
  assert.equal(state().android, true); assert.equal(state().ios, false);
  stop();
  controller.start(browser({navigator:{userAgent:'iPhone'}}).events);
  assert.equal(state().android, false); assert.equal(state().ios, true);
});
