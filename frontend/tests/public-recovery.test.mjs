import test from 'node:test';
import assert from 'node:assert/strict';
import { registerHooks } from 'node:module';
import { existsSync,readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

test('public navigation keeps admin access private and preserves legacy redirects and safe recovery',async()=>{
  const state='data:text/javascript,'+encodeURIComponent('export const page={status:500,error:{message:"sentinel-private-error"},url:new URL("https://fixture.test/academy")};');
  const hook=registerHooks({
    resolve(specifier,context,next){
      if(specifier==='$app/state')return {url:state,shortCircuit:true};
      if(specifier.startsWith('.')&&!/\.[a-z]+$/i.test(specifier)&&context.parentURL?.includes('/src/')){
        const path=new URL(specifier+'.ts',context.parentURL);if(existsSync(path))return next(path.href,context);
      }
      return next(specifier,context);
    },
    load(url,context,next){
      if(url.endsWith('.css'))return {format:'module',source:'export {};',shortCircuit:true};
      if(url.endsWith('.svelte')){const filename=fileURLToPath(url);return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};}
      return next(url,context);
    }
  });
  try{
    const {default:ErrorPage}=await import('../src/routes/+error.svelte');
    const html=render(ErrorPage).body;
    assert.match(html,/Φόρτωση ξανά/);assert.match(html,/data-sveltekit-reload/);
    assert.doesNotMatch(html,/href="\/admin\/login"/);assert.doesNotMatch(html,/sentinel-private-error|Internal Error/);
    const {page}=await import(state);page.status=404;
    assert.match(render(ErrorPage).body,/Η σελίδα δεν βρέθηκε/);
    page.url=new URL('https://fixture.test/app/missing');
    const appError=render(ErrorPage).body;
    assert.match(appError,/href="\/app"/);
    assert.doesNotMatch(appError,/href="\/academy"/);
    page.status=503;
    page.url=new URL('https://fixture.test/events?when=past&type=open_day&source=sentinel-private-error');
    const recovery=render(ErrorPage);
    assert.match(recovery.head,/noindex/);
    assert.match(recovery.body,/Οι εκδηλώσεις δεν φορτώθηκαν/);
    assert.match(recovery.body,/Εκδηλώσεις Ακαδημίας/);
    assert.match(recovery.body,/Εκδηλώσεις πρώτης ομάδας/);
    assert.match(recovery.body,/href="\/events\?scope=academy&amp;when=past&amp;type=open_day"/);
    assert.match(recovery.body,/href="\/events\?scope=first_team&amp;when=past&amp;type=open_day"/);
    assert.doesNotMatch(recovery.body,/sentinel-private-error/);
    page.url=new URL('https://fixture.test/events?scope=academy&when=upcoming&type=camp');
    const scoped=render(ErrorPage).body;
    assert.match(scoped,/Εκδηλώσεις όλου του συλλόγου/);
    assert.match(scoped,/href="\/events\?when=upcoming&amp;type=camp"/);
    assert.doesNotMatch(scoped,/href="\/events\?scope=academy/);
    for (const type of ['Ανοικτή προπόνηση','Open Day','Κύπελλο & Γιορτή']) {
      page.url=new URL('https://fixture.test/events?scope=first_team&when=past');
      page.url.searchParams.set('type',type);
      const target=new URLSearchParams({scope:'academy',when:'past',type});
      assert.ok(render(ErrorPage).body.includes('/events?'+target.toString().replaceAll('&','&amp;')),type);
    }
    for (const type of ['  ','x'.repeat(65),'\x7f']) {
      page.url=new URL('https://fixture.test/events');
      page.url.searchParams.set('type',type);
      assert.doesNotMatch(render(ErrorPage).body,/href="\/events\?/);
    }
    for (const [status,path] of [[503,'/events/cup'],[503,'/admin'],[503,'/app'],[404,'/events'],[400,'/events'],[503,'/events?when=x'],[503,'/events?scope=other'],[503,'/events?type=%0a'],[503,'/events?type=camp&type=trial']]){
      page.status=status;page.url=new URL(path,'https://fixture.test');
      assert.doesNotMatch(render(ErrorPage).body,/href="\/events\?|Οι εκδηλώσεις δεν φορτώθηκαν/);
    }
    page.status=404;
    page.url=new URL('https://fixture.test/academy');
    for(const [route,location]of[['fixtures','/team?tab=results'],['calendar','/team?tab=schedule'],['venues','/team?tab=venues'],['staff','/team?tab=overview']]){
      const {load}=await import(`../src/routes/${route}/+page.server.ts`);
      assert.throws(()=>load(),error=>error.status===308&&error.location===location);
    }
    const {default:Navigation}=await import('../src/lib/public/PublicNavigation.svelte');
    const navigation=render(Navigation,{props:{club:null,groups:[]}}).body;
    assert.doesNotMatch(navigation,/href="\/admin\/login"|public-menu-admin/);
    assert.ok(navigation.includes('href="/app"') && navigation.includes('data-testid="public-account-link"'));
    const {default:Footer}=await import('../src/lib/public/PublicFooter.svelte');
    const footer=render(Footer,{props:{club:null}}).body;
    assert.doesNotMatch(footer,/data-testid="footer-admin-link"|href="\/admin\/login"/);
    const {default:Access}=await import('../src/routes/login/+page.svelte');
    const access=render(Access,{props:{data:{site:null,branding:null,navigationGroups:[],available:false,organization:'lefteria_fc'}}}).body;
    assert.doesNotMatch(access,/href="\/admin\/login"/);assert.match(access,/href="\/app\/login"/);
    assert.doesNotMatch(access,/type="password"|type="email"|name="password"|sentinel/);
  }finally{hook.deregister();}
});
