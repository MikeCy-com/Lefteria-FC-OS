import assert from 'node:assert/strict';
import {mkdtemp,rm,writeFile} from 'node:fs/promises';
import {basename,join} from 'node:path';
import {fileURLToPath} from 'node:url';

// A disposable loopback component route, like the existing guest reference.
// Never publish this route, use a real session, or contact a live provider.
export async function mountStudioReference(){
  const folder=await mkdtemp(join(fileURLToPath(new URL('../src/routes/',import.meta.url)),'studio-reference-'));
  const close=()=>rm(folder,{recursive:true,force:true});
  try{
    await writeFile(join(folder,'+page.svelte'),`<script>
  import StudioAssignment from '../../lib/playerx/StudioAssignment.svelte';
</script>
<StudioAssignment session="px1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" onExpired={()=>{}}/>`);
    return {path:'/'+basename(folder),close};
  }catch(error){await close();throw error;}
}
export async function verifyStudioFocus(browser,origin,path){
  assert.equal(new URL(origin).hostname,'127.0.0.1');
  const context=await browser.newContext({viewport:{width:390,height:844},serviceWorkers:'block'});
  const page=await context.newPage();
  const code='0123456789ABCDEF',week='2026-12-28';
  const base={week_start:week,fixed_position:false,position:null,version:null,title:null,objective:null,size:null,code:null,expires_at:null};
  const calls=[];
  let pending;
  try{
    await page.route('**/api/playerx/reading/assignment',async route=>{
      const body=route.request().postDataJSON();calls.push(body);
      assert.equal(route.request().method(),'POST');
      if(calls.length===1)return route.fulfill({json:base});
      await new Promise(resolve=>{pending=async(status,data)=>{try{await route.fulfill({status,json:data});}finally{resolve();}};});
    });
    const answer=async(status,data)=>{
      await page.waitForFunction(()=>true);
      for(let i=0;!pending&&i<200;i++)await new Promise(r=>setTimeout(r,25));
      assert.ok(pending,'Expected held assignment request');
      const release=pending;pending=undefined;await release(status,data);
    };
    await page.goto(origin+path);
    const heading=page.getByRole('heading',{name:'Η άσκηση της εβδομάδας'});
    const select=page.getByRole('combobox',{name:'Διάλεξε θέση'});
    const issue=page.getByRole('button',{name:'Κωδικός για Unity →'});
    const copy=page.getByRole('button',{name:'Αντιγραφή κωδικού'});
    const refresh=page.getByRole('button',{name:'Ανανέωση'});
    const focus=locator=>locator.evaluate(el=>document.activeElement===el);
    const awaitFocus=async locator=>{
      await locator.waitFor();
      for(let i=0;i<100;i++){if(await focus(locator))return;await new Promise(r=>setTimeout(r,20));}
      assert.fail('Expected focus on '+await locator.textContent());
    };
    await select.waitFor();await select.focus();await select.selectOption('midfielder');
    await page.getByRole('status').filter({hasText:'Ελέγχουμε'}).waitFor();
    await awaitFocus(heading);assert.equal(await select.count(),0);
    const assignment={...base,position:'midfielder',version:7,title:'Πάσα στον χώρο',objective:'Δες τον χώρο.',size:7};
    await answer(200,assignment);
    await awaitFocus(select);
    await issue.focus();await page.keyboard.press('Enter');
    await page.getByRole('status').filter({hasText:'Ελέγχουμε'}).waitFor();
    await awaitFocus(heading);assert.equal(await page.locator('code').count(),0);
    await answer(200,{...assignment,code,expires_at:new Date(Date.now()+60_000).toISOString()});
    await awaitFocus(copy);
    await refresh.focus();await page.keyboard.press('Enter');
    await page.getByRole('status').filter({hasText:'Ελέγχουμε'}).waitFor();
    assert.equal(await page.locator('code').count(),0,'Old transfer code must disappear during refresh');
    await awaitFocus(heading);await answer(503,{});
    await page.getByRole('alert').filter({hasText:'Η εβδομάδα δεν φορτώθηκε'}).waitFor();
    await awaitFocus(refresh);assert.equal(await page.locator('code').count(),0);
    assert.deepEqual(calls.map(x=>[x.position,x.version]),[[null,null],['midfielder',null],['midfielder',7],[null,null]]);
  }finally{
    await context.close();
  }
}
