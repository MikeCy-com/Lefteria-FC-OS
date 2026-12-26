import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { registerHooks } from 'node:module';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';
import { createMobileAuthController } from '../src/lib/mobile/controller.ts';
import { createMobileSessionStorage } from '../src/lib/mobile/session.ts';

const identityId = '11111111-1111-4111-8111-111111111111';
function user(role = 'parent') {
  return { id: identityId, phone: '+35799123456', role, name: 'Synthetic role',
    platform: 'Web/PWA', created_at: '2026-01-01T00:00:00Z', last_login: '2026-11-01T00:00:00Z',
    current_role_available: true, available_roles: [role, 'fan'] };
}
const family = {
  children: [
    { id: 'child-academy', name: 'Παιδί Άλφα', organization_id: 'lefteria_fc_academy',
      team_type: 'Academy', team_id: null, academy_group_ids: ['academy-group'] },
    { id: 'child-club', name: 'Παιδί Βήτα', organization_id: 'lefteria_fc',
      team_type: 'First Team', team_id: 'club-team', academy_group_ids: [] }
  ]
};

function setup(handler, role = 'parent') {
  const items = new Map([['mobile_token', role + '-test-token']]);
  const storage = createMobileSessionStorage({
    getItem: key => items.get(key) ?? null,
    setItem: (key, value) => items.set(key, value),
    removeItem: key => items.delete(key)
  });
  const calls = [];
  const controller = createMobileAuthController({
    baseUrl: 'https://club.example', storage,
    fetch: async (input, init) => {
      const request = new Request(input, init);
      const call = { path: new URL(request.url).pathname, method: request.method,
        authorization: request.headers.get('Authorization'), cache: request.cache };
      calls.push(call);
      return await handler(call);
    }
  });
  return { controller, calls, items };
}

test('only a current parent can load guardian-linked children through bearer API', async () => {
  const { controller, calls } = setup(({ path }) => {
    if (path === '/api/mobile/auth/me') return Response.json(user());
    if (path === '/api/mobile/family') return Response.json(family);
    throw Error('Unexpected API path ' + path);
  });
  await controller.bootstrap();
  assert.equal(controller.getState().familyStatus, 'idle');
  assert.equal(await controller.loadFamily(), true);
  assert.deepEqual(controller.getState().family, family);
  assert.equal(controller.getState().familyStatus, 'ready');
  assert.deepEqual(calls.at(-1), { path: '/api/mobile/family', method: 'GET',
    authorization: 'Bearer parent-test-token', cache: 'no-store' });
  controller.logout();
  assert.equal(controller.getState().family, null);
  assert.equal(controller.getState().familyStatus, 'idle');
  assert.equal(controller.getState().status, 'anonymous');
  for (const role of ['fan', 'coach', 'management', 'player']) {
    const other = setup(({ path }) => path === '/api/mobile/auth/me' ? Response.json(user(role))
      : (() => { throw Error('Private family endpoint accessed by nonparent'); })(), role);
    await other.controller.bootstrap();
    const count = other.calls.length;
    assert.equal(await other.controller.loadFamily(), false);
    assert.equal(other.calls.length, count);
    assert.equal(other.controller.getState().family, null);
  }
});

test('fresh revocation or failed response clears earlier private family details', async () => {
  let revoked = false;
  const { controller } = setup(({ path }) => {
    if (path === '/api/mobile/auth/me') return Response.json(user());
    if (path === '/api/mobile/family')
      return revoked ? Response.json({ detail: 'Current permission unavailable', code: 'role_unavailable' }, { status: 403 })
        : Response.json(family);
  });
  await controller.bootstrap();
  assert.equal(await controller.loadFamily(), true);
  revoked = true;
  assert.equal(await controller.loadFamily(), false);
  assert.equal(controller.getState().family, null);
  assert.equal(controller.getState().familyStatus, 'error');
  assert.ok(controller.getState().familyError);
});

test('malformed, cross-organization or duplicate records never populate the parent view', async () => {
  for (const bad of [
    { children: null }, { children: [{ ...family.children[0], organization_id: 'unknown' }] },
    { children: [{ ...family.children[0], academy_group_ids: null }] },
    { children: [{ ...family.children[0], name: '' }] },
    { children: [family.children[0], family.children[0]] }
  ]) {
    const { controller } = setup(({ path }) => path === '/api/mobile/auth/me'
      ? Response.json(user()) : Response.json(bad));
    await controller.bootstrap();
    assert.equal(await controller.loadFamily(), false);
    assert.equal(controller.getState().family, null);
    assert.equal(controller.getState().familyStatus, 'error');
  }
});

