import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'node:http';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';
import { articleLink, greekDate, inlineTokens, markdownBlocks, newsLink, safePublicHref } from '../src/lib/public/content.ts';
import { defaultNativeSectionLayout } from '../src/lib/public/website-pages.ts';

test('public news links use the published slug and preserve explicit organization', () => {
  const article = { id: 'case-sensitive-ID', public_slug:'nea-omadas', title: 'Νέα Ομάδας!', organization_id: 'lefteria_fc_academy' };
  assert.equal(articleLink(article), '/news/nea-omadas');
  assert.equal(articleLink(article, 'lefteria_fc_academy'), '/news/nea-omadas?organization_id=lefteria_fc_academy');
  assert.equal(newsLink(null), '/news');
  const filtered = new URL(newsLink('lefteria_fc_academy', 'Ακαδημία', 3), 'https://example.test');
  assert.equal(filtered.searchParams.get('organization_id'), 'lefteria_fc_academy');
  assert.equal(filtered.searchParams.get('category'), 'Ακαδημία');
  assert.equal(filtered.searchParams.get('page'), '3');
  assert.equal(new URL(newsLink(null, 'Ακαδημία', 2), 'https://example.test').searchParams.has('organization_id'), false);
  assert.equal(greekDate('invalid-date'), '');
  assert.match(greekDate('2026-11-01'), /1 Νοεμβρίου 2026/);
});

test('public Markdown permits safe links and preserves text without executing HTML or unsafe protocols', () => {
  for (const unsafe of ['javascript:alert(1)', 'data:text/html,test', '//other.example', 'https://user:pass@example.test', '/api/admin/users', '/api/uploads/player_docs/private.pdf']) {
    assert.equal(safePublicHref(unsafe), null);
  }
  assert.equal(safePublicHref('https://example.test/story'), 'https://example.test/story');
  assert.equal(safePublicHref('/news/story--id'), '/news/story--id');
  assert.deepEqual(inlineTokens('[unsafe](javascript:alert) **bold**'), [{ kind: 'text', text: 'unsafe' }, { kind: 'text', text: ' ' }, { kind: 'strong', text: 'bold' }]);
  assert.equal(markdownBlocks('# Title\n\n- One\n- Two\n\n> Quote')[1].kind, 'list');
  const malformed = '['.repeat(100000);
  assert.deepEqual(inlineTokens(malformed), [{ kind: 'text', text: malformed }]);
});

