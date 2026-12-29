import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { existsSync } from 'node:fs';
import { createServer } from 'node:http';
import path from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { registerHooks } from 'node:module';

const origin = 'http://academy-cms.fixture.invalid:8080';
const academy = 'lefteria_fc_academy';
const club = 'lefteria_fc';
const pages = [
  ['registration','./academy/registration/+page.server.ts','canonical-academy-registration-lead','Συμπληρώστε τη φόρμα για να αιτηθείτε'],
  ['philosophy','./academy/philosophy/+page.server.ts','canonical-academy-philosophy-lead','Πιστεύουμε ότι κάθε νέος αθλητής'],
  ['groups','./academy/groups/+page.server.ts','canonical-academy-groups-lead','Γνώρισε τα τμήματά μας']
];
const lead = (owner, text, slug = 'canonical-academy-intro') => ({
  organization_id: owner,
  slug,
  published_at: '2026-11-15T08:00:00Z',
  page: {title:'Approved',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
    blocks:[{type:'paragraph',text,url:null}]}
});

registerHooks({
  resolve(specifier, context, nextResolve) {
    if (specifier === '$app/env/private' && /\/src\/lib\/server\//.test(context.parentURL ?? '')) {
      const fixture = 'export const INTERNAL_API_ORIGIN = ' + JSON.stringify(origin);
      return {url:'data:text/javascript,'+encodeURIComponent(fixture),shortCircuit:true};
    }
    if (specifier.startsWith('.') && /\/src\//.test(context.parentURL ?? '') && !/\.[a-z]+$/i.test(specifier)) {
      const candidate = new URL(specifier+'.ts', context.parentURL);
      if (existsSync(candidate)) return nextResolve(candidate.href, context);
    }
    return nextResolve(specifier, context);
  }
});

test('Academy SSR reuses one same-request CMS projection without sharing content or credentials', async (t) => {
  const { load: loadLayout } = await import('../src/routes/+layout.server.ts');
  const { load: loadAcademy } = await import('../src/routes/academy/+page.server.ts');
  const calls = [];
  let mode;
  t.mock.method(globalThis, 'fetch', async (input, init) => {
    const url = new URL(input instanceof Request ? input.url : input);
    const headers = new Headers(input instanceof Request ? input.headers : undefined);
    for (const [name,value] of new Headers(init?.headers)) headers.set(name,value);
    assert.equal(url.origin, origin);
    assert.equal(headers.get('accept'), 'application/json');
    assert.equal(headers.has('authorization'), false);
    assert.equal(headers.has('cookie'), false);
    assert.equal(init?.cache ?? input.cache, 'no-store');
    const owner = url.searchParams.get('organization_id');
    calls.push([url.pathname,owner]);
    switch (url.pathname) {
      case '/api/public/site': return Response.json({organization_id:owner,club:null,academy_groups:[]});
      case '/api/public/sections': return Response.json({organization_id:owner});
      case '/api/public/website/pages':
        if (owner === club) return Response.json([lead(club,'Never show this First Team lead')]);
        if (mode === 'unavailable') return new Response('Unavailable', {status:503});
        if (mode === 'wrong-owner') return Response.json([lead(club,'Never accept this unrelated Academy feed row')]);
        return Response.json([lead(academy,mode)]);
      default: throw Error('Unexpected public request: '+url.pathname);
    }
  });

  // App Router runs the two actual load functions together; parent() obtains
  // that same response for this navigation, not a module-global snapshot.
  for (const [scenario, expected] of [['Current lead','Current lead'],['Updated lead','Updated lead'],
    ['unavailable',null],['wrong-owner',null]]) {
    mode = scenario;
    calls.length = 0;
    const url = new URL('https://lefteriafc.cy/academy?organization_id=lefteria_fc');
    const request = new Request(url, {headers:{cookie:'fixture=synthetic',authorization:'Synthetic browser token'}});
    const layout = loadLayout({url,request});
    const page = await loadAcademy({url,request,parent:() => layout});
    assert.equal(page.editorialLead, expected, scenario);
    assert.equal(page.organization, academy);
    assert.equal(page.available, true);
    assert.equal(page.sectionsAvailable, true);
    assert.deepEqual(calls.map(parts=>parts.join(':')).sort(), [
      '/api/public/sections:'+academy, '/api/public/site:'+academy, '/api/public/site:'+club,
      '/api/public/website/pages:'+club, '/api/public/website/pages:'+academy
    ].sort(), 'one call per owner and projection on every independent request');
  }
});

