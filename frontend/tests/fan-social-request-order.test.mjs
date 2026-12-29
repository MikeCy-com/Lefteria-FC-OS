import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {stripTypeScriptTypes} from 'node:module';
import {compile} from 'svelte/compiler';
import {fanSocialId} from '../src/lib/mobile/fan-social.ts';
import {freshMix} from '../src/lib/mobile/fan-feed-mix.ts';

const source=readFileSync(new URL('../src/lib/mobile/components/MobileFanSocial.svelte',import.meta.url),'utf8');
test('fan feed ordering repair compiles and disables More while refreshing',()=>{
  compile(source,{filename:'MobileFanSocial.svelte',generate:'client'});
  compile(source,{filename:'MobileFanSocial.svelte',generate:'server'});
  assert.ok(source.includes('class="load-more" disabled={loading||loadingMore}'));
});
function deferred(){let resolve,reject;const promise=new Promise((a,b)=>{resolve=a;reject=b});return{promise,resolve,reject}}
function harness(source,strip,edit=false){
  const start=source.indexOf('  async function load(){'),end=source.indexOf('  function unavailable(',start);
  const cursor=source.indexOf('  let reelCursor=',start),guard=source.indexOf('  const hasMore=',cursor);
  const a=source.indexOf('  function openComposer('),z=source.indexOf('  function closeComposer('),end2=source.indexOf('\n  function reveal(',z);
  assert.ok(start>=0&&cursor>start&&guard>cursor&&end>guard&&a>end&&z>a&&end2>z,'Missing feed handlers');
  const handlers=strip(source.slice(start,cursor)+'\n'+source.slice(a,end2));
  // Re-evaluate the component's derived guard with the latest cursor for each click.
  const pagination=strip(source.slice(guard,end));
  const feeds=[],details=[];
  const controller={getFanSocialFeed(view,offset,author){const d=deferred();feeds.push({offset,...d});return d.promise;},getFanSocialPost(id){const d=deferred();details.push({id,...d});return d.promise;}};
  const params={get:k=>edit?({write:'1',post:'11111111-1111-4111-8111-111111111111'}[k]??null):null};
  const api=new Function('controller','params','fanSocialId','freshMix',`
    let alive=true,loadVersion=0,editorVersion=0,loading=false,loadingMore=false,next=1,limit=8,error='',publicError='',order=[],posts=[{id:'old-root'}],publications=[],reels=[],officials=[],member=null,composer=false,editPost=null,request=null,adVersion=0,adRequest=null,adLease=null,adError='';
    let session=null,ballots={},reelCursor=null,confirmDelete=null,reelComments=null,likingReel=null,reporting=null,sharing=null,notice='';
    const view='mine',author=null,topic=null,shared=null,official=null,viewport=null,cards=[];
    const day=false,showDay=false,activity=false,activityList=false,mail=false,collection=false;
    const fail=cause=>cause.message,href=()=>'',onNavigate=()=>{},scheduleAdDeadline=()=>{},refreshAdvertisements=()=>{};
    const retainSlide=()=>{},freezeVisible=()=>{},$derived=value=>value;
    ${handlers}
    function nextPage(){
      ${pagination}
      return more();
    }
    return {load,more:nextPage,closeComposer,manualOpen:openComposer,dispose:()=>{alive=false;loadVersion++;},snapshot:()=>({posts:posts.map(x=>x.id),next,limit,loading,loadingMore,error,composer,editPost})};
  `)(controller,params,fanSocialId,freshMix);
  return {...api,feeds,details,async feed(i,ids,next_offset=null){if(!feeds[i])throw Error('Missing feed '+i);feeds[i].resolve({items:ids.map(id=>({id})),next_offset});for(let j=0;j<10;j++)await Promise.resolve()},async detail(i,post){if(!details[i])throw Error('Missing detail '+i);details[i].resolve(post);for(let j=0;j<8;j++)await Promise.resolve()},async deny(i,message){details[i].reject(new Error(message));for(let j=0;j<8;j++)await Promise.resolve()}};
}
const cases=[
  ["old pagination success after refresh is ignored",false,async(h,check)=>{const a=h.more(),b=h.load();await h.feed(1,['fresh'],7);await b;await h.feed(0,['stale'],null);await a;check(h.snapshot().posts.join()==='fresh'&&h.snapshot().next===7)}],
  ["stale page rejection cannot change refreshed errors",false,async(h,check)=>{const a=h.more(),b=h.load();await h.feed(1,['fresh'],7);await b;h.feeds[0].reject(new Error('stale'));await a;check(h.snapshot().error==='')}],
  ["More cannot issue old cursor while a refresh is pending",false,async(h,check)=>{const a=h.load();void h.more();check(h.feeds.length===1);await h.feed(0,['fresh'],7);await a;}],
  ["old finally cannot unlock a replacement page",false,async(h,check)=>{const a=h.more(),b=h.load();await h.feed(1,['fresh'],7);await b;const c=h.more();check(h.feeds.length===3&&h.feeds[2].offset===7);await h.feed(0,['stale'],null);await a;check(h.snapshot().loadingMore===true&&h.snapshot().next===7);await h.feed(2,['fresh','more'],null);await c;check(h.snapshot().posts.join()==='fresh,more'&&!h.snapshot().loadingMore)}],
  ["ordinary page deduplicates and advances",false,async(h,check)=>{const a=h.more();await h.feed(0,['old-root','more'],9);await a;check(h.snapshot().posts.join()==='old-root,more'&&h.snapshot().next===9&&!h.snapshot().loadingMore)}],
  ["a completed cursor cannot start another page",false,async(h,check)=>{const a=h.more();await h.feed(0,['last']);await a;await h.more();check(h.feeds.length===1&&h.snapshot().next===null)}],
  ["disposed page cannot append",false,async(h,check)=>{const a=h.more();h.dispose();await h.feed(0,['stale'],null);await a;check(h.snapshot().posts.join()==='old-root')}],
  ["newer edit denial beats old owned response",true,async(h,check)=>{const a=h.load();await h.feed(0,[]);const b=h.load();await h.feed(1,[]);await h.deny(1,'denied');await b;await h.detail(0,{id:'old',own:true,revision:1});await a;check(!h.snapshot().composer&&h.snapshot().error==='denied')}],
  ["newer owned edit cannot be overwritten by older revision",true,async(h,check)=>{const a=h.load();await h.feed(0,[]);const b=h.load();await h.feed(1,[]);await h.detail(1,{id:'new',own:true,revision:2});await b;await h.detail(0,{id:'old',own:true,revision:1});await a;check(h.snapshot().editPost?.revision===2)}],
  ["older edit denial cannot replace valid editor status",true,async(h,check)=>{const a=h.load();await h.feed(0,[]);const b=h.load();await h.feed(1,[]);await h.detail(1,{id:'new',own:true,revision:2});await b;await h.deny(0,'stale');await a;check(h.snapshot().composer&&h.snapshot().error==='')}],
  ["manual editor intent wins over a pending deep-link reply",true,async(h,check)=>{const a=h.load();await h.feed(0,[]);h.manualOpen({id:'manual',revision:4});await h.detail(0,{id:'old',own:true,revision:1});await a;check(h.snapshot().editPost?.id==='manual')}],
  ["closing an editor invalidates a pending deep-link reply",true,async(h,check)=>{const a=h.load();await h.feed(0,[]);h.manualOpen({id:'manual'});h.closeComposer();await h.detail(0,{id:'old',own:true});await a;check(!h.snapshot().composer)}]
];
for(const [name,edit,run] of cases)test(name,async()=>run(harness(source,stripTypeScriptTypes,edit),value=>assert.ok(value)));
