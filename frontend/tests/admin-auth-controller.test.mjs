import test from 'node:test';
import assert from 'node:assert/strict';
import { createAdminAuthController } from '../src/lib/admin/controller.ts';

const NOW = Date.parse('2026-10-31T20:00:00Z');
function session(patch = {}) {
  return { user: { id: '11111111-1111-4111-8111-111111111111', username: 'cms-fixture', name: 'Διαχειριστής δοκιμής',
    role: 'manager', permissions: ['news:*', 'teams:*'], organizations: [{ id: 'lefteria_fc', name: 'Lefteria FC' }], ...patch },
    expires_at: '2026-11-01T20:00:00Z' };
}

function setup(handler) {
  const requests = [];
  const controller = createAdminAuthController({ baseUrl: 'https://club.example', now: () => NOW, fetch: async request => {
    const item = { path: new URL(request.url).pathname, method: request.method, credentials: request.credentials,
      cache: request.cache, authorization: request.headers.get('Authorization'), origin: request.headers.get('Origin'),
      marker: request.headers.get('X-Lefteria-Admin'), contentType: request.headers.get('Content-Type'),
      body: request.body === null ? undefined : await request.clone().json() };
    requests.push(item);
    return handler(item, requests);
  } });
  return { controller, requests };
}

test('CMS login preserves the exact password and username and uses same-origin cookies with the CSRF contract', async () => {
  const { controller, requests } = setup(() => Response.json(session()));
  assert.equal(await controller.login(' Cms Name ', ' κωδικός '.repeat(15), 60), true);
  assert.deepEqual(requests, [{ path: '/api/admin/auth/login', method: 'POST', credentials: 'same-origin', cache: 'no-store',
    authorization: null, origin: null, marker: '1', contentType: 'application/json',
    body: { username: ' Cms Name ', password: ' κωδικός '.repeat(15), remember_days: 60, sms_capable: true } }]);
  assert.equal(controller.getState().status, 'authenticated');
  assert.equal('token' in controller.getState(), false);
});

test('CMS remember choices retain explicit null and each supported duration', async () => {
  for (const days of [null, 30, 60, 90]) {
    const { controller, requests } = setup(() => Response.json(session()));
    await controller.login('cms-fixture', 'fixture password', days);
    assert.equal(requests[0].body.remember_days, days);
  }
});

test('CMS me replaces current grants and exposes both assigned organizations without selecting a mobile context', async () => {
  const latest = session({ permissions: ['news:read'], organizations: [
    { id: 'lefteria_fc', name: 'Lefteria FC' }, { id: 'lefteria_fc_academy', name: 'Lefteria FC Academy' }] });
  const { controller, requests } = setup(({ method }) => Response.json(method === 'POST' ? session() : latest));
  await controller.login('cms-fixture', 'fixture password', null);
  assert.equal(await controller.bootstrap(), true);
  assert.deepEqual(controller.getState().session, latest);
  assert.equal(requests[1].credentials, 'same-origin');
  assert.equal(requests[1].authorization, null);
  assert.equal(requests[1].cache, 'no-store');
  assert.deepEqual(requests.map(request => request.path), ['/api/admin/auth/login', '/api/admin/auth/me']);
});

test('CMS me 401 clears identity, permissions, organizations and session expiry together', async () => {
  const { controller } = setup(({ method }) => method === 'POST' ? Response.json(session()) :
    Response.json({ detail: 'Session expired', code: 'not_authenticated' }, { status: 401 }));
  await controller.login('cms-fixture', 'fixture password', null);
  assert.equal(await controller.bootstrap(), false);
  assert.deepEqual(controller.getState(), { status: 'anonymous', session: null, busy: false, error: null, sessionGeneration: 2 });
});

test('CMS 2FA accounts fail closed and never call a provider or create a substitute challenge', async () => {
  const { controller, requests } = setup(() => Response.json({ detail: 'Provider private detail', code: 'two_factor_unavailable' }, { status: 403 }));
  assert.equal(await controller.login('cms-fixture', 'fixture password', null), false);
  assert.equal(controller.getState().status, 'anonymous');
  assert.equal(controller.getState().session, null);
  assert.match(controller.getState().error, /2FA/);
  assert.equal(controller.getState().error.includes('Provider private detail'), false);
  assert.equal(requests.length, 1);
});

test('CMS unknown roles and invalid session payloads never restore access', async () => {
  for (const data of [session({ role: 'admin' }), session({ role: 'toString' }), session({ organizations: [{ id: 'other', name: 'Other' }] }),
    { ...session(), expires_at: 'invalid' }, { ...session(), expires_at: '2026-10-31T19:00:00Z' }]) {
    const { controller } = setup(() => Response.json(data));
    assert.equal(await controller.bootstrap(), false);
    assert.equal(controller.getState().session, null);
    assert.notEqual(controller.getState().status, 'authenticated');
  }
});

