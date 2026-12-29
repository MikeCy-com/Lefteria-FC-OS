import test from 'node:test';
import { installPublicSsr } from './public-ssr.mjs';
import assert from 'node:assert/strict';
import { render } from 'svelte/server';
import { footerSocialGroups, isPublicHttps } from '../src/lib/public/footer-socials.mjs';

const site = {
  first_team_socials: [
    { platform: 'youtube', url: 'https://youtube.com/first' },
    { platform: 'facebook', url: 'javascript:alert(1)' },
    { platform: 'instagram', url: 'https://instagram.com/first' }
  ],
  academy_socials: [{ platform: 'tiktok', url: 'http://tiktok.com/academy' }],
  legacy_socials: [{ platform: 'twitter', url: 'https://x.com/club' }],
  club: { social_links: { facebook: 'https://facebook.com/collapsed' } }
};

test('footer keeps the original three groups and drops unsafe destinations', () => {
  assert.equal(isPublicHttps('https://facebook.com/club'), true);
  assert.equal(isPublicHttps('javascript:alert(1)'), false);
  assert.equal(isPublicHttps('http://example.com'), false);
  const groups = footerSocialGroups(site);
  assert.deepEqual(groups.map(group => group.label), ['Πρώτη ομάδα', 'Λευτεριά FC']);
  assert.deepEqual(groups[0].links.map(link => link.testId), ['footer-first_team_instagram', 'footer-first_team_youtube']);
  assert.equal(groups[0].links.some(link => link.url.includes('javascript:')), false);
  assert.equal(groups.some(group => group.links.some(link => link.url.includes('collapsed'))), false);
});

test('footer uses the edited club profile only when branding groups are absent', () => {
  const groups = footerSocialGroups({
    first_team_socials: [], academy_socials: [], legacy_socials: [],
    club: { social_links: { facebook: 'https://facebook.com/edited', youtube: 'javascript:alert(1)' } }
  });
  assert.deepEqual(groups, [{
    id: '', label: 'Λευτεριά FC',
    links: [{ platform: 'facebook', url: 'https://facebook.com/edited', testId: 'footer-facebook' }]
  }]);
  assert.deepEqual(footerSocialGroups({ club: { social_links: {} } }), []);
  assert.deepEqual(footerSocialGroups(null), []);
});

test('footer renders each original social group and refuses an unsafe link', async () => {
  const hook = installPublicSsr();
  try {
    const { default: Footer } = await import('../src/lib/public/PublicFooter.svelte');
    const html = render(Footer, { props: {
      club: { social_links: { facebook: 'https://facebook.com/collapsed' } },
      site: site, organization: 'lefteria_fc'
    } }).body;
    assert.match(html, /Πρώτη ομάδα/);
    assert.match(html, /Λευτεριά FC/);
    assert.match(html, /data-testid="footer-first_team_instagram"/);
    assert.match(html, /href="https:\/\/instagram.com\/first"/);
    assert.doesNotMatch(html, /javascript:|collapsed|http:\/\/tiktok/);
    const empty = render(Footer, { props: { club: null, site: null, organization: 'lefteria_fc' } }).body;
    assert.match(empty, /data-testid="footer-social-fallback"/);
    assert.match(empty, /ΤΕΛΕΥΤΑΙΑ ΝΕΑ/);
  } finally { hook.deregister(); }
});
