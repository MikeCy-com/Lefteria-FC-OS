import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { registerHooks } from 'node:module';

const origin = 'http://academy-cms.fixture.invalid:8080';
const academy = 'lefteria_fc_academy';
const club = 'lefteria_fc';
const lead = (owner, text) => ({
  organization_id: owner,
  slug: 'canonical-academy-intro',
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
      '/api/public/sections:'+academy, '/api/public/site:'+academy,
      '/api/public/website/pages:'+club, '/api/public/website/pages:'+academy
    ].sort(), 'one call per owner and projection on every independent request');
  }
});
