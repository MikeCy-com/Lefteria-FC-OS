import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
test('Stadium editorial experience is scoped to public site and uses approved design tokens',()=>{
 const shell=read('src/lib/public/PublicShell.svelte'),css=read('src/lib/public/stadium-editorial.css');
 assert.match(shell,/data-experience="stadium"/);
 assert.ok(shell.indexOf("import './stadium-editorial.css'")>shell.indexOf("import './ui-refresh.css'"));
 for(const marker of ['--lf-color-accent','--lf-layout-gutter','--lf-layout-card-radius','--lf-h1-family','prefers-reduced-motion','@media(max-width:767px)'])assert.ok(css.includes(marker),marker);
 assert.doesNotMatch(css,/\.admin-app|\.member-app|!important/);
 for(const p of ['HomeHero.svelte','HomeDestinations.svelte','HomeClubPulse.svelte','PublicNavigation.svelte','PublicShell.svelte']){
   assert.doesNotThrow(()=>compile(read('src/lib/public/'+p),{filename:p,generate:'server'}));
 }
});
test('club pulse only presents published data and real destinations, without simulated activity',()=>{
 const pulse=read('src/lib/public/HomeClubPulse.svelte');
 for(const marker of ["f.organization_id==='lefteria_fc'","['Live','Half Time'].includes(f.status)",'latestCompletedFirstTeamFixtures','articleLink(latest)','fixturePublicLink(live)','/academy/groups','newsAvailable?articles[0]'])assert.ok(pulse.includes(marker),marker);
 assert.doesNotMatch(pulse,/Math\.random|fetch\(|localStorage|setInterval/);
 const home=read('src/routes/+page.svelte');
 assert.match(home,/<HomeClubPulse site=\{data.site\}/);
 assert.match(read('src/lib/public/PublicNavigation.svelte'),/href="\/academy\/registration" class="stadium-join-link"/);
});

test('entire public route family has the editorial treatment',()=>{
 const css=read('src/lib/public/stadium-editorial.css');
 for(const selector of ['.team-tabs','.people-grid .person-card','.match-scoreboard','.person-hero','.academy-city-section','.group-hero','.public-news-list','.public-article','.catalog-heading','.catalog-detail-image','.shop-intro','.registration-heading','.contact-info-card','.checkout-access-card','.source-about'])assert.ok(css.includes(selector),selector);
 assert.match(css,/font-size:clamp\(55px,5\.6vw,80px\)/);
 assert.match(css,/grid-template-columns:minmax\(0,1fr\) minmax\(0,clamp\(300px,27vw,400px\)\)/);
});

test('site-wide controls use a readable accent foreground and preserve photographic team containment',()=>{
  const css=read('src/lib/public/stadium-editorial.css');
  assert.match(css,/\.team-heading\{\s*border-bottom:0;box-shadow:inset 0 -3px var\(--stadium-gold\)/);
  assert.match(css,/font-size:clamp\(38px,4\.4vw,68px\)/);
  assert.match(css,/color:var\(--lf-color-on-accent\)/);
  assert.match(read('scripts/ui-visual-audit.mjs'),/public page missing Stadium experience/);
});
