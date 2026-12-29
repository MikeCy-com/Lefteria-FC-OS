import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { once } from 'node:events';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';
import { FOOTVERS_CONTEXT } from '../src/lib/mobile/footvers/client.ts';

const club = 'lefteria_fc';
const academy = 'lefteria_fc_academy';
const team = { id: 'first', name: 'Λευτεριά FC', level: 'First Team', organization_id: club };
const result = {
  id: 'played', public_slug: 'played-fixture', organization_id: club, team_id: team.id, academy_group_id: null,
  match_date: '2026-10-25', match_time: '16:00', home_team: team.name, away_team: 'Recorded opponent',
  home_team_logo: null, away_team_logo: null, home_score: 0, away_score: 0, status: 'Completed',
  competition: 'League', venue: 'Recorded pitch'
};
const scheduled = {
  ...result, id: 'scheduled', public_slug: 'scheduled-fixture', away_team: 'Next opponent',
  status: 'Scheduled', home_score: null, away_score: null
};
const junior = {
  ...scheduled, id: 'junior', public_slug: 'junior-fixture', organization_id: academy,
  team_id: null, academy_group_id: 'group', away_team: 'Junior opponent'
};
const fixtures = [result, scheduled, junior];

function install(origin) {
  return registerHooks({
    resolve(specifier, context, next) {
      if (specifier === '$app/state')
        return { url: 'data:text/javascript,export const page={url:new URL("https://fixture.test/app")}', shortCircuit: true };
      if (specifier === '$app/navigation')
        return { url: 'data:text/javascript,export function invalidate(){throw Error("Unexpected SSR invalidation")}', shortCircuit: true };
      if (specifier === '$app/env/private') {
        return { url: 'data:text/javascript,' + encodeURIComponent('export const INTERNAL_API_ORIGIN=' + JSON.stringify(origin)), shortCircuit: true };
      }
      if (specifier.startsWith('.') && context.parentURL?.startsWith('file:') && !/\.[a-z0-9]+$/i.test(specifier)) {
        const path = new URL(specifier + '.ts', context.parentURL);
        if (existsSync(path)) return next(path.href, context);
      }
      return next(specifier, context);
    },
    load(url, context, next) {
      if (url.endsWith('.css')) return { format: 'module', source: 'export {};', shortCircuit: true };
      if (!url.endsWith('.svelte')) return next(url, context);
      const filename = fileURLToPath(url);
      const compiled = compile(readFileSync(filename, 'utf8'), { filename, generate: 'server' });
      return { format: 'module', source: compiled.js.code, shortCircuit: true };
    }
  });
}

