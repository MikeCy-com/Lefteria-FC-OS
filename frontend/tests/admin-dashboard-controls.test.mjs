import test,{after} from 'node:test';
import assert from 'node:assert/strict';
import {registerHooks} from 'node:module';
import {readFileSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';

const hook=registerHooks({load(url,context,next){
  if(!url.endsWith('.svelte'))return next(url,context);
  const filename=fileURLToPath(url);
  const {js,warnings}=compile(readFileSync(filename,'utf8'),{filename,generate:'server'});
  assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')),[]);
  return {format:'module',source:js.code,shortCircuit:true};
}});
after(()=>hook.deregister());
const {default:Tile}=await import('../src/lib/admin/AdminStatTile.svelte');
const {default:Bar}=await import('../src/lib/admin/AdminFilterBar.svelte');
const {default:Progress}=await import('../src/lib/admin/AdminProgress.svelte');

test('tiles distinguish unavailable data, actual zero, toggles, action buttons and internal navigation',()=>{
  const html=props=>render(Tile,{props:{label:'Σελίδες',icon:'bag',value:0,...props}}).body;
  assert.match(html({}),/>0<\/strong>/);
  assert.doesNotMatch(html({}),/Μη διαθέσιμο|<button|<a /);
  const unavailable=html({value:null,hint:'Δεν εκκρεμεί έλεγχος',highlight:true});
  assert.match(unavailable,/Μη διαθέσιμο/);
  assert.doesNotMatch(unavailable,/Δεν εκκρεμεί|highlight/);
  assert.match(html({href:'/admin/finance'}),/data-sveltekit-reload/);
  assert.doesNotMatch(html({href:'?section=business',reload:false}),/data-sveltekit-reload/);
  assert.match(html({pressed:false,onclick(){}}),/aria-pressed="false"/);
  assert.doesNotMatch(html({onclick(){}}),/aria-pressed/);
});

test('filter buttons expose exactly one selection, preserve a count of zero and respect the saving lock',()=>{
  const props={label:'Πραγματική παρουσία',items:[{id:'all',label:'Όλοι',count:3},{id:'missing',label:'Εκκρεμούν',count:0}],
    selected:'missing',disabled:true,onSelect(){}};
  const {body}=render(Bar,{props});
  assert.match(body,/role="group" aria-label="Πραγματική παρουσία"/);
  assert.equal(body.match(/aria-pressed="true"/g)?.length,1);
  assert.equal(body.match(/aria-pressed="false"/g)?.length,1);
  assert.equal(body.match(/<button[^>]* disabled/g)?.length,2);
  assert.match(body,/>0<\/span>/);
});

test('progress bars use real denominators and omit unknown or inconsistent ratios',()=>{
  const show=(value,total)=>render(Progress,{props:{label:'Καταχωρίσεις',value,total}}).body;
  for(const [value,total] of [[0,0],[1,0],[-1,2],[4,3],[NaN,3]])
    assert.doesNotMatch(show(value,total),/<progress/);
  for(const value of [0,2,3])
    assert.match(show(value,3),new RegExp('<progress aria-label="Καταχωρίσεις" value="'+value+'" max="3"'));
});
