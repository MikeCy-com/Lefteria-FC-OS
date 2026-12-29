import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'node:http';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

function hooks(origin) {
  return registerHooks({
    resolve(specifier, context, nextResolve) {
      if (specifier === '$app/state') return { url: 'data:text/javascript,' + encodeURIComponent('export const page={url:new URL("https://fixture.test/match/Recorded-ID")};'), shortCircuit: true };
      if (specifier === '$app/env/private') return { url: 'data:text/javascript,' + encodeURIComponent('export const INTERNAL_API_ORIGIN=' + JSON.stringify(origin)), shortCircuit: true };
      if (specifier.startsWith('.') && /\/src\/(?:lib|routes)\//.test(context.parentURL ?? '') && !/\.[a-z]+$/i.test(specifier)) {
        const candidate = new URL(specifier + '.ts', context.parentURL);
        if (existsSync(candidate)) return nextResolve(candidate.href, context);
      }
      return nextResolve(specifier, context);
    },
    load(url, context, nextLoad) {
      if (url.endsWith('.css')) return { format: 'module', source: 'export {};', shortCircuit: true };
      if (url.endsWith('.svelte')) {
        const filename = fileURLToPath(url);
        return { format: 'module', source: compile(readFileSync(filename, 'utf8'), { filename, generate: 'server' }).js.code, shortCircuit: true };
      }
      return nextLoad(url, context);
    }
  });
}

