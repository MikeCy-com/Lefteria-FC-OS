import assert from 'node:assert/strict';
import {mkdtemp,rm,writeFile} from 'node:fs/promises';
import {basename,join} from 'node:path';
import {fileURLToPath} from 'node:url';

// ADR 0008 retains the Svelte fan components as migration references. Only the
// isolated component page gets synthetic SvelteKit layout data. No app scripts,
// controller grants, client registration, admin pages or server routes change.
export async function useFanComponentFixture(page,origin) {
  const local=new URL(origin);
  assert.equal(local.hostname,'127.0.0.1');
  assert.equal(local.protocol,'http:');
  assert.equal(local.origin,origin);
  // SvelteKit may revalidate the root layout on same-document navigation.
  // Change only this field's devalue index. Other fields can share false.
  await page.route(url=>url.origin===origin&&url.pathname==='/app/__data.json',async route=>{
    if(route.request().method()!=='GET')return route.fallback();
    const response=await route.fetch({maxRedirects:0});
    assert.equal(response.status(),200);
    const payload=await response.json();
    const root=payload.nodes?.[0]?.data;
    if(Array.isArray(root)&&Object.hasOwn(root[0],'isFootVers')){
      assert.equal(root[root[0].isFootVers],false);
      root[0].isFootVers=root.push(true)-1;
      return route.fulfill({response,body:JSON.stringify(payload)});
    }
    await route.fulfill({response});
  });
  await page.route(url=>url.origin===origin&&url.pathname==='/app',async route=>{
    const request=route.request();
    if(request.resourceType()!=='document'||request.method()!=='GET')return route.fallback();
    const response=await route.fetch({maxRedirects:0});
    assert.equal(response.status(),200);
    const html=await response.text();
    const field=/("?\bisFootVers"?\s*:\s*)false\b/g;
    assert.equal([...html.matchAll(field)].length,1,'Expected the club layout to provide exactly one false presentation flag');
    await route.fulfill({response,body:html.replace(field,'$1true')});
  });
}

// The OS installs a navigation service worker on the first club or admin visit.
// Component contexts use serviceWorkers:'block' so all subsequent documents
// still reach the page-scoped fixture. Worker lifecycle checks run separately.
export async function openFanComponentHome(page,origin) {
  await useFanComponentFixture(page,origin);
  const response=await page.goto(origin+'/app?tab=home');
  assert.equal(response?.status(),200);
  assert.equal(response.fromServiceWorker(),false,'A worker intercepted the component document');
  const community=page.getByTestId('fan-social-home');
  await community.waitFor();
  return community;
}

// Keep paid slots and products subject to the same explicit per-owner policy
// as the public projection. The academy has no paid placements in these cases.
const rules={reels:5,stories:5,photos:5,events:5,products:5,fixtures:5,polls:5,
  freshness:5,variety:7,club_share:5,ad_gap:3,ads_enabled:true};
export const fanMix={
  asOf:Date.parse('2026-12-19T10:00:00Z'),
  scopes:{lefteria_fc:rules,lefteria_fc_academy:{...rules,ads_enabled:false}}
};

export function emptySocialRead(path) {
  switch(path){
    case '/api/mobile/fan-community/social/feed':
    case '/api/mobile/fan-community/social/feed-videos':
      return {items:[],next_offset:null};
    case '/api/mobile/fan-community/social/day':
    case '/api/mobile/fan-community/social/stories':
      return {items:[],next_offset:null,server_time:'2026-12-19T10:00:00Z'};
    case '/api/mobile/fan-community/social/advertisements':
      return {items:[],server_time:'2026-12-19T10:00:00Z',refresh_after_seconds:30};
    case '/api/mobile/fan-community/social/topics':
      return {tags:[]};
    case '/api/mobile/polls':
      return [];
  }
}

// The club layout deliberately supplies no FootVers context. Mount only the
// guest component in a temporary loopback test route, with no identity or API
// controller. Its links still open the real club article and sign-in routes.
export async function mountGuestReference() {
  const routes=fileURLToPath(new URL('../src/routes/',import.meta.url));
  const folder=await mkdtemp(join(routes,'guest-reference-'));
  const close=()=>rm(folder,{recursive:true,force:true});
  try {
    await writeFile(join(folder,'+page.server.js'),`import {loadMobilePublicContent} from '../../lib/server/mobile-public-content';
export async function load({url}) {
  const target=new URL(url);
  target.pathname='/app';
  const tab=target.searchParams.get('tab')==='matches'?'matches':'home';
  return {tab,publicView:tab==='matches'?await loadMobilePublicContent(target):{kind:'none'}};
}`);
    await writeFile(join(folder,'+page.svelte'),`<script>
  import {onMount,setContext} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import {FOOTVERS_CONTEXT} from '../../lib/mobile/footvers/client';
  import MobileGuestHome from '../../lib/mobile/components/MobileGuestHome.svelte';
  let {data}=$props();
  let ready=$state(false);
  onMount(()=>{ready=true;});
  setContext(FOOTVERS_CONTEXT,{club_name:'ΛΕΥΤΕΡΙΑ FC'});
  // Only the redundant canonical rewrite of this temporary URL would unmount
  // the guest component. Leave all user clicks and other destinations intact.
  beforeNavigate(({type,to,from,cancel})=>{
    const target=to?.url;
    const match=from?.url.searchParams.get('match');
    if(type==='goto' && data.tab==='matches' && match &&
      target?.pathname==='/app' && target.searchParams.get('tab')==='matches' &&
      target.searchParams.get('match')===match) cancel();
  });
</script>
<MobileGuestHome activeTab={data.tab} brand={null} publicView={data.publicView}>
  {#snippet footVersEntry()}{/snippet}
</MobileGuestHome>
{#if ready}<span hidden data-testid="guest-reference-ready"></span>{/if}`);
    return {path:'/'+basename(folder),close};
  } catch(error) {
    await close();
    throw error;
  }
}
