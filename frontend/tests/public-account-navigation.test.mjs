import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

const source=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

test('public navigation keeps a local filter and existing login destinations',()=>{
  const login=source('routes/login/+page.svelte');
  for(const path of ['/app/login','/app','/contact','/privacy','/terms#terms-section-accounts'])
    assert.ok(login.includes('href="'+path+'"'),path);
  for(const filename of ['routes/login/+page.svelte','lib/public/LegalPage.svelte','lib/public/PolicyOutline.svelte']){
    const component=source(filename);
    assert.doesNotMatch(component,/fetch\(|localStorage|sessionStorage|\{@html|\.innerHTML/);
    const {warnings}=compile(component,{filename,generate:'client'});
    assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')||w.code==='non_reactive_update'),[]);
  }
});

test('both policy indexes preserve every section, number and link before hydration',async t=>{
  const hooks=registerHooks({
    resolve(specifier,context,next) {
      if(specifier==='./navigation' && context.parentURL?.endsWith('/PolicyOutline.svelte'))
        return next('./navigation.ts',context);
      return next(specifier,context);
    },
    load(url,context,next) {
      if(!url.endsWith('.svelte'))return next(url,context);
      const filename=fileURLToPath(url);
      const {js}=compile(readFileSync(filename,'utf8'),{filename,generate:'server'});
      return {format:'module',source:js.code,shortCircuit:true};
    }
  });
  t.after(()=>hooks.deregister());
  const {default:Outline}=await import('../src/lib/public/PolicyOutline.svelte');
  for(const [kind,count] of [['terms',10],['privacy',9]]){
    const route=source('routes/'+kind+'/+page.svelte');
    const copy=kind==='terms'?route:source('lib/public/privacy-policy.svelte');
    const sections=[...copy.matchAll(/<LegalSection [^>]+testid="([^"]+)"/g)].map(match=>match[1]);
    const contents=[...route.matchAll(/\['([^']+-section-[^']+)','([^']+)'\]/g)].map(match=>match.slice(1));
    assert.equal(new Set(sections).size,count);
    assert.deepEqual(contents.map(([id])=>id),sections);
    const html=render(Outline,{props:{contents}}).body;
    assert.deepEqual([...html.matchAll(/href="#([^"]+)"/g)].map(match=>match[1]),sections);
    assert.deepEqual([...html.matchAll(/<li value="(\d+)"/g)].map(match=>Number(match[1])),sections.map((_,i)=>i+1));
    assert.doesNotMatch(html,/<input/);
  }
});
