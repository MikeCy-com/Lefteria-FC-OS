import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const source=readFileSync(new URL('../src/routes/academy/+page.svelte',import.meta.url),'utf8');

test('Academy hero keeps its organization image, fallback and registration actions',()=>{
  assert.ok(compile(source,{filename:'routes/academy/+page.svelte',generate:'server'}).js.code.length>100);
  assert.match(source,/group\.organization_id==='lefteria_fc_academy'&&group\.banner_url/);
  assert.match(source,/const academyBanner = \$derived\(academyImages\[0\] \?\? null\)/);
  assert.match(source,/\{#if academyBanner\}\s*<PublicImage src=\{academyBanner\} alt="" class="academy-hero-image" eager \/>\s*\{:else\}\s*<PublicImage src=\{referenceTrainingPhoto\} alt="" class="academy-hero-image" \/>\s*\{\/if\}/);
  const eagerImages=source.match(/<PublicImage[^>]*\beager\b[^>]*>/g) ?? [];
  assert.equal(eagerImages.length,1,'Only the first Academy hero should opt into eager loading');
  assert.match(source,/<PublicImage src=\{group\.banner_url\} alt="" \/>/);
  assert.match(source,/<h1>Λευτεριά FC <span class="academy-title-gold">Ακαδημία<\/span><\/h1>/);
  assert.match(source,/ΔΙΑΠΛΑΣΗ <span>·<\/span> ΑΝΑΠΤΥΞΗ/);
  assert.match(source,/\.academy-intro > :global\(\.academy-hero-image\)\s*\{[^}]*object-fit:cover/);
  assert.match(source,/href="\/academy\/registration" data-testid="academy-hero-register"/);
  assert.match(source,/class="academy-program-overview"/);
  assert.match(source,/data-testid="academy-age-groups"/);
  assert.match(source,/\.academy-intro-copy\s*\{[^}]*grid-area:1\/1/);
  assert.match(source,/<div class="academy-intro-copy">[\s\S]*?<nav class="academy-actions" aria-label="Υπηρεσίες Ακαδημίας">[\s\S]*?<\/nav>\s*<\/div>/);
  assert.match(source,/href: '\/team'/);
  assert.match(source,/href="\/partners\?scope=academy"/);
});
test('Academy still provides verified group cards, linked training, local matches and sponsors',()=>{
  assert.match(source,/data-testid="academy-landing-page"/);
  assert.match(source,/academyGroupLink\(group\)/);
  assert.match(source,/group\.training_schedule/);
  assert.match(source,/id="academy-fixtures"/);
  assert.match(source,/organization="lefteria_fc_academy"/);
  assert.match(source,/<OrganizationSponsorStrip organization="lefteria_fc_academy"/);
  assert.match(source,/href="\/academy\/groups"/);
  assert.match(source,/href="\/news\?organization_id=lefteria_fc_academy"/);
  assert.doesNotMatch(source,/organization="lefteria_fc"(?:\s|>)/);
});
