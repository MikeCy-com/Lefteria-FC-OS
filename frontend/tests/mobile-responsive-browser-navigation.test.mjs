import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {createRawSnippet} from 'svelte';
import {render} from 'svelte/server';
import {MOBILE_ROLE_DEFINITIONS,allowedTabs,primaryTabs,clubPrimaryTabs,desktopSecondaryTabs} from '../src/lib/mobile/navigation.ts';
registerHooks({
 resolve(specifier,context,next){
  if(specifier==='$app/state')return {url:'data:text/javascript,export const page = {url:new URL("https://example.test/app")}',shortCircuit:true};
  if(specifier==='../footvers/client'||specifier==='./client'&&context.parentURL?.endsWith('/footvers/FootVersShell.svelte'))
    return next(specifier+'.ts',context);
  if(specifier.endsWith('.css'))return {url:'data:text/javascript,export default {}',shortCircuit:true};
  return next(specifier,context);
 },
 load(url,context,next){
  if(!url.endsWith('.svelte'))return next(url,context);
  const filename=fileURLToPath(url);
  return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};
 }
});
const {default:Shell}=await import('../src/lib/mobile/components/MobileShell.svelte');
const {default:Cover}=await import('../src/lib/mobile/components/MobileProfileCover.svelte');
function shellFor(role,props={}){
 return render(Shell,{props:{role,availableRoles:[role],activeTab:'home',userName:'Fixture',
  clubLogoUrl:'/verified-crest.png',children:createRawSnippet(()=>({render:()=>'<div>Fixture</div>'})),
  ...props}}).body;
}
test('all five roles retain exact tabs and expose their single role without promising a switch',()=>{
 for(const role of Object.keys(MOBILE_ROLE_DEFINITIONS)){
  const body=shellFor(role);
  assert.ok(body.includes(MOBILE_ROLE_DEFINITIONS[role].label));
  assert.match(body,/data-mobile-directory/);
  assert.match(body,/src="\/verified-crest.png"/);
  assert.deepEqual(Array.from(body.matchAll(/data-testid="bottom-tab-([^"]+)"/g),m=>m[1]),clubPrimaryTabs(role));
  assert.equal((body.match(/aria-current="page"/g)??[]).length,1);
 }
 assert.doesNotMatch(shellFor('parent',{availableRoles:['parent','fan']}),/aria-label="Αλλαγή ρόλου"|data-testid="role-switcher"|switch-role-/);
 assert.doesNotMatch(shellFor('parent',{guest:true}),/data-mobile-directory|data-testid="role-switcher"|switch-role-/);
});
test('School keeps its single current menu entry on either route',()=>{
 const body=shellFor('player',{activeTab:'hub'});
 assert.match(body,/<button[^>]*aria-current="location"[^>]*data-testid="bottom-tab-traininghub"/);
 assert.doesNotMatch(body,/desktop-tab-hub|class="bottom-nav[^"]*secondary-current/);
 const fan=shellFor('fan',{activeTab:'hub'});
 assert.match(fan,/<button[^>]*aria-current="location"[^>]*data-testid="bottom-tab-traininghub"/);
 assert.doesNotMatch(fan,/desktop-tab-hub/);
 assert.match(shellFor('parent',{activeTab:'hub'}),/<button[^>]*aria-current="page"[^>]*data-testid="desktop-tab-hub"/);
});
test('profile branding and an uploaded cover remain separate from any decorative effect',()=>{
 const cover=readFileSync(new URL('../src/lib/mobile/components/MobileProfileCover.svelte',import.meta.url),'utf8');
 assert.doesNotMatch(cover,/gradient\(|::after|box-shadow:|filter:/);
 assert.match(render(Cover,{props:{clubName:'FC',clubLogoUrl:'/club.png'}}).body,/src="\/club.png"/);
 assert.match(render(Cover,{props:{image:'/upload.png'}}).body,/src="\/upload.png"/);
});
test('desktop secondary navigation is exactly the active role allowlist minus primary, header actions and nested views',()=>{
 for(const role of Object.keys(MOBILE_ROLE_DEFINITIONS)){
  const extra=desktopSecondaryTabs(role);
  assert.deepEqual(extra,allowedTabs(role).filter(tab=>!primaryTabs(role).includes(tab)&&tab!=='profile'&&tab!=='notifications'&&!(tab==='hub'&&['player','fan'].includes(role))));
  assert.equal(new Set(extra).size,extra.length);
 }
});
test('desktop browser uses a full-width grid with one navigation landmark and compact bottom bar',()=>{
 const shell=readFileSync(new URL('../src/lib/mobile/components/MobileShell.svelte',import.meta.url),'utf8');
 assert.equal((shell.match(/<nav /g)||[]).length,1);
 assert.match(shell,/desktopSecondaryTabs\(role\)/);
 assert.match(shell,/\.desktop-extra-nav[^\n]*\{\s*display:none/);
 assert.match(shell,/\.bottom-nav\s*\{[^}]*position:fixed/);
 assert.match(shell,/@media\(min-width:1024px\)[\s\S]*?\.bottom-nav\s*\{[^}]*position:sticky/);
 assert.match(shell,/grid-template-columns:\d+px minmax\(0,1fr\)/);
 assert.match(shell,/\.mobile-content\s*\{[^}]*width:100%;[^}]*min-width:0/);
 for(const role of ['fan','player','parent'])assert.ok(desktopSecondaryTabs(role).includes('more'));
});

test('compact app drawer and desktop rail share the same role-scoped destinations and brand',()=>{
 const shell=readFileSync(new URL('../src/lib/mobile/components/MobileShell.svelte',import.meta.url),'utf8');
 const drawer=shell.match(/<dialog class="app-drawer"[\s\S]*?<\/dialog>/)?.[0];
 const rail=shell.match(/<nav class="bottom-nav"[\s\S]*?<\/nav>/)?.[0];
 assert.ok(drawer && rail);
 assert.match(shell,/aria-haspopup="dialog" aria-expanded=\{menuOpen\}/);
 assert.match(shell,/menuDialog\.showModal\(\)/);
 assert.match(drawer,/event\.key === 'Escape'.*closeMenu\(\)/);
 for(const [surface,compact] of [[drawer,true],[rail,false]]){
  assert.ok(surface.includes('{@render railBrand()}'));
  assert.ok(surface.indexOf('{@render railBrand()}') < surface.indexOf('{#each tabs as tab'));
  assert.ok(surface.includes(`{@render primaryItem(tab, ${compact})}`));
  assert.ok(surface.includes(`{@render sections(${compact})}`));
 }
 assert.match(shell,/\{#snippet sections\(compact: boolean\)\}[\s\S]+?\{#each visibleGroups as group[\s\S]+?\{#each group\.tabs as tab/);
 assert.match(shell,/\.bottom-nav \{ position:sticky;[^}]*height:100dvh;[^}]*overflow:auto;/);
});

test('menu search uses visible role labels, clears on Escape, and never opens an ambiguous destination',()=>{
 const shell=readFileSync(new URL('../src/lib/mobile/components/MobileShell.svelte',import.meta.url),'utf8');
 assert.match(shell,/\[\.\.\.tabs, \.\.\.desktopTabs\]\.filter\(tab => normalizedLabel\(menuLabel\(tab\)\)/);
 assert.match(shell,/if \(guest \|\| direct\.length \|\| !menuFilter\) return direct;\s*return menuTaskMatches/);
 assert.match(shell,/ContextHint label="Αναζήτηση στο μενού"/);
 assert.match(shell,/aria-label="Καθαρισμός αναζήτησης"/);
 assert.match(shell,/\{@render filterMenu\(true\)\}/);
 assert.match(shell,/\{@render filterMenu\(false\)\}/);
 assert.match(shell,/event\.key === 'Escape' && menuQuery[\s\S]*?event\.stopPropagation\(\);\s*menuQuery = ''/);
 assert.match(shell,/event\.key === 'Enter' && menuFilter && matches\.length === 1 && !busy/);
 assert.doesNotMatch(shell,/\b(?:fetch|localStorage|sessionStorage)\b/);
});

test('the School switch offers only the two views for the current learner, in one window',async()=>{
 const {default:School}=await import('../src/lib/mobile/components/MobileSchoolNavigation.svelte');
 for(const role of ['player','fan'])for(const activeTab of ['traininghub','hub']){
  const body=render(School,{props:{role,activeTab,onSelect:()=>{}}}).body;
  assert.equal((body.match(/<button\b/g)??[]).length,2);
  assert.equal((body.match(/aria-current="page"/g)??[]).length,1);
  assert.match(body,new RegExp('aria-current="page"[^>]*data-testid="school-view-'+activeTab+'"'));
  assert.match(body,/Η διαδρομή μου/);
  assert.match(body,role==='player'?/Η τάξη μου/:/Συνδρομές/);
  assert.doesNotMatch(body,role==='player'?/Συνδρομές/:/Η τάξη μου/);
  assert.doesNotMatch(body,/<a\b|target=/);
 }
});

test('both School assessments protect pending answers on Back, accept explicit departure and skip hash jumps',async()=>{
 const {protectSchoolAnswers}=await import('../src/lib/mobile/navigation.ts');
 for(const tab of ['traininghub','hub']){
  const url=new URL('https://fixture.test/app?tab='+tab);
  const leaving={from:{url},to:{url:new URL('/app?tab=more',url)},type:'popstate',willUnload:false};
  let prompts=0,cancels=0;
  const guard=(accept,extra={})=>protectSchoolAnswers({...leaving,...extra,cancel(){cancels++;}},()=>{prompts++;return accept;});
  guard(false);
  assert.deepEqual([prompts,cancels],[1,1]);
  guard(true);
  assert.deepEqual([prompts,cancels],[2,1]);
  guard(false,{to:{url:new URL('#question-2',url)}});
  assert.deepEqual([prompts,cancels],[2,1]);
  guard(true,{to:null,type:'leave',willUnload:true});
  assert.deepEqual([prompts,cancels],[2,2]);
 }
});