test('refreshing linked children clears cached permissions and ignores old list responses', async () => {
  const first = family.children[0];
  let children = [first];
  const active = {player_id:first.id, organization_id:first.organization_id};
  const guardian = {...active, id:identityId, kind:'guardian', status:'granted', expires_at:null, recipient_hint:'••••1234'};
  const oldActive = Promise.withResolvers();
  let delayActive = false;
  const {controller} = setup(({path}) => {
    if (path === '/api/mobile/auth/me') return Response.json(user());
    if (path === '/api/mobile/family') return Response.json({children});
    if (path.endsWith('/active-children')) return delayActive ? oldActive.promise : Response.json({items:[active]});
    if (path.endsWith('/guardian-permissions')) return Response.json({items:children.includes(first) ? [guardian] : []});
    throw Error('Unexpected path ' + path);
  });
  await controller.bootstrap();
  await controller.loadFamily();
  assert.equal(await controller.loadActiveFamilyDelegations(), true);
  assert.equal(await controller.loadGuardianPermissions(), true);
  delayActive = true;
  const pending = controller.loadActiveFamilyDelegations();
  children = [family.children[1]];
  assert.equal(await controller.loadFamily(), true);
  const state = controller.getState();
  assert.equal(state.activeFamilyDelegations, null);
  assert.equal(state.guardianPermissions, null);
  assert.equal(state.activeFamilyStatus, 'idle');
  assert.equal(state.guardianStatus, 'idle');
  oldActive.resolve(Response.json({items:[active]}));
  assert.equal(await pending, false);
  assert.equal(controller.getState().activeFamilyDelegations, null);
  assert.equal(await controller.loadGuardianPermissions(), true);
  assert.deepEqual(controller.getState().guardianPermissions, {items:[]});
});

test('late family response after logout cannot restore private children', async () => {
  const pending = Promise.withResolvers();
  const { controller } = setup(({ path }) => path === '/api/mobile/auth/me'
    ? Response.json(user()) : pending.promise);
  await controller.bootstrap();
  const loading = controller.loadFamily();
  assert.equal(controller.getState().familyStatus, 'loading');
  controller.logout();
  pending.resolve(Response.json(family));
  assert.equal(await loading, false);
  assert.equal(controller.getState().family, null);
  assert.equal(controller.getState().status, 'anonymous');
});

registerHooks({
  resolve(specifier, context, nextResolve) {
    if(specifier==='$app/state')return {url:'data:text/javascript,export const page={url:new URL("http://localhost/app")}',shortCircuit:true};
    if (specifier.endsWith('.css'))
      return {url:'data:text/javascript,export%20default%20%7B%7D',shortCircuit:true};
    return nextResolve(specifier, context);
  },
  load(url, context, nextLoad) {
    if (url.endsWith('.svelte')) {
      const path = fileURLToPath(url);
      return { format:'module', source:compile(readFileSync(path,'utf8'), {filename:path,generate:'server'}).js.code,
        shortCircuit:true };
    }
    return nextLoad(url,context);
  }
});

test('actual Svelte SSR differentiates empty, unavailable and role-scoped linked-children data', async () => {
  const { default: MobileFamily } = await import('../src/lib/mobile/components/MobileFamily.svelte');
  const props = {onLoad:() => true,onCalendar:() => {} ,busy:false,error:null};
  const loaded = render(MobileFamily, {props:{...props,family,status:'ready'}}).body;
  assert.match(loaded, /data-testid="mobile-family"/);
  assert.match(loaded, /data-testid="family-children"/);
  assert.match(loaded, /Παιδί Άλφα/);
  assert.match(loaded, /Παιδί Βήτα/);
  assert.match(loaded, /ΑΚΑΔΗΜΙΑ/);
  assert.match(loaded, /Οι οικογενειακές ρυθμίσεις δεν είναι ακόμη διαθέσιμες/);
  assert.doesNotMatch(loaded, /phone|birthday|medical_notes|guardian_email/);
  const empty = render(MobileFamily,{props:{...props,family:{children:[]},status:'ready'}}).body;
  assert.match(empty, /data-testid="family-empty"/);
  assert.doesNotMatch(empty, /Παιδί Άλφα/);
  const unavailable = render(MobileFamily,{props:{...props,family:null,status:'error',error:'Προσωρινά μη διαθέσιμο'}}).body;
  assert.match(unavailable, /data-testid="family-unavailable"/);
  assert.doesNotMatch(unavailable, /Παιδί Άλφα/);
});