test('CMS network failure hides previous private data without displaying exception or response details', async () => {
  const { controller } = setup(({ method }) => {
    if (method === 'POST') return Response.json(session());
    throw new TypeError('PRIVATE-provider-password');
  });
  await controller.login('cms-fixture', 'fixture password', null);
  assert.equal(await controller.bootstrap(), false);
  assert.equal(controller.getState().status, 'unavailable');
  assert.equal(controller.getState().session, null);
  assert.equal(controller.getState().error.includes('PRIVATE'), false);
});

test('CMS logout confirms revocation with JSON request headers and clears all state', async () => {
  const { controller, requests } = setup(({ path }) => path.endsWith('/logout') ? new Response(null, { status: 204 }) : Response.json(session()));
  await controller.bootstrap();
  assert.equal(await controller.logout(), true);
  assert.equal(controller.getState().status, 'anonymous');
  assert.equal(controller.getState().session, null);
  const request = requests.at(-1);
  assert.equal(request.path, '/api/admin/auth/logout');
  assert.equal(request.credentials, 'same-origin');
  assert.equal(request.marker, '1');
  assert.equal(request.contentType, 'application/json');
  assert.equal(request.authorization, null);
});

test('CMS logout failure is explicit and retry can confirm server logout', async () => {
  let fail = true;
  const { controller } = setup(({ path }) => {
    if (!path.endsWith('/logout')) return Response.json(session());
    return fail ? Response.json({ detail: 'private' }, { status: 503 }) : new Response(null, { status: 204 });
  });
  await controller.bootstrap();
  assert.equal(await controller.logout(), false);
  assert.equal(controller.getState().status, 'unavailable');
  assert.equal(controller.getState().session, null);
  assert.match(controller.getState().error, /αποσύνδεση/);
  fail = false;
  assert.equal(await controller.logout(), true);
  assert.equal(controller.getState().status, 'anonymous');
});

test('a delayed CMS me response cannot restore a logged-out session', async () => {
  let release;
  const pending = new Promise(resolve => { release = resolve; });
  const { controller } = setup(({ path }) => path.endsWith('/me') ? pending : new Response(null, { status: 204 }));
  const reading = controller.bootstrap();
  await controller.logout();
  release(Response.json(session()));
  await reading;
  assert.equal(controller.getState().status, 'anonymous');
  assert.equal(controller.getState().session, null);
});

test('CMS absolute expiry clears all identity state and disposed controllers ignore pending results', async () => {
  let time = NOW;
  const controller = createAdminAuthController({ baseUrl: 'https://club.example', now: () => time,
    fetch: async () => Response.json(session()) });
  await controller.bootstrap();
  time += 86_400_000;
  controller.expireIfNeeded();
  assert.equal(controller.getState().status, 'anonymous');
  assert.equal(controller.getState().session, null);
  controller.dispose();
  assert.equal(await controller.bootstrap(), false);
});

test('unchanged authenticated recheck never emits or remounts workspace and concurrent checks coalesce',async()=>{
  let release;
  const {controller,requests}=setup(({path})=>path.endsWith('/login')?Response.json(session()):new Promise(resolve=>{release=resolve;}));
  await controller.login('cms-fixture','password',null);
  const seen=[];const stop=controller.subscribe(value=>seen.push(value));
  const pending=controller.bootstrap();
  assert.equal(controller.getState().status,'authenticated');
  assert.equal(controller.getState().busy,false);
  assert.equal(await controller.bootstrap(),false);
  assert.equal(requests.length,2);
  release(Response.json(session()));
  assert.equal(await pending,true);
  assert.equal(seen.length,1);
  stop();
});
test('session generation follows observed renewal and authority changes, not unchanged background reads',async()=>{
  let next=session();
  const {controller}=setup(()=>Response.json(next));
  await controller.bootstrap();
  const original=controller.captureSessionGeneration();
  assert.ok(Number.isSafeInteger(original));assert.equal(controller.isSessionCurrent(original),true);
  await controller.bootstrap();
  assert.equal(controller.captureSessionGeneration(),original);
  next={...session(),expires_at:'2026-11-02T20:00:00Z'};
  await controller.bootstrap();
  const renewed=controller.captureSessionGeneration();
  assert.ok(renewed>original);assert.equal(controller.isSessionCurrent(original),false);
  next={...next,user:{...next.user,permissions:[]}};
  await controller.bootstrap();
  assert.equal(controller.isSessionCurrent(renewed),false);
  const granted=controller.captureSessionGeneration();
  controller.invalidateSession();
  assert.equal(controller.captureSessionGeneration(),null);assert.equal(controller.isSessionCurrent(granted),false);
});
test('explicit same-user login invalidates old generation even when the returned session DTO is identical',async()=>{
  const {controller}=setup(()=>Response.json(session()));
  await controller.bootstrap();const before=controller.captureSessionGeneration();
  const signingIn=controller.login('cms-fixture','fixture password',null);
  assert.equal(controller.isSessionCurrent(before),false);
  await signingIn;
  assert.notEqual(controller.captureSessionGeneration(),before);
  const renewed=controller.captureSessionGeneration();controller.dispose();
  assert.equal(controller.isSessionCurrent(renewed),false);
});
test('a session generation cannot authorize work after absolute expiry before the timer emits',async()=>{
  let time=NOW;
  const controller=createAdminAuthController({baseUrl:'https://fixture.invalid',now:()=>time,fetch:async()=>Response.json(session())});
  await controller.bootstrap();const generation=controller.captureSessionGeneration();
  time+=86_400_000;
  assert.equal(controller.isSessionCurrent(generation),false);assert.equal(controller.captureSessionGeneration(),null);
});
test('background recheck publishes changed grants once and clears access on denial',async()=>{
  let response=Response.json(session({permissions:['news:read']}));
  const {controller}=setup(({path})=>path.endsWith('/login')?Response.json(session()):response);
  await controller.login('cms-fixture','password',null);
  const seen=[];const stop=controller.subscribe(value=>seen.push(value));
  await controller.bootstrap();
  assert.equal(seen.length,2);
  assert.equal(seen[1].status,'authenticated');
  assert.deepEqual(seen[1].session.user.permissions,['news:read']);
  response=Response.json({}, {status:401});
  await controller.bootstrap();
  assert.equal(seen.length,3);
  assert.equal(seen[2].session,null);assert.equal(seen[2].status,'anonymous');
  stop();
});


