import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
test('club editorial frame is scoped to public site and uses approved design tokens',()=>{
 const shell=read('src/lib/public/PublicShell.svelte'),css=read('src/lib/public/club-site.css');
 const home=read('src/lib/public/club-home.css');
 assert.match(shell,/data-experience="club"/);
 assert.ok(shell.indexOf("import './club-site.css'")>shell.indexOf("import './ui-refresh.css'"));
 for(const marker of ['--lf-color-accent','--lf-layout-gutter','--lf-layout-card-radius','--lf-h1-family','@media (max-width: 767px)'])assert.ok(css.includes(marker),marker);
 assert.match(home,/prefers-reduced-motion: reduce/);
 assert.doesNotMatch(css+home,/\.admin-app|\.member-app|!important/);
 for(const p of ['HomeHero.svelte','HomeDestinations.svelte','HomeClubPulse.svelte','PublicNavigation.svelte','PublicShell.svelte']){
   assert.doesNotThrow(()=>compile(read('src/lib/public/'+p),{filename:p,generate:'server'}));
 }
});
test('club pulse only presents published data and real destinations, without simulated activity',()=>{
 const pulse=read('src/lib/public/HomeClubPulse.svelte');
 for(const marker of ["f.organization_id==='lefteria_fc'","['Live','Half Time'].includes(f.status)",'latestCompletedFirstTeamFixtures','articleLink(latest)','fixturePublicLink(live)','/academy/groups','newsAvailable?articles[0]'])assert.ok(pulse.includes(marker),marker);
 assert.doesNotMatch(pulse,/Math\.random|fetch\(|localStorage|setInterval/);
 const home=read('src/routes/+page.svelte');
 assert.match(home,/section==='match-center'[\s\S]*?<HomeMatchShowcase site=\{data\.site\} available=\{data\.available\} standings=/);
 assert.doesNotMatch(home,/<HomeClubPulse|<Fixtures/);
 assert.match(home,/<HomeHero site=\{data.site\}/);
 assert.match(read('src/lib/public/PublicNavigation.svelte'),/href="\/academy\/registration" class="public-button club-register-link"/);
});

test('shared inner pages use the same semantic controls and surface palette as the home',()=>{
 const css=read('src/lib/public/club-site.css');
 for(const selector of ['.public-page-heading','.team-tabs','.person-card','.person-hero','.catalog-heading','.registration-heading','.contact-info-card','.checkout-access-card'])assert.ok(css.includes(selector),selector);
 assert.match(css,/border-radius: var\(--club-card-radius\)/);
 assert.match(css,/font-size: clamp\(42px, 5vw, 76px\)/);
});

test('site-wide controls and the photographic team masthead respect published theme colors',()=>{
  const css=read('src/lib/public/club-site.css');
  assert.match(css,/:not\(\[data-global-design\]\) \{[\s\S]*?--lf-color-accent: var\(--club-accent, #f6bb38\)/);
  assert.match(css,/color: var\(--lf-color-on-accent\)/);
  assert.match(read('scripts/ui-visual-audit.mjs'),/photographic club hero and working tabs are not aligned/);
});
