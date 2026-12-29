import test from 'node:test';
import assert from 'node:assert/strict';
import {stripTypeScriptTypes} from 'node:module';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');
const feed=read('AppAnnouncements'),archive=read('AnnouncementArchive'),banner=read('AnnouncementBanner');
const functions=(source,from,to)=>{
  const start=source.indexOf(from),end=source.indexOf(to,start);
  assert.ok(start>=0&&end>start);
  return stripTypeScriptTypes(source.slice(start,end));
};

test('announcement surfaces use only the private client and local, scoped controls',()=>{
  for(const [name,text] of [['AppAnnouncements',feed],['AnnouncementArchive',archive],['AnnouncementBanner',banner]]){
    assert.deepEqual(compile(text,{filename:name+'.svelte',generate:'client'}).warnings.map(w=>w.code),[]);
    assert.doesNotMatch(text,/localStorage|sessionStorage|fetch\(|\{@html/);
  }
  assert.match(archive,/team===notice\.organization_id\+'\/'\+notice\.group_id/);
  assert.match(feed,/document\.hasFocus\(\)/);
  assert.match(feed,/intersectionRatio>=0\.75/);
  assert.match(feed,/if\(reactionRequest\)await reactionRequest\.catch/);
  assert.match(banner,/URL\.revokeObjectURL/);
  assert.match(banner,/object-fit:contain/);
});

test('hidden archive loses private rows and search and ignores late responses',async()=>{
  const refresh=functions(archive,'  let pending=false;', '  onMount(');
  const old=Promise.withResolvers(),calls=[];
  const h=new Function('controller',`
    let document={visibilityState:'visible'},revision=0,offset=20,team='current',search='private',page=null,failed=false;
    ${refresh}
    return {read:(visible,signal)=>{document.visibilityState=visible?'visible':'hidden';return refresh(signal);},
      state:()=>({page,team,search,failed})};
  `)({getAnnouncementArchive:offset=>{calls.push(offset);return calls.length===1?old.promise:Promise.reject();}});
  const pending=h.read(true);
  await h.read(true,{aborted:false});
  assert.deepEqual(calls,[20],'A background refresh must not duplicate a pending archive read');
  await h.read(false);
  old.resolve({announcements:[{title:'Old'}]});await pending;
  assert.deepEqual(h.state(),{page:null,team:'',search:'',failed:false});
  assert.deepEqual(calls,[20]);
  await h.read(true);
  assert.deepEqual(calls,[20,20]);
  assert.equal(h.state().failed,true);
  assert.equal(h.state().page,null);
});

test('re-entry verifies organization and group against a fresh directory before restoring the selected page',async()=>{
  const directory=functions(feed,'  async function loadDirectory(', '  async function chooseRoom(');
  const current={organization_id:'lefteria_fc',group_id:'team',name:'Current'};
  const other={...current,organization_id:'lefteria_fc_academy'};
  const start=new Function('controller',`
    let requestNumber=0,alive=true,loading=false,busy=false,error=null,rooms=[],selected=null,announcements=[],nextOffset=null;
    let reactionFor,reacting,downloading,targetMessage,previousOffsets,currentOffset;
    const calls=[],fault=e=>e.message,loadFeed=(...args)=>calls.push(args);
    ${directory}
    return {loadRooms,calls};
  `);
  for(const allowed of [false,true]){
    const h=start({getChatRooms:async()=>allowed?[other,current]:[other]});
    await h.loadRooms({owner:current.organization_id,group:current.group_id,offset:50,trail:[0],findTarget:false});
    assert.deepEqual(h.calls,allowed?[[current,50,[0],false]]:[]);
  }
});

test('hiding during pagination or notification lookup resumes the intended request after a fresh room check',async()=>{
  const saved=functions(feed,'  function selectedPage(', '  async function refresh(');
  const directory=functions(feed,'  async function loadDirectory(', '  function readKey(');
  const start=new Function('controller','room','initialAnnouncementId',`
    let requestNumber=0,alive=true,loading=false,busy=false,error=null,rooms=[room],selected=room,announcements=[],nextOffset=null;
    let reactionFor=null,reacting=null,downloading=null,targetMessage,previousOffsets=[],currentOffset=0,readError=null;
    const initialOrganization=room.organization_id,initialGroup=room.group_id,singleNotice=false;
    const tick=async()=>{},document={getElementById:()=>null},fault=e=>e.message;
    ${saved}
    ${directory}
    return {start:()=>loadFeed(room,initialAnnouncementId?0:50,initialAnnouncementId?[]:[0],!!initialAnnouncementId),
      hide:()=>{requestNumber++;pendingPage=selectedPage();rooms=[];selected=null;announcements=[];},
      resume:()=>loadRooms(pendingPage),snapshot:()=>({announcements,currentOffset,previousOffsets,error})};
  `);
  const room={organization_id:'lefteria_fc',group_id:'team'};
  for(const id of [null,'ann_'+'1'.repeat(32)]){
    const paused=Promise.withResolvers(),offsets=[];
    const h=start({getChatRooms:async()=>[{...room}],getAppAnnouncements:async(current,offset)=>{
      offsets.push(offset);
      if(offsets.length===1)return paused.promise;
      assert.notEqual(current,room);
      return offset===0?{announcements:[],next_offset:50}:{announcements:[{id}],next_offset:null};
    }},room,id);
    const first=h.start();h.hide();await h.resume();
    paused.resolve({announcements:[{id:'expired'}],next_offset:null});await first;
    await new Promise(resolve=>setImmediate(resolve));
    assert.deepEqual(offsets,id?[0,0,50]:[50,50]);
    assert.deepEqual(h.snapshot(),{announcements:[{id}],currentOffset:50,previousOffsets:[0],error:null});
  }
});

test('late PDF resolution never creates a URL after hiding, switching groups or unmounting',async()=>{
  const file=functions(feed,'  async function downloadFile(', '  async function toggleReaction(');
  const start=new Function('controller',`
    const document={visibilityState:'visible'},notice={id:'a'},media={kind:'attachment',id:'file'};
    let selected={},alive=true,busy=false,reacting=null,downloading=null,actionFault=null,requestNumber=1,created=0;
    const announcements=[notice],URL={createObjectURL(){created++;throw Error('unexpected URL');}};
    ${file}
    return {start:()=>downloadFile(notice,media),created:()=>created,hide:()=>document.visibilityState='hidden',
      unmount:()=>alive=false,switchRoom:()=>selected={}};
  `);
  for(const transition of ['hide','unmount','switchRoom']){
    const pending=Promise.withResolvers();
    const h=start({getAppAnnouncementMedia:()=>pending.promise});
    const result=h.start();
    h[transition]();pending.resolve(new Blob());await result;
    assert.equal(h.created(),0);
  }
});