test('public match resolves both explicit organizations, preserves legacy IDs, distinguishes unavailable from unknown, and renders only recorded match information', async () => {
  const fixture = { id:'Recorded-ID',public_slug:'verified-match',organization_id:'lefteria_fc',home_team:'ΛΕΥΤΕΡΙΑ FC',away_team:'Recorded opponent',home_team_logo:null,away_team_logo:null,
    home_score:0,away_score:0,match_date:'2026-11-07',match_time:'15:00',venue:'Recorded ground',competition:'Recorded competition',status:'Completed',team_id:null,academy_group_id:null };
  const academyFixture = { ...fixture,id:'Academy-ID',public_slug:'verified-academy-match',organization_id:'lefteria_fc_academy',academy_group_id:'group',status:'Scheduled',home_score:null,away_score:null,match_time:null };
  const exact = { ...fixture, id:'exact--ID',public_slug:'verified-exact-match' };
  const fc = { organization_id:'lefteria_fc',club:null,teams:[],academy_groups:[],fixtures:[fixture,exact],news:[],fixture_clock:[{id:fixture.id,kickoff_at:'2026-11-07T13:00:00Z'}],time_zone:'Asia/Nicosia',generated_at:'2026-11-02T12:00:00Z' };
  const academy = { ...fc,organization_id:'lefteria_fc_academy',fixtures:[academyFixture],academy_groups:[{id:'group',organization_id:'lefteria_fc_academy',name:'U12'}],fixture_clock:[{id:academyFixture.id,kickoff_at:null}] };
  let unavailable = false;
  let wrongHydratedOwner = false;
  const requests = [];
  const server = createServer((request,response) => {
    // Synchronous SSR compilation can outlive an idle loopback socket under load.
    // Use a fresh connection per request without changing the loader's deadlines.
    response.setHeader('Connection','close');
    const url = new URL(request.url,'http://fixture.test');
    requests.push({ path:url.pathname,org:url.searchParams.get('organization_id'),selector:url.searchParams.get('selector'),cookie:request.headers.cookie,authorization:request.headers.authorization });
    response.setHeader('content-type','application/json');
    if(url.pathname==='/api/public/matches/lookup'){
      if(unavailable){response.statusCode=503;response.end('{}');return;}
      const selector=url.searchParams.get('selector');
      const row=new Map([
        ['Recorded-ID',fixture],['verified-match',fixture],['old-verified',fixture],
        ['leyteria-fc-vs-recorded-opponent--Recorded-ID',fixture],['exact--ID',exact],
        ['Academy-ID',academyFixture]
      ]).get(selector);
      if(!row){response.statusCode=404;response.end('{}');return;}
      response.end(JSON.stringify({fixture:row,kickoff_at:row.id===fixture.id?'2026-11-07T13:00:00Z':null}));return;
    }
    if(url.pathname==='/api/public/academy/navigation'){response.end(JSON.stringify({organization_id:academy.organization_id,academy_groups:[]}));return;}
    const selected=url.searchParams.get('organization_id')==='lefteria_fc_academy'?academy:fc;
    if(url.pathname==='/api/public/site'){
      response.end(JSON.stringify(wrongHydratedOwner?{...selected,organization_id:'lefteria_fc_academy'}:selected));return;
    }
    response.statusCode=404;response.end('{}');
  });
  // Synchronous page and fixture compilation can outlast the default idle
  // connection before the mobile lookup reuses it on a busy test worker.
  server.keepAliveTimeout = 60_000;
  await new Promise(resolve => server.listen(0,'127.0.0.1',resolve));
  const installed = hooks('http://127.0.0.1:' + server.address().port);
  try {
    const {loadPublicMatch} = await import('../src/lib/server/public-match.ts');
    const url = new URL('https://preview.test/match/Recorded-ID?upstream=https://evil.test');
    const data = await loadPublicMatch(url,'Recorded-ID');
    assert.equal(data.fixture.id,'Recorded-ID');
    assert.equal(data.organization,'lefteria_fc');
    assert.equal(data.kickoffAt,'2026-11-07T13:00:00Z');
    assert.deepEqual(requests.map(({path,org,selector})=>[path,org,selector]),
      [['/api/public/matches/lookup',null,'Recorded-ID'],['/api/public/site','lefteria_fc',null],['/api/public/academy/navigation',null,null]]);
    assert.ok(requests.every(row=>!row.cookie&&!row.authorization));
    assert.equal((await loadPublicMatch(url,'exact--ID')).fixture.id,'exact--ID');
    assert.equal((await loadPublicMatch(url,'leyteria-fc-vs-recorded-opponent--Recorded-ID')).fixture.id,'Recorded-ID');
    await assert.rejects(loadPublicMatch(url,'recorded-id'), error => error.status === 404);
    await assert.rejects(loadPublicMatch(url,'not-in-snapshot'), error => error.status === 404);
    await assert.rejects(loadPublicMatch(url,'x'.repeat(401)), error => error.status === 404);
    await assert.rejects(loadPublicMatch(url,'arbitrary--Recorded-ID'),error=>error.status===404);
    await assert.rejects(loadPublicMatch(new URL(url+'&organization_id=lefteria_fc_academy'),'Recorded-ID'),error=>error.status===404);
    wrongHydratedOwner=true;
    await assert.rejects(loadPublicMatch(url,'Recorded-ID'),error=>error.status===503);
    wrongHydratedOwner=false;
    const academyData = await loadPublicMatch(url,'Academy-ID');
    assert.equal(academyData.organization,'lefteria_fc_academy');
    const {default:Page} = await import('../src/routes/match/[id]/+page.svelte');
    const html = render(Page,{props:{data}}).body;
    assert.match(html,/Recorded opponent/);
    assert.match(html,/Recorded competition/);
    assert.match(html,/Recorded ground/);
    assert.match(html,/0 : 0/);
    assert.match(html,/15:00/);
    assert.match(html,/ΩΡΑ ΚΥΠΡΟΥ/);
    assert.match(html,/team\?tab=results/);
    assert.doesNotMatch(html,/parent_phone|medical|lineup|κατοχή|σουτ/i);
    const pending = render(Page,{props:{data:academyData}}).body;
    assert.match(pending,/U12/);
    assert.match(pending,/Η ώρα θα ανακοινωθεί/);
    assert.match(pending,/Δεν έχει καταχωριστεί σκορ/);
    assert.doesNotMatch(pending,/0 : 0/);
    assert.match(pending,/\/academy#academy-fixtures/);
    assert.doesNotMatch(pending,/data-testid="public-match-fan-entry"/);
    const firstTeam = {id:'first-team', organization_id:'lefteria_fc', level:'First Team', name:'ΛΕΥΤΕΡΙΑ FC'};
    const otherTeam = {...firstTeam, id:'other-team', level:'Reserves'};
    const site = {...fc, teams:[firstTeam, otherTeam]};
    function matchPage(changes) {
      return render(Page,{props:{data:{...data, site, fixture:{...fixture, team_id:firstTeam.id, ...changes}}}}).body;
    }
    const entryTitles = [
      ['Scheduled','Πρόβλεψη σκορ'], ['Live','Πρόβλεψη σκορ'],
      ['Half Time','Πρόβλεψη σκορ'], ['Completed','Παίκτης του αγώνα']
    ];
    for (const [status,title] of entryTitles) {
      const detail = matchPage({status});
      assert.match(detail, new RegExp('<h2[^>]*id="match-fan-title"[^>]*>'+title+'</h2>'));
      assert.match(detail, /href="\/app\?tab=matches&amp;match=verified-match"[^>]*data-testid="public-match-fan-entry"/);
      if (status === 'Live' || status === 'Half Time') assert.match(detail,/Οι προβλέψεις έκλεισαν/);
    }
    const hiddenEntries = [
      {status:'Postponed'}, {status:'Cancelled'}, {team_id:otherTeam.id}, {team_id:'unpublished'},
      {academy_group_id:'group'}, {competition:'Academy Cup'}, {public_slug:'invalid/link'}
    ];
    for (const changes of hiddenEntries) {
      assert.doesNotMatch(matchPage(changes),/data-testid="public-match-fan-entry"/,JSON.stringify(changes));
    }
    const {default:Fixtures} = await import('../src/lib/public/Fixtures.svelte');
    const rows = render(Fixtures,{props:{fixtures:[{...fixture,id:'opaque/id'}]}}).body;
    assert.match(rows,/href="\/match\/verified-match"/);
    assert.match(rows,/Λεπτομέρειες αγώνα/);
    const {loadMobilePublicContent}=await import('../src/lib/server/mobile-public-content.ts');
    const before=requests.length;
    for(const path of ['/app/match/Broken%ZZ','/app?tab=matches&match=verified-match&match=old-verified',
      '/app?tab=matches&match=verified-match&organization_id=lefteria_fc&organization_id=lefteria_fc_academy']){
      const result=await loadMobilePublicContent(new URL('https://preview.test'+path));
      assert.equal(result.kind,'football');
      assert.equal(result.selectedMatch,null);
    }
    assert.equal(requests.length,before,'malformed/duplicate app links may not start a match lookup');
    const mobile=await loadMobilePublicContent(new URL('https://preview.test/app/match/Recorded-ID'));
    assert.equal(mobile.selectedMatch.id,'Recorded-ID');
    const appRequests = requests.slice(before);
    assert.deepEqual(appRequests.map(({path,org,selector})=>[path,org,selector]), [
      ['/api/public/matches/lookup',null,'Recorded-ID'],
      ['/api/public/site','lefteria_fc',null]
    ]);
    assert.ok(appRequests.every(row=>!row.cookie&&!row.authorization));
    unavailable = true;
    await assert.rejects(loadPublicMatch(url,'not-in-snapshot'), error => error.status === 503);
    await assert.rejects(loadPublicMatch(url,'Recorded-ID'),error=>error.status===503);
  } finally {
    installed.deregister();
    await new Promise(resolve => server.close(resolve));
  }
});
