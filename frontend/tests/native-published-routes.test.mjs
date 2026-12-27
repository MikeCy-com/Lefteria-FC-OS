import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync,readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';
import { defaultNativeSectionLayout, isPublishedWebsitePage, validNativeSectionLayout, previousNativeLayout } from '../src/lib/public/website-pages.ts';

const club='lefteria_fc',academy='lefteria_fc_academy';
const routes=[
  ['academy',academy,'academy-enquiry'],
  ['news',club,'news-content'],['news',academy,'news-content'],
  ['contact',club,'contact-content'],['contact',academy,'contact-content'],
  ['events',club,'events-content'],['events',academy,'events-content'],
  ['shop',club,'shop-content']
];
function record(slug,owner,layout){
  return {organization_id:owner,slug,published_at:'2026-12-27T13:00:00Z',
    page:{title:'Published',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'paragraph',text:'Approved public block',url:null}],native_sections:layout}};
}
function install(){
  return registerHooks({
    resolve(name,context,next){
      if(name==='$app/state')return {url:'data:text/javascript,export const page={}',shortCircuit:true};
      if(name==='$app/navigation')return {url:'data:text/javascript,export const goto=()=>{},refreshAll=()=>{}',shortCircuit:true};
      if(name.startsWith('.')&&context.parentURL?.startsWith('file:')&&!/\.[a-z]+$/i.test(name)){
        const url=new URL(name+'.ts',context.parentURL);
        if(existsSync(url))return next(url.href,context);
      }
      return next(name,context);
    },
    load(url,context,next){
      if(url.endsWith('.css'))return {format:'module',source:'export {};',shortCircuit:true};
      if(url.endsWith('.svelte')){
        const filename=fileURLToPath(url);
        return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};
      }
      return next(url,context);
    }
  });
}

test('published native layouts protect forms, catalogues, anchors and owner boundaries',async t=>{
  const hooks=install();
  try{
    const {page}=await import('$app/state');
    for(const [route,owner,required] of routes){
      await t.test(route+' '+owner,async()=>{
        const {default:Screen}=await import('../src/routes/'+route+'/+page.svelte');
        const slug='canonical-'+route+'-sections';
        const defaults=defaultNativeSectionLayout(slug);
        const placements=defaults.placements.slice().reverse().map(p=>({...p,enabled:p.id!=='academy-stats'}));
        const layout={version:1,placements};
        const row=record(slug,owner,layout);
        assert.equal(isPublishedWebsitePage(row,owner),true);
        const site={organization_id:owner,club:null,teams:[],academy_groups:[],news:[],fixtures:[]};
        const data={site,organization:owner,navigationGroups:[],available:true,sectionsAvailable:false,
          contactLead:null,initialSubject:'',reference:null,referenceUnavailable:false,
          newsScope:owner,newsAvailable:true,news:{total:0,items:[]},page:1,category:'',editorialBlocks:row.page.blocks,
          kind:'events',cards:[],scope:null,eventTypes:[],eventType:'all',when:'upcoming',
          catalogAvailable:true,tickets:[],products:[],tab:'merchandise'};
        const draw=(published)=>{
          page.data={websitePages:{[owner]:[published]}};
          page.url=new URL('https://fixture.test/'+route);
          return render(Screen,{props:{data}}).body;
        };
        const html=draw(row);
        const order=value=>[...value.matchAll(/data-native-section="([^"]+)"/g)].map(([,id])=>id);
        assert.deepEqual(order(html),placements.filter(p=>p.enabled).map(p=>p.id));
        assert.equal(html.split('Approved public block').length,2);
        if(route==='academy'||route==='contact')assert.match(html,/<form/);
        if(route==='academy'){
          assert.match(html,/id="academy-fixtures"/);
          assert.match(html,/id="groups"/);
          assert.doesNotMatch(html,/data-testid="academy-stats"/);
        }
        const hidden=record(slug,owner,{version:1,placements:placements.map(p=>p.id==='editorial'?{...p,enabled:false}:p)});
        assert.doesNotMatch(draw(hidden),/Approved public block/);
        for(const id of route==='academy'?[required,'academy-groups','academy-fixtures']:[required]){
          const invalid={version:1,placements:placements.map(p=>p.id===id?{...p,enabled:false}:p)};
          assert.equal(validNativeSectionLayout(slug,invalid),false);
          const safe=draw(record(slug,owner,invalid));
          assert.ok(order(safe).includes(id));
        }
        for(const bad of [{...row,organization_id:owner===club?academy:club},{...row,published_at:null}]){
          assert.deepEqual(order(draw(bad)).filter(id=>id!=='editorial'),defaults.placements.filter(p=>p.id!=='editorial').map(p=>p.id));
        }
      });
    }
  }finally{hooks.deregister();}
});

