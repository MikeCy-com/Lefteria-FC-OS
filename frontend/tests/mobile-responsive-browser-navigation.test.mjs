import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {createRawSnippet} from 'svelte';
import {render} from 'svelte/server';
import {MOBILE_ROLE_DEFINITIONS,allowedTabs,primaryTabs,desktopSecondaryTabs} from '../src/lib/mobile/navigation.ts';
registerHooks({
 resolve(specifier,context,next){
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
  assert.match(body,/aria-label="Ο ρόλος μου/);
  assert.match(body,/data-mobile-directory/);
  assert.match(body,/src="\/verified-crest.png"/);
  assert.deepEqual(Array.from(body.matchAll(/data-testid="bottom-tab-([^"]+)"/g),m=>m[1]),primaryTabs(role));
  assert.equal((body.match(/aria-current="page"/g)??[]).length,1);
 }
 assert.match(shellFor('parent',{availableRoles:['parent','fan']}),/aria-label="Αλλαγή ρόλου"/);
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