test('opted-in technical staff login requires SMS before authentication and keeps challenge out of store',async()=>{
  const challenge='a'.repeat(43);
  const {controller,requests}=setup(({path,body})=>{
    if(path==='/api/admin/auth/login')return Response.json({challenge_token:challenge},{status:202});
    if(path==='/api/admin/auth/sms/verify'){
      assert.equal(body.challenge_token,challenge);
      return body.code==='123456'?Response.json(session({role:'coach'})):Response.json({code:'admin_sms_invalid'},{status:401});
    }
    throw Error('Unexpected request');
  });
  assert.equal(await controller.login('coach-fixture','fixture password',null),false);
  assert.equal(controller.getState().status,'sms');
  assert.equal(controller.getState().session,null);
  assert.equal(JSON.stringify(controller.getState()).includes(challenge),false);
  assert.equal(await controller.bootstrap(),false);
  assert.deepEqual(requests.map(request => request.path), ['/api/admin/auth/login']);
  assert.equal(requests[0].body.sms_capable, true);
  assert.equal(await controller.verifySms('000000'),false);
  assert.equal(controller.getState().status,'sms');
  assert.equal(await controller.verifySms('123456'),true);
  assert.equal(controller.getState().status,'authenticated');
  assert.equal(controller.getState().session.user.role,'coach');
  assert.equal(requests.at(-1).marker,'1');
  assert.equal(requests.at(-1).credentials,'same-origin');
  assert.equal(requests.at(-1).cache,'no-store');
});

test('SMS login offers conditional retry guidance only for temporary SMS unavailability', async () => {
  for (const [status, code, message] of [
    [503, 'admin_sms_unavailable', /SMS.*Αν ζητήσατε πρόσφατα κωδικό.*ένα λεπτό.*επικοινωνήστε με τον σύλλογο/],
    [503, 'admin_auth_unavailable', /υπηρεσία διαχείρισης/],
    [429, 'login_rate_limited', /Πολλές προσπάθειες/]
  ]) {
    const { controller, requests } = setup(() => Response.json({ code, detail: 'Private provider detail' }, { status }));
    assert.equal(await controller.login('coach-fixture', 'fixture password', null), false);
    const state = controller.getState();
    assert.equal(state.status, 'anonymous');
    assert.equal(state.session, null);
    assert.equal(state.busy, false);
    assert.match(state.error, message);
    assert.doesNotMatch(state.error, /Private provider detail/);
    assert.equal(await controller.verifySms('123456'), false);
    assert.deepEqual(requests.map(request => request.path), ['/api/admin/auth/login']);
  }
});

test('cancelled optional SMS login cannot redeem its pending token',async()=>{
  const {controller,requests}=setup(()=>Response.json({challenge_token:'b'.repeat(43)},{status:202}));
  await controller.login('staff-fixture','fixture password',null);
  controller.cancelSms();
  assert.equal(controller.getState().status,'anonymous');
  assert.equal(await controller.verifySms('123456'),false);
  assert.deepEqual(requests.map(request => request.path), ['/api/admin/auth/login']);
  assert.equal(requests[0].body.sms_capable, true);
});

test('legacy SMS refusal never replays the password', async () => {
  const { controller, requests } = setup(() => Response.json({ code: 'admin_sms_required' }, { status: 403 }));
  assert.equal(await controller.login('coach-fixture', 'fixture password', null), false);
  assert.equal(controller.getState().status, 'anonymous');
  assert.equal(requests.length, 1);
});
