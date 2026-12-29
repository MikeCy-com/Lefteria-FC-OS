import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const read=(path)=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

test('public shell uses local fonts and resolves the published design for its organization',()=>{
  const css=read('lib/public/club-site.css');
  const shell=read('lib/public/PublicShell.svelte');
  assert.match(css,/Fira Sans Extra Condensed/);
  assert.match(css,/Fira Sans/);
  assert.match(css,/--public-gold:\s*var\(--lf-color-accent\)/);
  assert.match(css,/--public-black:\s*var\(--lf-color-bg\)/);
  assert.match(css,/--lf-layout-page-max-width/);
  assert.doesNotMatch(css,/fonts\.googleapis/,'Public fonts are self-hosted.');
  assert.match(read('lib/public/fonts.ts'),/@fontsource\/manrope[\s\S]*@fontsource\/bebas-neue[\s\S]*@fontsource\/fira-sans-extra-condensed/);
  const publicStyles=[...shell.matchAll(/import '\.\/([^']+\.css)'/g)].map(match=>match[1]);
  assert.ok(publicStyles.includes('global-design.css'));
  assert.ok(publicStyles.includes('club-site.css'));
  assert.match(shell,/data-global-design=\{globalTheme \? "true" : undefined\}/);
  assert.match(shell,/publishedGlobalDesign\(page\.data\?\.websitePages/);
  assert.match(read('lib/public/global-design.css'),/\.public-site\[data-global-design="true"\]/);
});

test('public menu keeps match views within First Team and restores keyboard focus',async()=>{
  const menu=read('lib/public/PublicNavigation.svelte');
  const {publicNavigation}=await import('../src/lib/public/navigation.ts');
  assert.deepEqual(publicNavigation.map(x=>x.id),
    ['home','club','team','academy','news','events','shop','contact']);
  const team=publicNavigation.find(item=>item.id==='team');
  for(const path of ['/team?tab=schedule','/team?tab=results','/team/standings'])
    assert.ok(team?.items?.some(item=>item[2]===path),path);
  for(const marker of ['public-sidebar','main-navigation','public-menu-drawer',
    'public-menu-navigation','public-menu-close','public-menu-back']){
    assert.ok(menu.includes(marker),marker);
  }
  assert.match(menu,/returnFocus = active instanceof HTMLElement \? active : null/);
  assert.match(menu,/focus\(\{ preventScroll: true \}\)/);
  assert.match(menu,/onclose=\{\(\) => \{ menuOpen = false; releaseScroll\(\); restoreFocus\(\); \}\}/);
  assert.match(menu,/menu\.showModal\(\)/);
  assert.match(menu,/menu\.close\(\)/);
  assert.match(menu,/close\(false\)/);
  assert.match(menu,/aria-expanded=\{menuOpen/);
});

test('mobile roles share themed typography with the organization logo and primary actions',()=>{
  const mobile=read('lib/mobile/components/mobile-theme.css');
  const shell=read('lib/mobile/components/MobileShell.svelte');
  for(const name of ['display','title','card','body','label','caption'])
    assert.match(mobile,new RegExp('--lf-type-'+name+':\\s*\\d+px'));
  assert.match(mobile,/--lf-accent:/);
  assert.match(mobile,/--lf-heading:\s*var\(--club-font-display\)/);
  assert.match(shell,/src=\{crestUrl\}/);
  assert.match(shell,/clubLogoUrl && failedCrest !== clubLogoUrl \? clubLogoUrl : '\/mobile\/club-logo\.png'/);
  for(const testid of ['mobile-app','bottom-nav','mobile-menu-toggle','mobile-notifications','mobile-profile'])
    assert.ok(shell.includes(testid),testid);
});

test('original public menu preserves scope ownership across legacy aliases and enrollment routes',async()=>{
  const {navigationOwner,navigationActive,publicNavigation}=await import('../src/lib/public/navigation.ts');
  const cases=[
    ['/','home'],
    ['/join','club'],
    ['/trials','team'],
    ['/academy/registration','academy'],
    ['/vote','team'],
    ['/team?tab=roster','team'],
    ['/team?tab=schedule','team'],
    ['/team?tab=results','team'],
    ['/team?tab=overview#standings','team'],
    ['/fixtures','team'],
    ['/calendar','team'],
    ['/staff','team'],
    ['/sponsors/first-team?scope=academy','team'],
    ['/sponsors/academy?scope=first_team','academy'],
    ['/partners?scope=academy','academy'],
    ['/partners?scope=first_team','team'],
    ['/news/example-article','news'],
    ['/events/example-event','events'],
    ['/cart','shop']
  ];
  for(const [path,owner] of cases){
    assert.equal(navigationOwner(path),owner,'Incorrect navigation scope for '+path);
    const active=publicNavigation.filter(item=>navigationActive(item,path)).map(item=>item.id);
    // Shared directory links intentionally resolve to their scoped FC/Academy owner.
    assert.deepEqual(active,[owner],'Incorrect active menu category for '+path);
  }
  assert.equal(navigationOwner('/unported-private-route'),null);
});

test('homepage retains club navigation, news and supporter content', () => {
  const home = read('routes/+page.svelte');
  for(const component of ['HomeHero','HomeDestinations','SidelineBanner','HomeNews'])
    assert.ok(home.includes('<'+component),component);
});