test('child access summaries use only ready records for the same child and organization', async () => {
  const {default: MobileFamily} = await import('../src/lib/mobile/components/MobileFamily.svelte');
  const [first, second] = family.children;
  const record = {id:'pending-for-second', player_id:second.id, organization_id:second.organization_id,
    status:'pending', created_at:'2026-12-07T08:00:00Z', expires_at:'2026-12-10T12:00:00Z'};
  const props = {family, status:'ready', error:null, onLoad:()=>true, onCalendar:()=>{}, onLoadOutgoing:()=>true,
    activeStatus:'ready', activeDelegations:{items:[{player_id:first.id, organization_id:first.organization_id}]},
    outgoingStatus:'ready', outgoingInvitations:{items:[record]}};
  const html = render(MobileFamily,{props}).body;
  const cards = [...html.matchAll(/<article[^>]+data-testid="family-child"[^>]*>([\s\S]*?)<\/article>/g)].map(match=>match[1]);
  assert.equal(cards.length,2);
  assert.match(cards[0],/Ενεργή πρόσβαση παίκτη/);
  assert.doesNotMatch(cards[0],/Προβολή εκκρεμούς/);
  assert.doesNotMatch(cards[1],/Ενεργή πρόσβαση παίκτη/);
  const link = cards[1].match(/href="#([^"]+-pending-for-second)"/);
  assert.ok(link && html.includes('id="'+link[1]+'"'));
  const loading = render(MobileFamily,{props:{...props,activeStatus:'loading',outgoingStatus:'loading'}}).body;
  assert.doesNotMatch(loading,/Ενεργή πρόσβαση παίκτη|Προβολή εκκρεμούς/);
  const wrongOrg = render(MobileFamily,{props:{...props,activeDelegations:{items:[{player_id:first.id,organization_id:second.organization_id}]},
    outgoingInvitations:{items:[{...record,organization_id:first.organization_id}]}}}).body;
  assert.doesNotMatch(wrongOrg,/Ενεργή πρόσβαση παίκτη|Προβολή εκκρεμούς/);
});

test('family settings use one schedule link and a single action per verified permission', async () => {
  const {default: MobileFamily} = await import('../src/lib/mobile/components/MobileFamily.svelte');
  const [first, second] = family.children;
  const guardian = {id:'guardian-second', player_id:second.id, organization_id:second.organization_id,
    kind:'guardian', status:'granted', expires_at:null, recipient_hint:'••••1234'};
  const invitation = {id:'invite-second',player_id:second.id,organization_id:second.organization_id,
    status:'pending',created_at:'2026-12-07T08:00:00Z',expires_at:'2026-12-10T12:00:00Z'};
  const html = render(MobileFamily,{props:{
    settingsPage:true, parentName:'Γονέας', status:'ready', family, error:null, onLoad:()=>true, onCalendar:()=>{},
    activeStatus:'ready',activeDelegations:{items:[{player_id:first.id, organization_id:first.organization_id}]},
    outgoingStatus:'ready',outgoingInvitations:{items:[invitation]},
    guardianStatus:'ready',guardianPermissions:{items:[guardian,
      {...guardian,id:'wrong-organization',organization_id:first.organization_id,recipient_hint:'hidden-contact'}]},
    onCreatePermission:()=>true, onCancelOutgoing:()=>true, onRevokeDelegation:()=>true,
    onRevokeGuardianPermission:()=>true
  }}).body;
  for(const child of family.children) {
    assert.ok(html.includes('href="/app?tab=calendar&amp;player_id='+child.id+'"'));
  }
  assert.equal((html.match(/data-testid="family-revoke-start"/g) ?? []).length,1);
  assert.equal((html.match(/data-testid="family-cancel-start"/g) ?? []).length,1);
  assert.equal((html.match(/Διαγραφή άδειας/g) ?? []).length,1);
  assert.match(html,/••••1234/);
  assert.doesNotMatch(html,/hidden-contact/);
});
