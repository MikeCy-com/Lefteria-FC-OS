import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const read=(path)=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

test('public skin retains exact original Lefteria FC type, palette and geometry',()=>{
  const css=read('lib/public/public.css');
  const shell=read('lib/public/PublicShell.svelte');
  assert.match(css,/Fira Sans Extra Condensed/);
  assert.match(css,/Fira Sans/);
  assert.match(css,/--public-gold:var\(--lf-color-accent,#f6bb38\)/);
  assert.match(css,/--public-black:var\(--lf-color-bg,#080808\)/);
  assert.match(css,/--public-rail:116px/);
  assert.match(css,/--public-header:76px/);
  assert.match(css,/body:has\(\.public-site\) \{ font-family:'Fira Sans'/);
  assert.doesNotMatch(css,/fonts\.googleapis/,'Public fonts are self-hosted.');
  assert.match(read('lib/public/fonts.ts'),/@fontsource\/manrope[\s\S]*@fontsource\/bebas-neue[\s\S]*@fontsource\/fira-sans-extra-condensed/);
  // Keep the original font/layout styles in their canonical order; the new
  // visual-only skin is an opt-in extension, never a replacement.
  const publicStyles=[...shell.matchAll(/import '\.\/([^']+\.css)'/g)].map(match=>match[1]);
  assert.deepEqual(publicStyles, ['public.css','club-polish.css','global-design.css','ui-refresh.css','stadium-editorial.css']);
  assert.match(shell,/data-ui-refresh="2026"/);
  const refresh=read('lib/public/ui-refresh.css');
  assert.match(refresh,/\.public-site\[data-ui-refresh="2026"\]/);
  assert.doesNotMatch(refresh, /(?:background-image|object-fit|object-position|font-family|font-size)\s*:/);
  assert.doesNotMatch(refresh, /url\s*\(/);
  assert.match(shell,/data-global-design=\{globalTheme \? "true" : undefined\}/);
  assert.match(shell,/publishedGlobalDesign\(page\.data\?\.websitePages/);
  assert.match(read('lib/public/global-design.css'),/\.public-site\[data-global-design="true"\]/);
  assert.match(css, /--public-title-size: 58px/);
});

test('native main/public menu preserves original nine categories and restores keyboard focus',async()=>{
  const menu=read('lib/public/PublicNavigation.svelte');
  const {publicNavigation}=await import('../src/lib/public/navigation.ts');
  assert.deepEqual(publicNavigation.map(x=>x.id),
    ['home','club','team','academy','matches','news','events','shop','contact']);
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

test('mobile roles retain original Fira font sizes with the organization logo',()=>{
  const mobile=read('lib/mobile/components/mobile-theme.css');
  const shell=read('lib/mobile/components/MobileShell.svelte');
  for(const [name,value] of Object.entries({
    'display':'26px','title':'16px','card':'14px',
    'body':'13px','label':'12px','caption':'10px'
  }))assert.ok(mobile.includes('--lf-type-'+name+': '+value),name);
  assert.match(mobile,/--lf-gold: #f6bb38/);
  assert.match(mobile,/Fira Sans Extra Condensed/);
  assert.match(shell,/src=\{clubLogoUrl\}/);
  for(const testid of ['mobile-app','bottom-nav','role-switcher','mobile-notifications','mobile-profile'])
    assert.ok(shell.includes(testid),testid);
});

test('original public menu preserves scope ownership across legacy aliases and enrollment routes',async()=>{
  const {navigationOwner,navigationActive,publicNavigation}=await import('../src/lib/public/navigation.ts');
  const cases=[
    ['/','home'],
    ['/join','club'],
    ['/trials','team'],
    ['/academy/registration','academy'],
    ['/vote','matches'],
    ['/team?tab=roster','team'],
    ['/team?tab=schedule','matches'],
    ['/team?tab=results','matches'],
    ['/team?tab=overview#standings','matches'],
    ['/fixtures','matches'],
    ['/calendar','matches'],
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

test('homepage follows original supporter, news and match showcase order', () => {
  const home = read('routes/+page.svelte');
  assert.match(home, /<HomeHero[\s\S]*<HomeDestinations[\s\S]*<SidelineBanner[\s\S]*<HomeNews[\s\S]*<HomeMatchShowcase[\s\S]*<Fixtures/);
});