function installPublicModuleHooks(origin) {
  return registerHooks({
    resolve(specifier, context, nextResolve) {
      if (specifier === '$app/state') return { url: 'data:text/javascript,' + encodeURIComponent('export const page = { url: new URL("https://fixture.test/") };'), shortCircuit: true };
      if (specifier === '$app/env/private' && origin) return { url: 'data:text/javascript,' + encodeURIComponent('export const INTERNAL_API_ORIGIN=' + JSON.stringify(origin) + '; export const ACADEMY_MOBILE_AGE_PATHWAY_ENABLED=false;'), shortCircuit: true };
      if (specifier.startsWith('.') && /\/src\/(?:lib\/(?:public|server|api)|routes)\//.test(context.parentURL ?? '') && !/\.[a-z]+$/i.test(specifier)) {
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

test('rendered public article and cards escape source text and do not invent unpublished content', async () => {
  const hooks = installPublicModuleHooks();
  try {
    const { default: Markdown } = await import('../src/lib/public/MarkdownContent.svelte');
    const html = render(Markdown, { props: { content: '# Safe heading\n\n<script>alert(1)</script> **Strong** [Unsafe](javascript:alert)' } }).body;
    assert.match(html, /Safe heading/);
    assert.match(html, /&lt;script>/);
    assert.doesNotMatch(html, /<script>|href="javascript:/);
    assert.match(html, /<strong>Strong<\/strong>/);
    const { default: Cards } = await import('../src/lib/public/NewsCards.svelte');
    assert.doesNotMatch(render(Cards, { props: { articles: [] } }).body, /Fixture|news-card-body/);
    const cards = render(Cards, { props: { articles: [{ id: 'article', organization_id: 'lefteria_fc', title: '<script>title</script>', excerpt: 'Recorded excerpt', content: '', image_url: null, category: 'Νέα', audience: 'first_team', is_featured: false, created_at: null }] } }).body;
    assert.match(cards, /Recorded excerpt/);
    assert.doesNotMatch(cards, /<script>title/);
    const { default: Unavailable } = await import('../src/lib/public/Unavailable.svelte');
    assert.match(render(Unavailable).body, /public-content-unavailable/);
  } finally { hooks.deregister(); }
});

test('public SSR keeps global news and Academy navigation separate from FC site data without forwarding credentials', async () => {
  const first = { id: 'first', public_slug:'fixture-fc-article', organization_id: 'lefteria_fc', title: 'Fixture FC article', excerpt: '', content: '', image_url: null, category: 'Νέα', audience: 'first_team', is_featured: false, created_at: '2026-10-31T12:00:00Z' };
  const academyArticle = { ...first, public_slug:'fixture-academy-global-article', id: 'academy-only', organization_id: 'lefteria_fc_academy', title: 'Fixture Academy global article', category: 'Ακαδημία', audience: 'academy', created_at: '2026-11-01T12:00:00Z' };
  const homeFeed = [academyArticle, { ...academyArticle, id: 'academy-second' }, { ...academyArticle, id: 'academy-third' },
    { ...first, id: 'older-general', title: 'Fixture older general article', category: 'Νέα' }];
  const separatorArticle = { ...first, public_slug:'recorded-article', id: 'record--legacy', title: 'Recorded article' };
  const group = { id: 'academy-group', organization_id: 'lefteria_fc_academy', name: 'Fixture public Academy group', display_order: 0, public_slug: 'current-group', public_slug_aliases: ['former-group'], age_range: 'U12', description: '', training_schedule: '', banner_url: null };
  const fcSite = { organization_id: 'lefteria_fc', club: null, teams: [], academy_groups: [], fixtures: [], news: [first] };
  const academySite = { ...fcSite, organization_id: 'lefteria_fc_academy', academy_groups: [group], news: [academyArticle] };
  const requests = [];
  let olderEdition = null;
  let navStatus = 200;
  let birthdayStatus = 200;
  let birthdayPayload = [
    {name:'Ανδρέας',day:8,month:12,today:true,private_dob:'private-year-birthday'}
  ];
  let legacySite = academySite;
  let legacyRedirect = false;
  const privateSentinel = 'fixture-nonpublic-navigation-sentinel';
  const unknownGroup = { ...group, unrelated_record: { value: privateSentinel } };
  let navBody = JSON.stringify({ organization_id: 'lefteria_fc_academy', academy_groups: [group] });
  const server = createServer((request, response) => {
    requests.push({ url: new URL(request.url, 'http://fixture.test'), cookie: request.headers.cookie, authorization: request.headers.authorization });
    const url = requests.at(-1).url;
    response.setHeader('content-type', 'application/json');
    if (url.pathname === '/api/public/site') {
      const isAcademy = url.searchParams.get('organization_id') === 'lefteria_fc_academy';
      if (isAcademy && legacyRedirect) response.writeHead(302, { location: '/unexpected-navigation-redirect' }).end();
      else response.end(JSON.stringify(isAcademy ? legacySite : fcSite));
    }
    else if (url.pathname === '/api/public/academy/navigation') {
      if (navStatus === 302) response.setHeader('location', '/unexpected-navigation-redirect');
      if (navStatus === 404 && navBody === '') response.removeHeader('content-type');
      response.statusCode = navStatus;
      response.end(navBody);
    }
    else if (url.pathname === '/api/public/birthdays') {
      response.statusCode = birthdayStatus;
      response.end(JSON.stringify(birthdayPayload));
    }
    else if (url.pathname === '/api/public/sections') {
      const organization = url.searchParams.get('organization_id');
      const own = organization === 'lefteria_fc_academy'
        ? { id: 'academy-sponsor', organization_id: 'lefteria_fc_academy', name: 'Fixture Academy sponsor', logo_url: 'javascript:alert(1)', display_order: '2' }
        : { id: 'fc-sponsor', organization_id: 'lefteria_fc', name: 'Fixture FC sponsor', logo_url: '/media/fc-sponsor.png', display_order: 1 };
      const crossed = { id: 'crossed-sponsor', organization_id: organization === 'lefteria_fc' ? 'lefteria_fc_academy' : 'lefteria_fc', name: 'Fixture crossed sponsor', logo_url: 'https://evil.invalid/logo.png', display_order: 0 };
      // Match the complete PublicSectionsResult contract consumed by SSR. The
      // sponsor projection must not fail just because unrelated arrays were
      // omitted from this fixture.
      response.end(JSON.stringify({
        organization_id: organization,
        generated_at: '2026-11-01T12:00:00Z', snapshot_at: '2026-11-01T12:00:00Z', time_zone: 'Asia/Nicosia',
        sponsors: [own, crossed], players: [],
        standings: [], products: [], modules: [], potm: { id: 'potm-fixture', month_key: '2026-11', organization_id: organization, results: [], total_votes: 0 },
        reviews: [], academy_groups: [], academy_stats: null, archived_seasons: [], branding: null,
        events: [], fixtures: [], gallery: [], partners: [], seasons: [], staff: [], tickets: [],
        trial_settings: null, venues: []
      }));
    }
    else if (olderEdition && url.pathname === '/api/public/news') {
      const offset=Number(url.searchParams.get('offset')),limit=Number(url.searchParams.get('limit'));
      response.end(JSON.stringify({items:olderEdition.slice(offset,offset+limit),total:olderEdition.length,offset,limit}));
    }
    else if (olderEdition && url.pathname.startsWith('/api/public/news/')) {
      const article=olderEdition.find(row => row.id===url.pathname.split('/').pop());
      if (!article) response.statusCode=404;
      response.end(JSON.stringify(article??{}));
    }
    else if (['/api/public/news/academy-only','/api/public/news/fixture-academy-global-article'].includes(url.pathname)) response.end(JSON.stringify(academyArticle));
    else if (['/api/public/news/record--legacy','/api/public/news/recorded-article'].includes(url.pathname)) response.end(JSON.stringify(separatorArticle));
    else if (url.pathname === '/api/public/news' && url.searchParams.get('summaries')==='true') {
      const limit=Number(url.searchParams.get('limit'));
      response.end(JSON.stringify({items:homeFeed.slice(0,limit),total:homeFeed.length,offset:0,limit,
        categories:[{name:'Ακαδημία',count:3},{name:'Νέα',count:1}]}));
    }
    else if (url.pathname === '/api/public/news') response.end(JSON.stringify({ items: Number(url.searchParams.get('limit')) >= homeFeed.length ? homeFeed : [academyArticle], total: 30, offset: Number(url.searchParams.get('offset')), limit: Number(url.searchParams.get('limit')) }));
    else { response.statusCode = 404; response.end('{}'); }
  });
  // The synchronous Svelte compilation between reads can exceed Node's
  // five-second idle socket timeout on busy workers. Keep only the test
  // listener alive across compiles. The application deadlines stay unchanged.
  server.keepAliveTimeout = 60_000;
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const hooks = installPublicModuleHooks('http://127.0.0.1:' + server.address().port);
  try {
    const { loadPublicSite, loadPublicHome, loadPublicNews, loadPublicArticle } = await import('../src/lib/server/public-content.ts');
    const { verifiedPublicSite } = await import('../src/lib/public/verified-site.ts');
    assert.equal(verifiedPublicSite(fcSite, 'lefteria_fc'), fcSite, 'Valid unbranded site remains readable');
    assert.equal(verifiedPublicSite(fcSite, 'lefteria_fc_academy'), null, 'Reject wrong public site owner');
    assert.equal(verifiedPublicSite({...fcSite, club:{organization_id:'lefteria_fc_academy',name:'Foreign club'}},'lefteria_fc'),null,
      'Reject other-organization branding inside a correctly scoped site');
    assert.equal(verifiedPublicSite({...fcSite,club:{organization_id:'lefteria_fc',name:'FC'}},'lefteria_fc')?.club.name,'FC');
    async function probe(fixed, expectedGroups, expectedPaths) {
      const current = requests.length;
      const data = await loadPublicSite(new URL('https://preview.test/about?token=never-forward'), fixed);
      assert.equal(data.available, true);
      assert.deepEqual(data.navigationGroups, expectedGroups);
      assert.equal(JSON.stringify(data).includes(privateSentinel), false);
      assert.deepEqual(requests.slice(current).map(row => row.url.pathname + row.url.search).sort(), expectedPaths.sort());
    }
    const fcPath = '/api/public/site?organization_id=lefteria_fc';
    const academyPath = '/api/public/site?organization_id=lefteria_fc_academy';
    const navPath = '/api/public/academy/navigation';
    await probe('lefteria_fc', [group], [fcPath, navPath]);
    await probe('lefteria_fc_academy', [group], [academyPath, fcPath]);
    for (const [status, body] of [
      [200, JSON.stringify({organization_id: 'lefteria_fc_academy', academy_groups: []})],
      [200, JSON.stringify({organization_id: 'lefteria_fc', academy_groups: [group]})],
      [200, JSON.stringify({organization_id: 'lefteria_fc_academy', academy_groups: [group, {...group, organization_id: 'lefteria_fc'}]})],
      [200, JSON.stringify({organization_id: 'lefteria_fc_academy', academy_groups: [group, group]})],
      [200, JSON.stringify({organization_id: 'lefteria_fc_academy', academy_groups: [unknownGroup]})],
      [200, JSON.stringify({organization_id: 'lefteria_fc_academy', academy_groups: [{...group, public_slug_aliases: 'not-an-array'}]})],
      [200, JSON.stringify({organization_id: 'lefteria_fc_academy', academy_groups: [group], club: null})],
      [200, 'broken JSON'], [302, ''], [404, '{"code":"not_found"}'], [503, '']
    ]) {
      navStatus = status; navBody = body;
      await probe('lefteria_fc', [], [fcPath, navPath]);
    }
    navStatus = 404; navBody = '';
    await probe('lefteria_fc', [group], [fcPath, navPath, academyPath]);
    for (const academy_groups of [[unknownGroup], [group, group], [group, {...group, organization_id: 'lefteria_fc'}]]) {
      legacySite = { ...academySite, academy_groups };
      await probe('lefteria_fc', [], [fcPath, navPath, academyPath]);
    }
    legacySite = academySite;
    legacyRedirect = true;
    await probe('lefteria_fc', [], [fcPath, navPath, academyPath]);
    legacyRedirect = false;
    navStatus = 200; navBody = JSON.stringify({ organization_id: 'lefteria_fc_academy', academy_groups: [group] });
    const home = await loadPublicHome(new URL('https://preview.test/'));
    assert.equal(home.available, true, JSON.stringify(requests));
    assert.equal(home.organization, 'lefteria_fc');
    assert.deepEqual(home.site.academy_groups, []);
    assert.equal(home.site.news[0].id, 'first');
    assert.equal(home.news.items[0].id, 'academy-only');
    assert.equal(home.news.items.length,3);
    assert.ok(home.news.items.every(article => article.content===''));
    assert.ok(home.news.categories.some(row => row.name==='Νέα' && row.count===1), 'Include categories from beyond the first three cards.');
    assert.equal(home.navigationGroups[0].id, 'academy-group');
    assert.deepEqual(home.reviews, []);
    assert.deepEqual(home.birthdays,[{name:'Ανδρέας',day:8,month:12,today:true}]);
    assert.equal(home.birthdaysAvailable,true);
    assert.deepEqual(home.homeSponsors.map(sponsor => sponsor.name), ['Fixture FC sponsor', 'Fixture Academy sponsor']);
    assert.equal(home.homeSponsors[0].logo_url, '/media/fc-sponsor.png');
    assert.equal(home.homeSponsors[1].logo_url, null);
    assert.equal(JSON.stringify(home).includes('Fixture private youth'), false);
    assert.equal(JSON.stringify(home).includes('Fixture crossed sponsor'), false);
    for (const organization of ['lefteria_fc', 'lefteria_fc_academy']) {
      assert.equal(requests.filter(row => row.url.pathname === '/api/public/sections' && row.url.searchParams.get('organization_id') === organization).length, 1);
    }
    assert.equal(requests.find(row => row.url.pathname === '/api/public/news').url.searchParams.has('organization_id'), false);
    const { default: Home } = await import('../src/routes/+page.svelte');
    const homeHtml = render(Home, { props: { data: home } }).body;
    assert.match(homeHtml, /Fixture Academy global article/);
    assert.doesNotMatch(homeHtml, /Fixture FC article/);
    assert.match(homeHtml, /data-testid="public-rail-academy"/);
    assert.match(homeHtml, /href="\/news\/fixture-academy-global-article"/);
    assert.doesNotMatch(homeHtml, /data-testid="reviews-strip"/);
    assert.match(homeHtml, /data-testid="home-sponsor-bands"/);
    assert.match(homeHtml, /data-organization="lefteria_fc"/);
    assert.match(homeHtml, /data-organization="lefteria_fc_academy"/);
    assert.match(homeHtml, /Fixture FC sponsor/);
    assert.match(homeHtml, /Fixture Academy sponsor/);
    assert.doesNotMatch(homeHtml, /Fixture crossed sponsor|Fixture private youth|javascript:alert/);
    assert.match(homeHtml,/data-testid="birthday-section"/);
    assert.match(homeHtml,/Ανδρέας/);
    assert.match(homeHtml,/Γιορτάζει σήμερα/);
    assert.doesNotMatch(homeHtml,/private-year-birthday/);

    // The CMS native layout remains authoritative: disabling birthdays hides
    // the whole module even when the API has consented records available.
    const defaultHomeLayout = defaultNativeSectionLayout('canonical-home-sections');
    assert.ok(defaultHomeLayout);
    const disabledBirthdayLayout = {
      version: 1,
      placements: defaultHomeLayout.placements.map(item =>
        item.id === 'birthdays' ? { ...item, enabled: false } : item)
    };
    const { page: publicPage } = await import('$app/state');
    const originalPageData = publicPage.data;
    let disabledHomeHtml = '';
    try {
      publicPage.data = { websitePages: { lefteria_fc: [{
        slug: 'canonical-home-sections',
        page: { native_sections: disabledBirthdayLayout }
      }] } };
      disabledHomeHtml = render(Home, { props: { data: home } }).body;
    } finally {
      publicPage.data = originalPageData;
    }
    assert.doesNotMatch(disabledHomeHtml,/data-native-section="birthdays"|data-testid="birthday-section"/);
    assert.match(disabledHomeHtml,/Fixture Academy global article/);
    const { load: homePageLoad } = await import('../src/routes/+page.server.ts');
    async function readBirthdayPage(expectedAvailable) {
      const headers = [];
      const data = await homePageLoad({url:new URL('https://preview.test/'),setHeaders:value=>headers.push(value)});
      assert.equal(data.birthdaysAvailable,expectedAvailable);
      assert.ok(headers.some(value=>value['cache-control']==='private, no-store' && value.pragma==='no-cache'));
      return data;
    }
    const publishedBirthday = birthdayPayload[0];
    assert.deepEqual((await readBirthdayPage(true)).birthdays,[{name:'Ανδρέας',day:8,month:12,today:true}]);
    for (const malformed of [
      [{name:'Invalid',day:99,month:12,today:false}],
      [publishedBirthday,{name:'Invalid',day:31,month:4,today:false}],
      [publishedBirthday,null],
      [{name:'Impossible',day:30,month:2,today:false}],
      {birthdays:[]}
    ]) {
      birthdayPayload=malformed;
      const invalid = await readBirthdayPage(false);
      assert.deepEqual(invalid.birthdays,[]);
      const html=render(Home,{props:{data:invalid}}).body;
      assert.match(html,/data-testid="birthday-unavailable"/);
      assert.doesNotMatch(html,/data-testid="birthday-empty"|Ανδρέας|private-year-birthday/);
    }
    birthdayPayload=[{name:'Leap',day:'29',month:'2',today:false}];
    assert.deepEqual((await readBirthdayPage(true)).birthdays,[{name:'Leap',day:29,month:2,today:false}]);
    // A subsequent empty projection models publication withdrawal/reload.
    birthdayPayload=[];
    birthdayStatus=200;
    const emptyBirthday=await readBirthdayPage(true);
    assert.equal(emptyBirthday.birthdaysAvailable,true);
    assert.deepEqual(emptyBirthday.birthdays,[]);
    const emptyBirthdayHtml=render(Home,{props:{data:emptyBirthday}}).body;
    assert.match(emptyBirthdayHtml,/data-testid="birthday-section"/);
    assert.match(emptyBirthdayHtml,/data-testid="birthday-empty"/);
    assert.doesNotMatch(emptyBirthdayHtml,/Ανδρέας|private-year-birthday/,
      'A fresh empty projection after consent withdrawal must not render a previously published name.');
    birthdayStatus=503;
    const unavailableBirthday=await loadPublicHome(new URL('https://preview.test/'));
    assert.equal(unavailableBirthday.available,true);
    assert.equal(unavailableBirthday.birthdaysAvailable,false);
    assert.deepEqual(unavailableBirthday.birthdays,[]);
    const unavailableBirthdayHtml=render(Home,{props:{data:unavailableBirthday}}).body;
    assert.match(unavailableBirthdayHtml,/data-testid="birthday-section"/);
    assert.match(unavailableBirthdayHtml,/data-testid="birthday-unavailable"/);
    assert.deepEqual((await readBirthdayPage(false)).birthdays,[]);
    const news = await loadPublicNews(new URL('https://preview.test/news?category=' + encodeURIComponent('Ακαδημία') + '&page=2'));
    assert.equal(news.newsScope, null);
    const newsRequest = requests.filter(row => row.url.pathname === '/api/public/news').at(-1).url;
    assert.equal(newsRequest.searchParams.has('organization_id'), false);
    assert.equal(newsRequest.searchParams.get('category'), 'Ακαδημία');
    assert.equal(newsRequest.searchParams.get('offset'), '12');
    const { default: News } = await import('../src/routes/news/+page.svelte');
    const newsHtml = render(News, { props: { data: news } }).body;
    assert.match(newsHtml, />Όλα τα νέα<\/a>/);
    assert.match(newsHtml, /href="\/news"[^>]*>Όλες οι κατηγορίες<\/a>/);
    for (const category of ['Νέα', 'Αποτελέσματα', 'Μεταγραφές', 'Ακαδημία']) assert.ok(newsHtml.includes(category));
    const nextLink = [...newsHtml.matchAll(/href="([^"]+)"/g)].map(match => match[1].replaceAll('&amp;', '&')).find(href => href.includes('page=3'));
    const nextUrl = new URL(nextLink, 'https://preview.test');
    assert.equal(nextUrl.searchParams.get('category'), 'Ακαδημία');
    assert.equal(nextUrl.searchParams.has('organization_id'), false);
    const scoped = await loadPublicNews(new URL('https://preview.test/news?organization_id=lefteria_fc_academy'));
    assert.equal(scoped.newsScope, 'lefteria_fc_academy');
    assert.equal(requests.filter(row => row.url.pathname === '/api/public/news').at(-1).url.searchParams.get('organization_id'), 'lefteria_fc_academy');
    const regular = { ...academyArticle, id: 'editorial-regular', public_slug:'newest-ordinary-article', title: 'Newest ordinary article' };
    const featured = { ...academyArticle, id: 'editorial-feature', public_slug:'editor-selected-article', title: 'Editor selected article', is_featured: true, image_url: '/club/sideline-background.webp' };
    const older = { ...academyArticle, id: 'editorial-older', public_slug:'older-ordinary-article', title: 'Older ordinary article' };
    const publication = { ...scoped.news, items: [regular, featured, older] };
    const renderListing = (patch = {}) => render(News, { props: { data: { ...scoped, news: publication, ...patch } } }).body;
    const featuredListing = renderListing();
    assert.match(featuredListing, /data-testid="public-news-feature"[^]*?<img src="\/club\/sideline-background\.webp"[^]*?<h2\b[^>]*>Editor selected article<\/h2>/);
    assert.equal(featuredListing.match(/data-testid="news-editorial-feature"/g)?.length, 1);
    assert.ok(featuredListing.includes(`href="${articleLink(featured, 'lefteria_fc_academy')}"`));
    assert.ok(featuredListing.indexOf('news-editorial-regular') < featuredListing.indexOf('news-editorial-older'));
    for (const patch of [{ category: 'Ακαδημία' }, { page: 2 }]) {
      const listing = renderListing(patch);
      assert.doesNotMatch(listing, /data-testid="public-news-feature"/);
      assert.match(listing, /data-testid="news-editorial-feature"/);
    }
    assert.doesNotMatch(renderListing({ news: { ...publication, items: [regular] } }), /data-testid="public-news-feature"/);
    assert.doesNotMatch(renderListing({ news: { ...publication, items: [featured] } }), /data-testid="public-news-empty"/);
    assert.match(renderListing({ news: { ...publication, items: [] } }), /data-testid="public-news-empty"/);
    const article = await loadPublicArticle(new URL('https://preview.test/news/fixture--academy-only'), 'fixture--academy-only');
    assert.equal(article.newsScope, null);
    assert.equal(article.article.id, 'academy-only');
    assert.equal(requests.find(row => row.url.pathname === '/api/public/news/academy-only').url.searchParams.has('organization_id'), false);
    const generatedPath = articleLink(separatorArticle);
    const roundtrip = await loadPublicArticle(new URL('https://preview.test' + generatedPath), decodeURIComponent(generatedPath.slice('/news/'.length)));
    assert.equal(roundtrip.article.id, 'record--legacy');
    const legacyArticle = await loadPublicArticle(new URL('https://preview.test/news/record--legacy'), 'record--legacy');
    assert.equal(legacyArticle.article.id, 'record--legacy');
    // The real route verifies the published DTO first, then permanently
    // redirects old IDs/titles. Keep exact generated URLs stable.
    const { load: newsDetail } = await import('../src/routes/news/[slug]/+page.server.ts');
    await assert.rejects(
      newsDetail({url:new URL('https://preview.test/news/record--legacy?token=secret'),params:{slug:'record--legacy'}}),
      issue => issue.status === 301 && issue.location === '/news/recorded-article'
    );
    const verified = await newsDetail({
      url:new URL('https://preview.test'+generatedPath),
      params:{slug:decodeURIComponent(generatedPath.slice('/news/'.length))}
    });
    assert.equal(verified.article?.id,'record--legacy');
    const academyCanonical=articleLink(academyArticle,'lefteria_fc_academy');
    await assert.rejects(
      newsDetail({url:new URL('https://preview.test/news/academy-only?organization_id=lefteria_fc_academy&token=private'),params:{slug:'academy-only'}}),
      issue => issue.status === 301 && issue.location === academyCanonical
    );
    // Defense in depth: even if a broken upstream responds 200 for the
    // wrong organization, the SSR route cannot render its foreign article.
    await assert.rejects(
      newsDetail({url:new URL('https://preview.test/news/academy-only?organization_id=lefteria_fc'),params:{slug:'academy-only'}}),
      issue => issue.status === 404
    );
    assert.equal(requests.some(row => row.url.pathname === '/api/public/news/legacy'), false);
    assert.ok(requests.every(row => row.cookie === undefined && row.authorization === undefined));
    await assert.rejects(loadPublicNews(new URL('https://preview.test/news?organization_id=all')), error => error.status === 400);
    olderEdition = ['0d78f47f-f20a-4a2d-b423-d53535b1901f','7cdd7aad-fd23-4f25-95f2-3df143acaac1'].map(id =>
      ({...academyArticle,id,public_slug:undefined,title:'Νέα ομάδας'}));
    const oldRequests = requests.length;
    const oldList = await loadPublicNews(new URL('https://preview.test/news?organization_id=lefteria_fc_academy'));
    const oldLinks = oldList.news.items.map(row => articleLink(row,'lefteria_fc_academy'));
    assert.equal(new Set(oldLinks).size,2);
    assert.equal(requests.slice(oldRequests).filter(row => row.url.pathname === '/api/public/news').length,1);
    const {load:mobilePage}=await import('../src/routes/app/[...path]/+page.server.ts');
    for (const [index,href] of oldLinks.entries()) {
      assert.equal(href,'/news/'+encodeURIComponent(olderEdition[index].id)+'?organization_id=lefteria_fc_academy');
      const url = new URL(href,'https://preview.test');
      const slug = url.pathname.split('/').pop();
      assert.equal((await newsDetail({url,params:{slug}})).article.id,olderEdition[index].id);
      const mobile = new URL('/app?tab=news&organization_id=lefteria_fc_academy','https://preview.test');
      mobile.searchParams.set('article',olderEdition[index].id);
      mobile.searchParams.set('academyAgePathwayEnabled','true');
      const headers=[];
      const page=await mobilePage({url:mobile,setHeaders:value=>headers.push(value)});
      assert.equal(page.publicView.article.id,olderEdition[index].id);
      assert.equal(page.academyAgePathwayEnabled,false);
      assert.deepEqual(headers,[]);
    }
  } finally { hooks.deregister(); await new Promise(resolve => server.close(resolve)); }
});
