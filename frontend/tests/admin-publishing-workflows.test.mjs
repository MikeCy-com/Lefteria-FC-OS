import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const source=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
const route=name=>source('routes/admin/'+name+'/+page.svelte');
const media=source('lib/admin/PublishedMediaBrowser.svelte');

test('settings and publishing controls compile in browser and server modes',()=>{
  for(const [name,component] of [...['settings','news','media','website-pages'].map(name=>[name,route(name)]),['media-browser',media]]){
    for(const generate of ['client','server']){
      const {warnings}=compile(component,{generate,filename:name+'.svelte'});
      assert.deepEqual(warnings.map(w=>w.code),[],name);
    }
  }
});

test('settings jump options have focusable sections and no provider actions',()=>{
  const page=route('settings');
  const options=Array.from(page.matchAll(/<option value="([^"]+-settings)"/g),match=>match[1]);
  const targets=Array.from(page.matchAll(/<section [^>]*id="([^"]+-settings)" tabindex="-1"/g),match=>match[1]);
  assert.ok(options.length>0);
  assert.deepEqual(options,targets);
  assert.match(page,/target.focus\(\{preventScroll:true\}\)/);
  assert.doesNotMatch(page,/fetch\(/);
});

test('published news search is page-local and cannot replace an open article',()=>{
  const page=route('news');
  assert.match(page,/articles\.filter\(item=>!queryText/);
  assert.match(page,/void organization;void offset;\s*search=''/);
  assert.match(page,/each visibleArticles as item \(item.id\)/);
  assert.ok(page.includes("action=editingId===item.id?'Επιστροφή στο άρθρο'"));
  assert.ok(page.includes("aria-label={action+' · '+item.title}"));
  assert.ok(page.includes('<IconAction action="view" label={action}'));
  assert.ok(page.includes('onclick={event=>void showArticle(item.id,event.currentTarget)}'));
  assert.match(page,/disabled=\{!!editingId&&editingId!==item.id\}/);
  assert.match(page,/if\(!editingId\)\{\s*editingId=id/);
  assert.match(page,/onClose=\{closeArticle\}/);
});

test('page status filters keep the selected editor independent and media recovery remains read only',()=>{
  const cms=route('website-pages');
  assert.match(cms,/publicationFilter==='published'\?!!page.published:!page.published/);
  const reset=cms.match(/function resetPageFilters\(\)\{([^}]+)\}/)?.[1];
  assert.match(reset,/pageQuery=''/);
  assert.doesNotMatch(reset,/selected|draft|clearDraft|libraryOpen/);
  assert.match(media,/if\(category==='news'\)newsRefresh\+\+;else refresh\+\+/);
  assert.match(media,/resetFilters\(\);newsLimit=100/);
  assert.match(media,/asset.organization_id===organization/);
  assert.doesNotMatch(media,/method:|FormData/);
});
