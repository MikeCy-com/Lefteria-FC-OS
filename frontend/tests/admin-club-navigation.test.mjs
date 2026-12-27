import test from 'node:test';
import assert from 'node:assert/strict';
import {stripTypeScriptTypes} from 'node:module';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=file=>readFileSync(new URL('../src/'+file,import.meta.url),'utf8');
const editor=read('lib/admin/ClubEditor.svelte'),route=read('routes/admin/club/+page.svelte');
function extract(source,start,end){
  const first=source.indexOf(start),last=source.indexOf(end,first);
  assert.ok(first>=0&&last>first);
  return stripTypeScriptTypes(source.slice(first,last));
}

test('the club editor keeps local section navigation and uses only the existing profile controller',()=>{
  for(const [name,text] of [['ClubEditor',editor],['ClubRoute',route]]){
    assert.deepEqual(compile(text,{filename:name+'.svelte',generate:'client'}).warnings.map(w=>w.code),[]);
    assert.doesNotMatch(text,/localStorage|sessionStorage|fetch\(|\{@html/);
  }
  // The new image surface must be the one canonical managed-reference
  // preview, not a generic external URL or arbitrary image request.
  assert.doesNotMatch(route,/<img/);
  assert.equal((editor.match(/<img\b/g)??[]).length,1);
  assert.match(editor,/\{#if managedWebsiteMediaUrl\(\$controller\.draft\[field\.key\]\)\}\s*<figure class="club-image-preview">\s*<img src=\{\$controller\.draft\[field\.key\]\}[^>]*referrerpolicy="no-referrer"/);
  assert.match(editor,/controller\.uploadImage\(/);
  assert.match(editor,/aria-current=\{page.url.hash/);
  assert.match(editor,/href="#club-sections"/);
  assert.match(editor,/\$controller.editing && \$controller.canWrite/);
});

test('section markers compare only editable fields and distinguish saved nulls and numeric years',()=>{
  const sectionState=extract(editor,'  type Section =','  let feedback');
  const getChanged=new Function('$controller','CLUB_SOCIAL_FIELDS',`
    const $derived={by:callback=>callback()};
    ${sectionState}
    return changed.map(section=>section.id);
  `);
  const club={name:'Club',founded:2024,history:null,phone:null,social_links:{facebook:'https://example.invalid'}};
  const draft={name:'Club',founded:'2024',motto:'',history:'',phone:'',social_links:{facebook:club.social_links.facebook}};
  const state={dirty:true,profile:{club},draft};
  const readChanges=()=>getChanged(state,['facebook']);
  for(const field of ['greek_name','city','country','address','email','website','logo_url','stadium_image_url','description'])draft[field]='';
  assert.deepEqual(readChanges(),[]);
  draft.history='story';draft.social_links.facebook='';draft.phone='123';draft.name='Other';
  assert.deepEqual(readChanges(),['identity','contact','story','social']);
  state.profile=null;assert.deepEqual(readChanges(),[]);
});

test('discard and conflict reload require a real confirmation and cannot run while saving',()=>{
  const code=extract(editor,'  function discard(', '  async function save(');
  const state={dirty:true,saving:false},calls=[];
  let confirmed=false;
  const discard=new Function('$controller','controller','window',code+';return discard;')(state,
    {load:()=>calls.push('load'),cancel:()=>calls.push('cancel')},
    {confirm:()=>{calls.push('confirm');return confirmed;}});
  discard(false);discard(true);
  assert.deepEqual(calls,['confirm','confirm']);
  confirmed=true;state.saving=true;discard(true);discard(false);
  assert.equal(calls.length,2);
  state.saving=false;discard(true);discard(false);
  assert.deepEqual(calls.slice(2),['confirm','load','confirm','cancel']);
  state.dirty=false;discard(false);
  assert.equal(calls.length,7);
});

test('pending save blocks leaving the profile while fragment changes and access teardown proceed',()=>{
  const code=extract(route,'  beforeNavigate(', '  onDestroy(');
  const state={dirty:true,saving:true},auth={status:'authenticated'},events=[];
  const h=new Function('editor','$auth','auth','confirmDiscard',`
    let navigate;
    const browser=true,beforeNavigate=fn=>{navigate=fn;};
    ${code}
    return {navigate,logout};
  `)({getState:()=>state},auth,{logout:()=>events.push('logout')},()=>{events.push('confirm');return false;});
  const go=(url,willUnload=false)=>h.navigate({from:{url:new URL('https://fixture.invalid/admin/club')},
    to:{url:new URL(url,'https://fixture.invalid')},willUnload,cancel:()=>events.push('cancel')});
  go('/admin/club#club-story');
  assert.deepEqual(events,[]);
  go('/admin/settings');go('/admin/club?new=1');go('/admin/club',true);h.logout();
  assert.deepEqual(events,['cancel','cancel','cancel']);
  state.dirty=false;go('/admin/settings'); // An upload can be in flight before a draft is dirty.
  assert.equal(events.at(-1),'cancel');
  assert.equal(events.length,4);
  state.dirty=true;state.saving=false;go('/admin/settings');
  assert.deepEqual(events.slice(4),['confirm','cancel']);
  auth.status='anonymous';go('/admin/login');
  assert.equal(events.length,6);
});
