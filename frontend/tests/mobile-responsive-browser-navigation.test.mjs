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
test('a secondary page retains its parent context and the exact desktop destination',()=>{
 const body=shellFor('player',{activeTab:'hub'});
 assert.match(body,/<button[^>]*aria-current="location"[^>]*data-testid="bottom-tab-traininghub"/);
 assert.match(body,/<button[^>]*aria-current="page"[^>]*data-testid="desktop-tab-hub"/);
 assert.match(body,/class="bottom-nav[^"]*secondary-current/);
});
test('profile branding and an uploaded cover remain separate from any decorative effect',()=>{
 const cover=readFileSync(new URL('../src/lib/mobile/components/MobileProfileCover.svelte',import.meta.url),'utf8');
 assert.doesNotMatch(cover,/gradient\(|::after|box-shadow:|filter:/);
 assert.match(render(Cover,{props:{clubName:'FC',clubLogoUrl:'/club.png'}}).body,/src="\/club.png"/);
 assert.match(render(Cover,{props:{image:'/upload.png'}}).body,/src="\/upload.png"/);
});
test('desktop secondary navigation is exactly the active role allowlist minus primary and header actions',()=>{
 for(const role of Object.keys(MOBILE_ROLE_DEFINITIONS)){
  const extra=desktopSecondaryTabs(role);
  assert.deepEqual(extra,allowedTabs(role).filter(tab=>!primaryTabs(role).includes(tab)&&tab!=='profile'&&tab!=='notifications'));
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
