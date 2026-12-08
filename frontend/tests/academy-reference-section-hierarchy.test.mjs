import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';

const page=readFileSync(new URL('../src/routes/academy/+page.svelte',import.meta.url),'utf8');
test('Academy visual sections follow the supplied reference without deleting operational sections',()=>{
  assert.doesNotThrow(()=>compile(page,{filename:'academy/+page.svelte',generate:'server'}));
  const ordered=[
    'class="public-page-heading academy-intro"',
    'class="public-section academy-explore"',
    'class="academy-key-figures public-section"',
    'class="academy-enquiry public-section"',
    '<OrganizationSponsorStrip',
    'class="public-section academy-public-reviews"',
    'class="academy-program-overview"',
    'class="academy-age-groups public-section"',
    'class="academy-philosophy public-section"',
    'class="academy-reference-fees"',
    'id="academy-fixtures"'
  ];
  let cursor=-1;
  for(const selector of ordered){
    const pos=page.indexOf(selector);
    assert.ok(pos>cursor,'Missing or out-of-order section: '+selector);
    cursor=pos;
  }
  for(const marker of [
    'data-testid="academy-hero-register"',
    'data-testid="academy-registration-cta-btn"',
    'data-testid="academy-stats"',
    'data-testid="academy-development-philosophy"',
    'data-testid="academy-enquiry-section"',
    'data-testid="academy-public-reviews"',
    'academyGroupLink(group)',
    'data.site?.fixtures',
    'data.site?.academy_groups',
    'academyStats',
    'academyReviews'
  ]) assert.ok(page.includes(marker),'Operational feature removed: '+marker);
});
test('published group picture cards are scoped Academy → city → location and never First Team',()=>{
  assert.match(page,/organization_id === 'lefteria_fc_academy'/);
  assert.match(page,/buildAcademyTerritoryDirectory\(scopedGroups\)/);
  assert.match(page,/const academyCities = \$derived\(academyTerritory\.cities\)/);
  assert.doesNotMatch(page,/group\.city\?\.trim\(\)|group\.location_name\?\.trim\(\)/);
  assert.match(page,/each academyCities as city \(city\.id\)/);
  assert.match(page,/each city\.locations as location \(location\.id\)/);
  assert.match(page,/each academyTerritory\.unassigned as group \(group\.id\)/);
  assert.match(page,/data-testid="academy-landing-unassigned-groups"/);
  assert.match(page,/data-testid="academy-landing-verified-city"/);
  assert.match(page,/data-testid="academy-landing-verified-location"/);
  assert.match(page,/aria-label="Πόλεις Ακαδημίας"/);
  assert.match(page,/each location\.groups as group/);
  assert.match(page,/<PublicImage src=\{group\.banner_url\} alt="" \/>/);
  assert.match(page,/data-testid="academy-age-groups"/);
  assert.match(page,/href=\{academyGroupLink\(group\)\}/);
  assert.doesNotMatch(page,/href="\/team\?tab=staff"|scope=first_team/);
  assert.match(page,/επιβεβαιώνονται από την Ακαδημία/);
  assert.doesNotMatch(page,/€20|€60|€100|άμεση χρέωση/);
  assert.match(page,/href="\/academy\/registration"/);
});

test('Academy pairs the reference stadium and youth photography with its own destinations', () => {
  assert.match(page, /stadium_image_url\)\s*\|\| referenceStadiumPhoto/);
  assert.match(page, /academyBanner \|\| referenceTrainingPhoto/);
  assert.match(page, /<PublicImage src=\{stadiumPhoto\} alt=""/);
  assert.match(page, /<PublicImage src=\{registrationPhoto\} alt=""/);
  assert.match(page, /class="academy-fees-action" href="\/academy\/registration"/);
  const href=page.match(/href="([^"]+)">ΡΩΤΗΣΕ ΜΑΣ/)[1];
  const contact=new URL(href,'https://fixture.invalid');
  assert.equal(contact.pathname,'/contact');
  assert.equal(contact.searchParams.get('organization_id'),'lefteria_fc_academy');
  assert.equal(contact.searchParams.get('topic'),'academy');
});
