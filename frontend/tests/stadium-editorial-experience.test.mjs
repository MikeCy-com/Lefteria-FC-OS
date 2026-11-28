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
