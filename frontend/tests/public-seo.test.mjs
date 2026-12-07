import test from 'node:test';
import assert from 'node:assert/strict';
import {
  CANONICAL_PUBLIC_ORIGIN, buildPublicSitemap, isIndexablePublicOrigin, robotsFor
} from '../src/lib/public/seo.ts';

test('production origin only: preview, localhost, HTTP, alternate host and port do not index', () => {
  assert.equal(CANONICAL_PUBLIC_ORIGIN, 'https://lefteriafc.cy');
  for (const address of ['https://lefteriafc.cy/', 'https://www.lefteriafc.cy/path']) {
    assert.equal(isIndexablePublicOrigin(new URL(address)), true, address);
    assert.match(robotsFor(new URL(address)), /Sitemap: https:\/\/lefteriafc\.cy\/sitemap\.xml/);
    assert.doesNotMatch(robotsFor(new URL(address)), /^Disallow: \/(admin|app|payments|login|profile|register|cart|checkout)/m);
    assert.match(robotsFor(new URL(address)), /^Disallow: \/api\/$/m);
    assert.match(robotsFor(new URL(address)), /^Allow: \/api\/uploads\/news\/$/m);
    assert.doesNotMatch(robotsFor(new URL(address)), /^Allow: \/api\/uploads\/(?:avatars|private)\//m);
  }
  for (const address of ['https://preview.lefteriafc.cy/', 'https://lefteriafc.cy:8443/',
    'http://lefteriafc.cy/', 'http://localhost:3000/', 'https://lefteriafc.cy.evil.invalid/',
    'https://user:password@lefteriafc.cy/']) {
    assert.equal(isIndexablePublicOrigin(new URL(address)), false, address);
    assert.equal(robotsFor(new URL(address)), 'User-agent: *\nDisallow: /\n', address);
  }
});

test('published sitemap includes actual public routes, global news and team staff but no player profiles', () => {
  const fc = {
    organization_id: 'lefteria_fc',
    players: [
      { id: 'first-team-adult', organization_id: 'lefteria_fc', team_type: 'First Team', age: 24, name: 'Senior A', public_slug:'paiktis' },
      { id: 'minor-first-team', organization_id: 'lefteria_fc', team_type: 'First Team', age: 17, name: 'Minor B' },
      { id: 'unknown-age', organization_id: 'lefteria_fc', team_type: 'First Team', age: null },
      { id: 'malformed-age', organization_id: 'lefteria_fc', team_type: 'First Team', age: '24' },
      { id: 'youth-record', organization_id: 'lefteria_fc', team_type: 'Academy', age: 23 }
    ],
    staff: [{ id: 'public-coach', public_slug:'head-coach', organization_id: 'lefteria_fc' }],
    events: [{ id: 'shared-event', title: 'Club & Academy Day', organization_id: 'lefteria_fc' }],
    partners: [{ id:'signed-partner', name:'Partner One', slug: 'partner-one', organization_id: 'lefteria_fc' }],
    sponsors: [{ id: 'sponsor-one', name: 'Sponsor', organization_id: 'lefteria_fc' }],
    archived_seasons: [{ id: 'old-season', season_name: '2024/2025', organization_id: 'lefteria_fc' }]
  };
  const academy = {
    organization_id: 'lefteria_fc_academy',
    players: [{ id: 'academy-minor', organization_id: 'lefteria_fc_academy', team_type: 'Academy', age: 13 }],
    staff: [{ id: 'academy-private-coach', organization_id: 'lefteria_fc_academy' }],
    events: [{ id: 'shared-event', title: 'Club & Academy Day', organization_id: 'lefteria_fc_academy' }],
    partners: [], sponsors: [], archived_seasons: []
  };
  const articles = [
    { id: 'published-news', public_slug:'podosfairo-akadimia', title: 'Ποδόσφαιρο & Ακαδημία', created_at: '2026-11-01T08:00:00Z' },
    { id: '<unsafe&', title: 'Other <script>alert(1)</script>', created_at: null }
  ];
  const sites = [
    { organization_id: 'lefteria_fc', fixtures: [
      { id: 'first-team-game', public_slug:'first-team-game', organization_id: 'lefteria_fc' },
      { id: 'ambiguous-id', public_slug:'ambiguous-id', organization_id: 'lefteria_fc' }
    ] },
    { organization_id: 'lefteria_fc_academy', fixtures: [
      { id: 'academy-game', public_slug:'academy-game', organization_id: 'lefteria_fc_academy' },
      { id: 'ambiguous-id', public_slug:'ambiguous-id', organization_id: 'lefteria_fc_academy' }
    ] }
  ];
  const groups = [
    { id: 'u12', name: 'U12 Λεμεσού', organization_id: 'lefteria_fc_academy' },
    { id: 'foreign-group', name: 'Not Academy', organization_id: 'lefteria_fc' }
  ];

  const xml = buildPublicSitemap({ articles, groups, sites, sections: [fc, academy] });
  for (const item of ['/', '/academy', '/academy/philosophy', '/news', '/team', '/events',
    '/staff/head-coach', '/match/first-team-game',
    '/match/academy-game', '/events/', '/partners/partner-one', '/sponsors/', '/seasons/']) {
    assert.ok(xml.includes(CANONICAL_PUBLIC_ORIGIN + item), item);
  }
  assert.match(xml, /\/academy\/u12-lemesoy<\/loc>/);
  assert.ok(xml.includes('/news/podosfairo-akadimia'));
  assert.match(xml, /<lastmod>2026-11-01<\/lastmod>/);
  assert.match(xml, /\/events\/[^<]+\?scope=academy/);
  assert.doesNotMatch(xml, /\/player\/|minor-first-team|academy-minor|unknown-age|malformed-age|youth-record|foreign-group/);
  assert.doesNotMatch(xml, /academy-private-coach|ambiguous-id|<script>|medical_notes|phone_number/);
  assert.doesNotMatch(xml, /\/app\/|\/admin\/|\/checkout\/|\/cart\/|\/register\//);
  assert.equal((xml.match(/<loc>https:\/\/lefteriafc\.cy\//g) ?? []).length,
    new Set([...xml.matchAll(/<loc>(.*?)<\/loc>/g)].map(match => match[1])).size,
    'canonical locations are unique');
  assert.ok(xml.startsWith('<?xml version="1.0" encoding="UTF-8"?>\n'));
  assert.match(xml, /<urlset xmlns="http:\/\/www\.sitemaps\.org\/schemas\/sitemap\/0\.9">/);
});

test('XML serialization escapes query strings and rejects source IDs that alter URL routing', () => {
  const empty = { organization_id: 'lefteria_fc', players: [], staff: [], events: [], partners: [], sponsors: [], archived_seasons: [] };
  const xml = buildPublicSitemap({
    articles: [], groups: [], sites: [{ organization_id: 'lefteria_fc', fixtures: [
      { id: '..', organization_id: 'lefteria_fc' },
      { id: 'abc/def', organization_id: 'lefteria_fc' }
    ] }], sections: [{ ...empty, events: [
      { id: 'event-1', title: 'A & B', organization_id: 'lefteria_fc' }
    ] }]
  });
  assert.match(xml, /\/events\/a-b\?scope=first_team/);
  assert.doesNotMatch(xml, /abc%2Fdef|\.\.\/match/);
  assert.doesNotMatch(xml, /<loc>[^<]*&(?!amp;)/);
});

test('native CMS sitemap includes approved visible pages with canonical Academy scope only', () => {
  const row = (org, slug, menu_parent, published_at = '2026-11-15T08:00:00Z') => ({
    organization_id: org, slug, published_at,
    page: { title: 'Verified public title', summary: '', seo_title: '', seo_description: '',
      menu_parent, menu_order: 0, blocks: [{type:'paragraph',text:'Public only',url:null}] }
  });
  const xml = buildPublicSitemap({
    articles: [], groups: [], sites: [], sections: [],
    websitePages: [
      row('lefteria_fc', 'our-history', 'club'),
      row('lefteria_fc_academy', 'parents-guide', 'academy'),
      row('lefteria_fc', 'not-in-menu', 'hidden'),
      row('lefteria_fc_academy', 'homepage-hero-academy', 'hidden'),
      row('lefteria_fc_academy', 'wrong-team-parent', 'team'),
      row('lefteria_fc', 'wrong-academy-parent', 'academy'),
      row('unverified_owner', 'fake-owner', 'root'),
      {...row('lefteria_fc', 'private-draft', 'root'), published_at: null}
    ]
  });
  assert.match(xml, /<loc>https:\/\/lefteriafc\.cy\/pages\/our-history<\/loc>/);
  assert.match(xml, /<loc>https:\/\/lefteriafc\.cy\/pages\/parents-guide\?organization_id=lefteria_fc_academy<\/loc>/);
  assert.match(xml, /<lastmod>2026-11-15<\/lastmod>/);
  assert.doesNotMatch(xml, /not-in-menu|homepage-hero-academy|wrong-team-parent|wrong-academy-parent|fake-owner|private-draft/);
  assert.doesNotMatch(xml, /draft_json|private|token/);
});