function siblingFixture(url, mode) {
  const owner = url.searchParams.get('organization_id');
  const unavailable = () => new Response('Unavailable', {status:503});
  switch (url.pathname) {
    case '/api/public/academy/registration':
      if (mode === 'quotes-down') return unavailable();
      return Response.json([69,115,180,210,270].map((monthly_eur,index) => ({
        version:'fixture-'+index, players:index+1, monthly_eur,
        registration_fee_eur:24, kit_fee_eur:120, printing_fee_eur:12,
        registration_total_eur:24*(index+1), kit_total_eur:120*(index+1), printing_total_eur:12*(index+1),
        initial_total_eur:monthly_eur+156*(index+1),
        ...(mode === 'unexpected-quote-field' ? {private_note:'discard'} : {})
      })));
    case '/api/public/site':
      return mode === 'site-down' ? unavailable() : Response.json({organization_id:owner,club:null,academy_groups:[]});
    case '/api/public/sections':
      return mode === 'sections-down' ? unavailable() : Response.json({organization_id:owner,players:[],staff:[]});
    case '/api/public/website/pages':
      if (owner === club)
        return Response.json(pages.map(([name,,slug])=>lead(club,'First Team editor '+name,slug)));
      if (mode === 'cms-down') return unavailable();
      return Response.json(pages.map(([name,,slug])=>lead(mode === 'wrong-owner' ? club : academy,
        (mode === 'wrong-owner' ? 'Wrong organization' : mode === 'updated' ? 'Updated editorial' : 'Approved editorial')+' '+name,slug)));
    default: throw Error('Unexpected public request: '+url.pathname);
  }
}

function expectedSiblingCalls(name, duplicates = 0) {
  return [
    '/api/public/site:'+academy, ...(!duplicates ? ['/api/public/site:'+club] : []), '/api/public/website/pages:'+club,
    '/api/public/website/pages:'+academy,
    ...(name === 'groups' ? ['/api/public/sections:'+academy] : []),
    ...((name === 'registration' || name === 'groups') && !duplicates ? ['/api/public/academy/registration:null'] : []),
    ...Array(duplicates).fill('/api/public/website/pages:'+academy)
  ].sort();
}

test('Academy sibling SSR loaders reuse scoped parent copy and preserve Groups availability', async (t) => {
  const { load: loadLayout } = await import('../src/routes/+layout.server.ts');
  const routes = await Promise.all(pages.map(async ([name, module]) =>
    [name, (await import('../src/routes/'+module.slice(2))).load]));
  const calls = [];
  let mode;
  t.mock.method(globalThis, 'fetch', async (input, init) => {
    const url = new URL(input instanceof Request ? input.url : input);
    const headers = new Headers(input instanceof Request ? input.headers : undefined);
    for (const [name,value] of new Headers(init?.headers)) headers.set(name,value);
    assert.equal(url.origin, origin);
    assert.equal(headers.get('accept'), 'application/json');
    assert.equal(headers.has('authorization'), false);
    assert.equal(headers.has('cookie'), false);
    assert.equal(init?.cache ?? input.cache, 'no-store');
    calls.push(url.pathname+':'+url.searchParams.get('organization_id'));
    return siblingFixture(url, mode);
  });
  const load = async (name, loader) => {
    const url = new URL('https://lefteriafc.cy/academy/'+name+'?organization_id=lefteria_fc');
    const request = new Request(url, {headers:{cookie:'fixture=synthetic',authorization:'Synthetic browser token'}});
    const layout = loadLayout({url,request});
    const dependencies = [];
    const headers = [];
    try {
      return await loader({url, request, parent:() => layout,
        depends:key => dependencies.push(key), setHeaders:value => headers.push(value)});
    } finally {
      const pricing = name === 'registration' || name === 'groups';
      const football = name === 'philosophy' || name === 'groups';
      assert.deepEqual(dependencies.sort(), [
        ...(pricing ? ['academy:registration-pricing'] : []),
        ...(football ? ['public:football'] : [])
      ]);
      assert.deepEqual(headers, pricing ? [{'cache-control':'private, no-store'}] : []);
    }
  };
  for (const [name, loader] of routes) {
    for (const scenario of ['approved','updated','cms-down','wrong-owner',...(name === 'groups' ? ['sections-down','site-down'] : []),
      ...(name !== 'philosophy' ? ['quotes-down','unexpected-quote-field'] : [])]) {
      mode = scenario;
      calls.length = 0;
      if (scenario === 'site-down') {
        await assert.rejects(load(name, loader), (error) =>
          error.status === 503 && error.body.message === 'Τα τμήματα της ακαδημίας δεν είναι προσωρινά διαθέσιμα.');
      } else {
        const result = await load(name, loader);
        assert.equal(result.organization, academy);
        assert.equal(result.available, true);
        assert.equal(result.editorialLead, scenario === 'cms-down' || scenario === 'wrong-owner' ? null :
          (scenario === 'updated' ? 'Updated editorial ' : 'Approved editorial ')+name);
        if (name === 'registration' || name === 'groups') {
          if (['quotes-down','unexpected-quote-field'].includes(scenario)) assert.equal(result.quotes, null);
          else assert.equal(result.quotes[1].initial_total_eur, 427);
        }
        if (name === 'groups') assert.equal(result.sectionsAvailable, scenario !== 'sections-down');
      }
      assert.deepEqual(calls.sort(), expectedSiblingCalls(name), name+' '+scenario);
    }
  }
  calls.length = 0;
  for (const pathname of ['/app/login','/admin/login']) {
    assert.deepEqual(await loadLayout({url:new URL(pathname, 'https://lefteriafc.cy')}),
      {isFootVers:false,websitePages:{[club]:[],[academy]:[]}});
  }
  assert.deepEqual(calls, [], 'private layout must not read public CMS');
});