test('public football workspace and club screens resolve only published guest destinations', async t => {
  const unexpected = [];
  const publicReads = [];
  const kickoff_at='2026-10-25T14:00:00Z';
  let generated_at='2026-10-25T12:00:00Z';
  let unavailable = false;
  let sectionsUnavailable = false;
  let directoryUnavailable = false;
  let withdrawn = false;
  let newsOwners = [];
  const publishedTeams=[team];
  const server = createServer((request, response) => {
    const url = new URL(request.url, 'http://fixture.invalid');
    const owner = url.searchParams.get('organization_id');
    publicReads.push([url.pathname,owner,url.searchParams.get('projection')]);
    if (request.method !== 'GET' || request.headers.cookie || request.headers.authorization ||
      !url.pathname.startsWith('/api/public/')) unexpected.push(url.pathname);
    const send = (payload, status = 200) => {
      response.writeHead(status, { 'content-type': 'application/json' });
      response.end(JSON.stringify(payload));
    };
    if (url.pathname === '/api/public/matches/lookup') {
      if (withdrawn) return send({}, 404);
      const fixture = fixtures.find(row => row.public_slug === url.searchParams.get('selector'));
      return fixture ? send({ fixture, kickoff_at }) : send({}, 404);
    }
    if (url.pathname === '/api/public/site') {
      return unavailable ? send({}, 503) : send({ organization_id: owner, club: null, fixtures, teams: publishedTeams, academy_groups: [],
        generated_at,time_zone:'Asia/Nicosia',fixture_clock: fixtures.map(({id})=>({id,kickoff_at})) });
    }
    if (url.pathname === '/api/public/news') {
      const items = newsOwners.map((organization_id, index) => ({
        id: 'item-' + index, organization_id, title: 'Published item ' + index, content: 'Story',
        category: 'News', created_at: '2026-10-25T10:00:00Z', public_slug: 'story-' + index
      }));
      return send({ items, total: items.length, offset: 0, limit: 12 });
    }
    if (url.pathname === '/api/public/sections') {
      if (sectionsUnavailable) return send({}, 503);
      if (url.searchParams.get('projection') === 'fixtures') {
        if (directoryUnavailable || unavailable) return send({}, 503);
        return send({
          organization_id: owner, generated_at, time_zone: 'Asia/Nicosia',
          modules: [{ id: 'fixture', organization_id: owner, status: 'ready', quarantined_count: 0 }],
          fixtures: fixtures.filter(row => row.organization_id === owner).map(row => ({
            ...row, kickoff_at, team_type: owner === academy ? 'Academy' : 'First Team'
          }))
        });
      }
      const row = { id: 'rank', organization_id: club, team_name: 'Recorded team', competition: 'League',
        played: 12, won: 8, drawn: 2, lost: 2, points: 26 };
      const player = { id: 'member', organization_id: club, name: 'Recorded player', number: 7, position: 'Μέσος' };
      return send({
        organization_id: owner, staff: [],
        standings: [row, { ...row, id: 'foreign-rank', organization_id: academy, team_name: 'Foreign team' }],
        players: [player, { ...player, id: 'foreign-member', organization_id: academy, name: 'Foreign player' }]
      });
    }
    send({}, 404);
  });
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  const hooks = install('http://127.0.0.1:' + server.address().port);
  try {
    const { loadMobilePublicContent } = await import('../src/lib/server/mobile-public-content.ts');
    const { default: Screen } = await import('../src/lib/mobile/components/MobilePublicContent.svelte');
    const { page } = await import('$app/state');
    const client = {
      client_id: 'ios', club_id: club, club_name: team.name, public_organizations: [club,academy],
      issuer_origin: 'https://fixture.invalid', redirect_uri: 'https://fixture.invalid/callback'
    };
    async function guest(tab, query = '') {
      page.url = new URL('https://fixture.invalid/app?tab=' + tab + query);
      const view = await loadMobilePublicContent(page.url);
      const props = { tab, view, guest: true };
      const html = render(Screen, { props }).body;
      const footVersHtml = render(Screen, { props, context: new Map([[FOOTVERS_CONTEXT,client]]) }).body;
      assert.doesNotMatch(html, /guest-match-sign-in|fan-match-mvp|fan-predictions/);
      return { view, html, footVersHtml };
    }

    await t.test('results include completed scoreless fixtures and exclude scheduled or foreign rows', async () => {
      const { html } = await guest('matches');
      assert.match(html, /Recorded opponent/);
      assert.match(html, /0\s*–\s*0/);
      assert.doesNotMatch(html, /Next opponent|Junior opponent/);
      const upcoming = await guest('fixtures');
      assert.match(upcoming.html, /Next opponent/);
      assert.doesNotMatch(upcoming.html, /Recorded opponent|Junior opponent/);
    });

    await t.test('owner switch keeps the active section and the server projects only its clock rows', async () => {
      for (const tab of ['matches','fixtures']) {
        for (const owner of [club,academy]) {
          const before=publicReads.length;
          const {html,view}=await guest(tab,'&organization_id='+owner);
          assert.deepEqual(publicReads.slice(before),[['/api/public/sections',owner,'fixtures']]);
          assert.equal(view.fixturePage.complete,true);
          const nav=html.match(/<nav[^>]*aria-label="Ποδόσφαιρο ανά τμήμα"[^>]*>([\s\S]*?)<\/nav>/)?.[1];
          assert.ok(nav?.includes('href="/app?tab='+tab+'"'));
          assert.ok(nav.includes('href="/app?tab='+tab+'&amp;organization_id='+academy+'"'));
          assert.equal(nav.match(/aria-current="true"/g)?.length,1);
          const expected = fixtures.filter(row => row.organization_id === owner &&
            (row.status === 'Completed') === (tab === 'matches'));
          assert.deepEqual(view.kickoffs,expected.map(row=>({id:row.id,kickoff_at})));
        }
      }
    });

    await t.test('a failed directory uses only the requested owner and tab from the partial site window',async()=>{
      directoryUnavailable = true;
      try {
        const before = publicReads.length;
        const {html,view} = await guest('fixtures','&organization_id='+academy);
        assert.deepEqual(publicReads.slice(before),[
          ['/api/public/sections',academy,'fixtures'],['/api/public/site',academy,null]
        ]);
        assert.equal(view.fixturePage.complete,false);
        assert.deepEqual(view.kickoffs,[{id:junior.id,kickoff_at}]);
        assert.match(html,/Junior opponent/);
        assert.doesNotMatch(html,/Recorded opponent|Next opponent/);
      } finally { directoryUnavailable = false; }
    });

    await t.test('club scope is labelled for all its published teams, including a second club side',async()=>{
      const reserve={...team,id:'reserve',level:'Reserves'};
      publishedTeams.push(reserve);
      fixtures.push({...result,id:'second',team_id:reserve.id,public_slug:'second-game',away_team:'Reserve opponent'});
      try {
        const {html}=await guest('matches');
        const nav=html.match(/<nav[^>]*aria-label="Ποδόσφαιρο ανά τμήμα"[^>]*>([\s\S]*?)<\/nav>/)?.[1];
        assert.match(nav,/ΛΕΥΤΕΡΙΑ FC/);
        assert.doesNotMatch(nav,/Πρώτη ομάδα/);
        assert.match(html,/Recorded opponent/);
        assert.match(html,/Reserve opponent/);
        assert.doesNotMatch((await guest('matches','&organization_id='+academy)).html,/Reserve opponent/);
      } finally {fixtures.pop();publishedTeams.pop();}
    });

    await t.test('scheduled placeholders, clock loss and elapsed games cannot advertise a prediction', async () => {
      const initial=generated_at;
      try {
        scheduled.home_score=scheduled.away_score=0;
        for(const [stamp,label] of [[initial,'Προσεχής αγώνας'],[kickoff_at,'Αναμένεται ενημέρωση'],[null,'Προγραμματισμένος']]){
          generated_at=stamp;
          const detail=await guest('matches','&match='+scheduled.public_slug);
          const list=await guest('fixtures');
          for(const page of [detail,list]){
            assert.ok(page.html.includes(label));
            assert.doesNotMatch(page.html,/0\s*–\s*0/);
          }
          assert.equal(detail.footVersHtml.includes('guest-match-sign-in'),stamp===initial);
          assert.doesNotMatch(list.footVersHtml,/guest-match-sign-in/);
          assert.equal(detail.view.memberEntry,'prediction');
        }
      } finally {
        generated_at=initial;
        scheduled.home_score=scheduled.away_score=null;
      }
    });

    await t.test('unavailable news returns to the selected page and retry stays on the exact story',async()=>{
      for (const all of [true,false]){
        const query='&article=missing&organization_id='+academy+'&page=4'+(all?'&list_scope=all':'');
        const {html,view}=await guest('news',query);
        const back='/app?tab=news'+(all?'':'&amp;organization_id='+academy)+'&amp;page=4';
        assert.ok(html.includes('data-testid="news-return" href="'+back+'"'));
        assert.equal(view.retryHref,'/app?tab=news'+query);
      }
    });

    await t.test('only a valid missing match may be retried in its original scope',async()=>{
      const scope='&organization_id='+academy;
      const {html}=await guest('matches','&match=removed'+scope);
      assert.match(html,/public-match-retry/);
      const scopedClub=await guest('matches','&match=removed&organization_id='+club);
      assert.ok(scopedClub.html.includes('/app?tab=matches&amp;match=removed&amp;organization_id='+club+'"'));
      assert.ok(html.includes('/app?tab=matches&amp;match=removed&amp;organization_id='+academy));
      for(const query of ['&match=removed&match=other','&match=bad%2Fpath','&match=removed&organization_id=unknown',
        '&match=played-fixture'+scope,'&match=removed'+scope+scope]){
        const missing = await guest('matches',query);
        assert.equal(missing.view.selectedMatch,null);
        for (const body of [missing.html,missing.footVersHtml]) {
          assert.doesNotMatch(body,/public-match-retry|guest-match-sign-in|(?:\?|&(?:amp;)?)match=/);
          const back = body.match(/href="([^"]+)"[^>]*data-testid="public-match-back"/)?.[1];
          const scoped = query === '&match=played-fixture'+scope;
          assert.equal(back,'/app?tab=fixtures'+(scoped?'&amp;organization_id='+academy:''));
        }
      }
    });

    await t.test('verified first-team actions send only FootVers guests to the exact match, with no private controls', async () => {
      for (const [fixture, expected] of [[result, 'mvp'], [scheduled, 'prediction']]) {
        const { html, view, footVersHtml } = await guest('matches', '&match=' + fixture.public_slug);
        const active = fixture === result ? 'matches' : 'fixtures';
        const nav = html.match(/<nav[^>]*aria-label="Ποδόσφαιρο"[^>]*>([\s\S]*?)<\/nav>/)?.[1];
        const links = nav?.match(/<a\b[^>]*>/g) ?? [];
        const selected = links.filter(link => link.includes('aria-current="page"'));
        assert.equal(selected.length, 1);
        assert.ok(selected[0].includes('href="/app?tab=' + active + '"'));
        assert.equal(view.matchEntry, expected);
        assert.ok(footVersHtml.includes('/app/login?return_tab=matches&amp;return_match=' + fixture.public_slug));
        assert.doesNotMatch(footVersHtml, /data-testid="(?:fan-match-mvp|fan-predictions|public-match-link)"/);
        assert.doesNotMatch(html, /data-testid="(?:fan-match-mvp|fan-predictions|public-match-link)"/);
      }
    });

    await t.test('Academy list, detail and missing match retain Academy-only navigation', async () => {
      const scope = '&organization_id=' + academy;
      for (const [tab, parameter] of [['fixtures', ''], ['matches', '&match=junior-fixture'], ['matches', '&match=removed']]) {
        const { html, footVersHtml } = await guest(tab, scope + parameter);
        assert.ok(html.includes('/app?tab=matches&amp;organization_id=' + academy));
        assert.ok(html.includes('/app?tab=fixtures&amp;organization_id=' + academy));
        for (const body of [html,footVersHtml]) {
          assert.ok(body.includes('/app?tab=team&amp;organization_id=' + academy));
          assert.doesNotMatch(body, /tab=team(?!&amp;organization_id=lefteria_fc_academy)|tab=standings|guest-match-sign-in|Recorded opponent|Next opponent/);
        }
        assert.match(html, parameter === '&match=removed' ? /public-match-unavailable/ : /Junior opponent/);
      }
    });

    await t.test('the actual Academy card URL still returns to Academy fixtures after withdrawal', async () => {
      const { html } = await guest('fixtures', '&organization_id=' + academy);
      const card = [...html.matchAll(/href="([^"]+)"/g)].map(([, href]) =>
        new URL(href.replaceAll('&amp;', '&'), 'https://fixture.invalid')
      ).find(url => url.searchParams.get('match') === junior.public_slug);
      assert.equal(card?.searchParams.get('organization_id'), academy);
      assert.equal(card.searchParams.get('tab'), 'matches');
      try {
        withdrawn = true;
        const view = await loadMobilePublicContent(card);
        assert.equal(view.selectedMatch, null);
        page.url = card;
        const failed = render(Screen, { props: { tab: 'matches', view, guest: true } }).body;
        assert.match(failed, /public-match-unavailable/);
        assert.ok(failed.includes('/app?tab=fixtures&amp;organization_id=' + academy));
        assert.ok(failed.includes('/app?tab=team&amp;organization_id=' + academy));
        assert.doesNotMatch(failed, /tab=team(?!&amp;organization_id=lefteria_fc_academy)|tab=standings|guest-match-sign-in|Junior opponent/);
      } finally {
        withdrawn = false;
      }
      const recovered = await loadMobilePublicContent(card);
      assert.equal(recovered.selectedMatch?.id, junior.id);
      assert.equal(recovered.matchEntry, null);
    });

    await t.test('the table and roster use only current club sections and clear unavailable data', async () => {
      const standings = await guest('standings');
      assert.match(standings.html, /<caption[^>]*>League<\/caption>/);
      assert.match(standings.html, /scope="row"[^>]*>Recorded team</);
      assert.match(standings.html, /aria-label="Βαθμοί"/);
      assert.match(standings.html, />26<\/td>/);
      assert.doesNotMatch(standings.html, /Foreign team/);
      const roster = await guest('team');
      assert.match(roster.html, /Recorded player/);
      assert.doesNotMatch(roster.html, /Foreign player/);
      sectionsUnavailable = true;
      const unavailableTable = await guest('standings');
      const unavailableRoster = await guest('team');
      assert.doesNotMatch(unavailableTable.html, /<table|Recorded team/);
      assert.doesNotMatch(unavailableRoster.html, /Recorded player/);
      assert.equal(unavailableTable.view.sectionsAvailable, false);
      assert.equal(unavailableRoster.view.sectionsAvailable, false);
      sectionsUnavailable = false;
    });

    await t.test('public news can combine both owners only on the unfiltered feed', async () => {
      const load = (owner = '') => loadMobilePublicContent(new URL('https://fixture.invalid/app?tab=news' +
        (owner ? '&organization_id=' + owner : '')));
      newsOwners = [club, academy];
      assert.equal((await load()).kind, 'news');
      for (const owner of [club, academy]) {
        newsOwners = [owner];
        assert.equal((await load(owner)).kind, 'news');
        newsOwners = [owner, owner === club ? academy : club];
        assert.equal((await load(owner)).kind, 'unavailable');
      }
      newsOwners = [club, 'unknown'];
      assert.equal((await load()).kind, 'unavailable');
      newsOwners = [null];
      assert.equal((await load(academy)).kind, 'unavailable');
    });

    await t.test('about and contact reject unknown or competing organization selectors', async () => {
      for (const tab of ['contact', 'about']) {
        const load = query => loadMobilePublicContent(new URL('https://fixture.invalid/app?tab=' + tab + '&' + query));
        const unknown = await load('organization_id=unknown');
        const duplicate = await load('organization_id=' + club + '&organization_id=' + academy);
        assert.deepEqual({ unknown: unknown.kind, duplicate: duplicate.kind },
          { unknown: 'unavailable', duplicate: 'unavailable' }, tab);
      }
    });

    await t.test('cross-owner details do not leak scores, and retry retains the failed Academy list', async () => {
      const scope = '&organization_id=' + academy;
      const mismatch = await guest('matches', scope + '&match=played-fixture');
      assert.match(mismatch.html, /public-match-unavailable/);
      assert.doesNotMatch(mismatch.html, /Recorded opponent|guest-match-sign-in/);
      unavailable = true;
      const retry = await guest('fixtures', scope);
      assert.equal(retry.view.kind, 'unavailable');
      assert.match(retry.html,/Ποδόσφαιρο ανά τμήμα/);
      assert.ok(retry.html.includes('href="/app?tab=fixtures"'));
      assert.ok(retry.html.includes('/app?tab=fixtures&amp;organization_id=' + academy));
    });
    assert.deepEqual(unexpected, []);
  } finally {
    hooks.deregister();
    server.close();
    server.closeAllConnections();
  }
});
