import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import test from 'node:test';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';

const fixture=new URL('./ZevWorkspaceFixture.svelte',import.meta.url).href;
const controller=new URL('../src/lib/admin/controller.ts',import.meta.url).href;
const moduleUrl=source=>({url:'data:text/javascript,'+encodeURIComponent(source),shortCircuit:true});

// Render the actual layout and its nested workspace with a synthetic signed-in
// session. No access to cookies, a DOM, a microphone, or a running server.
test('only an authorized admin has one shared assistant and persistent sidebar Catreen outside the header',async()=>{
  const hooks=registerHooks({
    resolve(specifier,context,next){
      if(specifier===fixture)return {url:fixture,shortCircuit:true};
      if(specifier==='$app/env')return moduleUrl('export const browser=false;');
      if(specifier==='$app/navigation')return moduleUrl('export function beforeNavigate(){} export function goto(){}');
      if(specifier==='$app/state')return moduleUrl('export const page={};');
      if(specifier.endsWith('.css'))return moduleUrl('');
      if(specifier.endsWith('/controller.ts')&&context.parentURL?.endsWith('/admin/+layout.svelte')){
        return moduleUrl(`export {ADMIN_AUTH_CONTEXT} from '${controller}';
          import {page} from '$app/state';
          export function createAdminAuthController(){
            const state={status:page.session?'authenticated':'anonymous',session:page.session,sessionGeneration:1};
            return {subscribe(fn){fn(state);return ()=>{};},getState(){return state;}};
          }`);
      }
      return next(specifier,context);
    },
    load(url,context,next){
      if(!url.endsWith('.svelte'))return next(url,context);
      const filename=fileURLToPath(url);
      const source=url===fixture?`
        <script>
          import Layout from '../src/routes/admin/+layout.svelte';
          import Workspace from '../src/lib/admin/AdminWorkspace.svelte';
          import {page} from '$app/state';
        </script>
        <Layout>{#if page.session}<Workspace session={page.session} onLogout={()=>{}} onRefresh={()=>{}}/>{/if}</Layout>
      `:readFileSync(filename,'utf8');
      return {format:'module',source:compile(source,{filename,generate:'server'}).js.code,shortCircuit:true};
    }
  });
  try{
    const {default:Root}=await import(fixture);
    const {page}=await import('$app/state');
    const owner={id:'11111111-1111-4111-8111-111111111111',name:'Fixture',username:'fixture',role:'super_admin',
      permissions:['*:*'],organizations:[{id:'lefteria_fc',name:'FC'},{id:'lefteria_fc_academy',name:'Academy'}]};
    const view=(url,user=owner)=>{
      page.url=new URL(url,'https://fixture.test');
      page.session=user?{user,expires_at:'2100-01-01T00:00:00Z'}:null;
      return render(Root).body;
    };
    const home=view('/admin');
    assert.match(home,/data-testid="admin-zev-home"/);
    assert.doesNotMatch(home,/data-testid="zev-mini-toggle"/);
    assert.equal(home.match(/data-testid="catreen-host"/g)?.length,1);
    assert.equal(home.match(/data-testid="catreen-sidebar-slot"/g)?.length,1);
    assert.equal(home.match(/data-testid="admin-assistant"/g)?.length,1);
    for(const url of ['/admin?view=overview','/admin/settings','/admin/playerx','/admin/playerx/quizzes']){
      const html=view(url);
      assert.equal(html.match(/data-testid="admin-assistant"/g)?.length,1);
      assert.equal(html.match(/data-testid="catreen-host"/g)?.length,1);
      assert.equal(html.match(/data-testid="catreen-sidebar-slot"/g)?.length,1);
      assert.doesNotMatch(html,/<header[^>]*>(?:(?!<\/header>)[\s\S])*data-testid="catreen-toggle"/);
      assert.doesNotMatch(html,/data-testid="zev-mini-brain"/);
      assert.match(html,/<aside[^>]*id="zev-mini-panel"[^>]*hidden/);
      assert.doesNotMatch(html,/data-testid="(?:zev-voice-panel|admin-zev-home)"/);
    }
    for(const user of [null,{...owner,role:'manager'},{...owner,permissions:['news:*']},
      {...owner,organizations:owner.organizations.slice(0,1)}]){
      assert.doesNotMatch(view('/admin',user),/data-testid="(?:catreen-|zev-mini-|admin-zev-home|zev-voice-panel)/);
    }
    for(const url of ['/admin/login','/admin/pos/terminal','/admin/social']){
      assert.doesNotMatch(view(url),/data-testid="(?:catreen-|zev-mini-|admin-assistant|zev-voice-panel)/);
    }
  }finally{hooks.deregister();}
});