test('news SSR shares the same approved collection as its section layout',async()=>{
  const hooks=registerHooks({
    resolve(name,context,next){
      if(name==='../../lib/server/public-content')return {
        url:'data:text/javascript,'+encodeURIComponent('export const loadPublicNews=async url=>({organization:url.searchParams.get("organization_id")});'),shortCircuit:true};
      if(name==='../../lib/server/website-pages')return {
        url:'data:text/javascript,'+encodeURIComponent('export const readWebsitePages=()=>{throw Error("unexpected second CMS read")};'),shortCircuit:true};
      if(name==='../../lib/public/native-editorial-regions')return next(name+'.ts',context);
      return next(name,context);
    }
  });
  try {
    const {load}=await import('../src/routes/news/+page.server.ts');
    const slug='canonical-news-sections';
    const row=record(slug,academy,defaultNativeSectionLayout(slug));
    const websitePages={[academy]:[row],[club]:[]};
    for(const owner of [club,academy]){
      const url=new URL('https://fixture.test/news?organization_id='+owner);
      const data=await load({url,parent:async()=>({websitePages})});
      assert.deepEqual(data.editorialBlocks,owner===academy?row.page.blocks:[]);
    }
  } finally {hooks.deregister();}
});

test('previous layout restores only visibility and order to the matching owner and route',()=>{
  const slug='canonical-home-sections',draft=defaultNativeSectionLayout(slug);
  draft.shop_window={starts_on:'2026-12-01',ends_on:'2026-12-31',artwork:'catalog'};
  draft.match_report={fixture_slug:'current-fixture',article_slug:'current-story'};
  const previous=structuredClone(draft.placements);
  [previous[1],previous[2]]=[previous[2],previous[1]];
  previous[1].enabled=false;
  previous[1].title='Never return older content';
  const row={organization_id:club,slug,previous_placements:previous,previous_layout_at:'2026-12-20T13:00:00Z'};
  const before=structuredClone({row,draft});
  const restored=previousNativeLayout(row,club,slug,draft);
  assert.equal(validNativeSectionLayout(slug,restored),true);
  assert.deepEqual(restored,{...draft,placements:previous.map(({id,enabled})=>({id,enabled}))});
  assert.deepEqual({row,draft},before);
  assert.equal(previousNativeLayout(row,academy,slug,draft),null);
  assert.equal(previousNativeLayout(row,club,'canonical-news-sections',draft),null);
  assert.equal(previousNativeLayout({...row,previous_layout_at:null},club,slug,draft),null);
  for(const invalid of [null,[null],previous.slice(1),[{id:'hero',enabled:false},...previous.slice(1)]]){
    assert.equal(previousNativeLayout({...row,previous_placements:invalid},club,slug,draft),null);
  }
  assert.deepEqual(previousNativeLayout({...row,previous_placements:[]},club,slug,null),defaultNativeSectionLayout(slug));
});

test('restore action stays under the write grant and never saves or publishes automatically',()=>{
  const source=readFileSync(new URL('../src/routes/admin/website-pages/+page.svelte',import.meta.url),'utf8');
  const button=source.split('{#if canWrite && previousLayout && selected?.previous_layout_at}')[1]?.split('{/if}')[0];
  assert.match(button,/disabled=\{saving\}/);
  assert.match(button,/draft.native_sections=structuredClone/);
  assert.doesNotMatch(button,/\b(save|publish|fetch|request)\(/);
});