// Optional real adapter-node proof. Normal npm test verifies the loaders above;
// after build: ACADEMY_SSR_BUILD=build node --test tests/academy-ssr-cms-http.test.mjs
const compiledBuild = process.env.ACADEMY_SSR_BUILD;
test('Compiled Academy SSR removes exactly one upstream call per route', {
  skip: !compiledBuild, timeout: 30000
}, async () => {
  const baseline = process.env.ACADEMY_SSR_BASELINE === '1';
  const build = path.resolve(compiledBuild ?? '');
  let mode = 'approved';
  let child;
  let logs = '';
  const calls = [];
  const violations = [];
  const api = createServer(async (req, res) => {
    try {
      if (req.method !== 'GET' || req.headers.accept !== 'application/json' ||
          req.headers.cookie !== undefined || req.headers.authorization !== undefined)
        throw Error('Upstream request escaped the anonymous JSON read boundary');
      const url = new URL(req.url, 'http://127.0.0.1');
      calls.push(url.pathname+':'+url.searchParams.get('organization_id'));
      const response = siblingFixture(url, mode);
      res.writeHead(response.status, Object.fromEntries(response.headers));
      res.end(await response.text());
    } catch (error) {
      violations.push(error.message);
      res.writeHead(500).end();
    }
  });
  const reserve = createServer();
  try {
    api.listen(0, '127.0.0.1');
    await once(api, 'listening');
    reserve.listen(0, '127.0.0.1');
    await once(reserve, 'listening');
    const webPort = reserve.address().port;
    await new Promise((resolve,reject)=>reserve.close(error=>error ? reject(error) : resolve()));
    const web = 'http://127.0.0.1:'+webPort;
    child = spawn(process.execPath, [path.join(build,'index.js')], {
      stdio:['ignore','pipe','pipe'],
      env:{...process.env,NODE_ENV:'production',HOST:'127.0.0.1',PORT:String(webPort),ORIGIN:web,
        INTERNAL_API_ORIGIN:'http://127.0.0.1:'+api.address().port}
    });
    for (const stream of [child.stdout,child.stderr])
      stream.on('data',chunk=>{logs=(logs+chunk).slice(-2000);});
    const get = pathname => fetch(web+pathname,{headers:{cookie:'fixture=synthetic',authorization:'Synthetic browser token'},
      signal:AbortSignal.timeout(2500)});
    let started = false;
    for (let attempt=0; attempt<60 && child.exitCode===null; attempt++) {
      try { started=await get('/app/login').then(async response=>{await response.text();return response.ok;}); if(started) break; }
      catch { /* Wait for the loopback adapter. */ }
      await delay(100);
    }
    assert.ok(started, 'compiled adapter did not start: '+logs);
    assert.deepEqual(calls, [], 'private SSR made public upstream requests');
    for (const [name,,,fallback] of pages) {
      const scenarios = baseline ? ['approved'] :
        ['approved','updated','cms-down','wrong-owner',...(name === 'groups' ? ['sections-down','site-down'] : [])];
      for (const scenario of scenarios) {
        mode = scenario;
        calls.length = 0;
        const response = await get('/academy/'+name+'?organization_id=lefteria_fc');
        const html = (await response.text()).replace(/<script\b[^>]*>[\s\S]*?<\/script>/gi, '');
        assert.equal(response.status, scenario === 'site-down' ? 503 : 200, name+' '+scenario+' '+logs);
        if (scenario === 'site-down') assert.ok(html.includes('Φόρτωση ξανά'), 'Groups keeps its rendered recovery action');
        else {
          const content = scenario === 'cms-down' || scenario === 'wrong-owner' ? fallback :
            (scenario === 'updated' ? 'Updated editorial ' : 'Approved editorial ')+name;
          assert.ok(html.includes(content), name+' missing '+content);
          assert.ok(!html.includes('Wrong organization') && !html.includes('First Team editor'),
            'unrelated CMS editorial copy must not render');
          if (name === 'registration') {
            assert.ok(html.includes('<form '), 'native registration form must render');
            assert.match(html, /data-testid="player-first-name"/);
          }
        }
        assert.deepEqual(calls.sort(), expectedSiblingCalls(name, Number(baseline)), name+' '+scenario);
        if (scenario === 'approved') console.log((baseline ? 'Baseline' : 'Candidate')+' '+name+': '+calls.length+' upstream calls');
      }
    }
    assert.deepEqual(violations, []);
  } finally {
    if (reserve.listening) reserve.close();
    if (child?.pid && child.exitCode === null && child.signalCode === null) {
      const exited = once(child, 'exit');
      child.kill();
      await Promise.race([exited, delay(3000, undefined, {ref:false}).then(()=>child.kill('SIGKILL'))]);
    }
    if (api.listening) await new Promise((resolve,reject)=>api.close(error=>error ? reject(error) : resolve()));
  }
});
