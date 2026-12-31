import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import * as THREE from 'three';
import {mountStand,decodeStand} from '../src/lib/playerx/stadium.ts';
import {fieldFor,formats} from '../src/lib/playerx/match/formats.ts';
import {boardRotation} from '../src/lib/playerx/stadium-ribbon.ts';
import {BOARD_OWNER,BOARD_SLUG,boardSettings,initialBoards,validBoardFeed} from '../src/lib/playerx/board-settings.ts';
import {isHomepageEditorialSlug} from '../src/lib/public/website-pages.ts';
import {activeBoards,boardRequest,boardResponse} from '../src/lib/server/stadium-boards.ts';
import {publishedChoices} from '../src/lib/public/website-campaigns.ts';
import {loadSceneModules} from '../src/lib/mobile/football-iq-venue-loader.ts';

const data=readFileSync(new URL('../src/lib/playerx/modern.pxb',import.meta.url));
test('only the optimized stadium sectors ship, all vertices finite and 16-bit indices in range',()=>{
  const parts=decodeStand(data,105,65);
  assert.ok(data.length<400000);
  assert.equal(new Set(parts.map(p=>p.sector*2+p.roof)).size,16);
  assert.ok(parts.reduce((n,p)=>n+p.indices.length/3,0)<270000);
  for(const p of parts){
    const count=p.positions.length/3;
    assert.ok(count<65536&&p.indices.every(i=>i<count));
    assert.ok(p.positions.every(x=>Number.isFinite(x)&&Math.abs(x)<112));
  }
  assert.throws(()=>decodeStand(data.subarray(0,200),105,65));
});
const r={geometry:v=>v,material:v=>v,mesh:(g,m,s)=>{const v=new THREE.Mesh(g,m);s.add(v);return v;}};
for(const size of formats)test(size+'v'+size+' portrait, TV, pro and low orbit rays reach play',()=>{
  const {x,z}=fieldFor(size),scene=new THREE.Scene();
  const update=mountStand(scene,r,x*2,z*2,data);
  scene.updateMatrixWorld();
  const eye=new THREE.Vector3(),aim=eye.clone(),direction=eye.clone(),hit=eye.clone();
  const ray=new THREE.Ray();
  function clear(){
    update(eye);
    const length=eye.distanceTo(aim);
    ray.set(eye,direction.subVectors(aim,eye).normalize());
    let remaining=0;
    for(const child of scene.children)if(child.visible){
      remaining++;
      const crossing=ray.intersectBox(child.geometry.boundingBox,hit);
      assert.ok(!crossing||hit.distanceTo(eye)>length,child.name+' hides play from '+eye.toArray());
    }
    assert.ok(remaining>0);
  }
  for(const aspect of [9/16,16/9])for(const zoom of [.8,1,1.45]){
    const k=({5:.93,7:1,9:1.06,11:1.18})[size]*Math.min(1.63,Math.max(1,1.1/aspect))/zoom;
    for(const a of [-1,-.5,0,.5,1])for(const b of [-1,-.75,-.5,-.25,0,.25,.5,.75,1]){
      aim.set(a*(x-1),.2+.116*.42,b*(z-.6));
      eye.set(aim.x*.83,14.2*k,aim.z+19.2*k);
      clear();
    }
  }
  for(const d of [5.7,32,48,64])for(const h of [8,25,48,78])for(const angle of [0,20,40,90,180,270]){
    const el=h*Math.PI/180,yaw=angle*Math.PI/180;
    for(const side of [-1,0,1]){
      aim.set(side*(x-1),1.02,side*(z-.6));
      eye.set(d*Math.cos(el)*Math.sin(yaw),d*Math.sin(el),d*Math.cos(el)*Math.cos(yaw)).add(aim);
      clear();
    }
  }
  update(eye.set(0,1.63,0));
  assert.ok(scene.children.every(n=>n.visible));
  scene.children.forEach(n=>n.geometry.dispose());
  scene.children[0].material.dispose();
});
const feed={organization_id:BOARD_OWNER,time_zone:'Asia/Nicosia',generated_at:'2026-12-31T12:45:00Z',
  sponsors:['Δοκιμή','PlayerX'].map((name,i)=>({name,id:'ad'+i,organization_id:BOARD_OWNER,public_slug:'entry-'+i,logo_url:'/api/uploads/sponsors/ad'+i+'.png'}))};
const slots=(await publishedChoices(feed,BOARD_OWNER,'sponsor')).map(({key})=>
  ({key,start:'2026-12-31',end:'2026-12-31',audience:'all_ages',theme:'gold'}));
const settings={...initialBoards(),active:true,slots};
const page=cfg=>({organization_id:BOARD_OWNER,slug:BOARD_SLUG,published_at:feed.generated_at,
  page:{title:'LED',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
    blocks:[{type:'paragraph',text:JSON.stringify(cfg),url:null}]}});
test('Academy-only slots, all-ages approvals, exact versions and Cyprus midnight',async()=>{
  assert.equal(isHomepageEditorialSlug(BOARD_SLUG),true);
  const p=page(settings),active=await activeBoards([p],feed);
  assert.deepEqual(active.cards.map(c=>c.text),['Δοκιμή','PlayerX']);
  assert.ok(validBoardFeed(active));
  assert.doesNotMatch(JSON.stringify(active),/uploads|sponsors|organization|key|id|https:/);
  for(const pages of [[],[p,p],[{...p,organization_id:'lefteria_fc'}],[{...p,published_at:null}],
    [page({...settings,active:false})],[{...p,slug:'canonical-home-sections'}]]){
    assert.deepEqual((await activeBoards(pages,feed)).cards,[]);
  }
  for(const changed of [{organization_id:'lefteria_fc'},{time_zone:'UTC'},{generated_at:'2026-12-31T22:00:00Z'},
    {sponsors:[]},{sponsors:feed.sponsors.map(s=>({...s,organization_id:'lefteria_fc'}))},
    {sponsors:feed.sponsors.map(s=>({...s,logo_url:'https://example.invalid/a.png'}))},
    {sponsors:feed.sponsors.map(s=>({...s,name:s.name+'x'}))}]){
    assert.deepEqual((await activeBoards([p],{...feed,...changed})).cards,[]);
  }
  const last=await activeBoards([p],{...feed,generated_at:'2026-12-31T21:59:54Z'});
  assert.equal(last.ttl,5);
  for(const bad of [{seconds:0},{seconds:31},{seconds:6.5},{extra:1},{effect:'run'},{active:'yes'},
    {slots:[...slots,...slots]},{slots:[{...slots[0],audience:'adults'}]},{slots:[{...slots[0],start:'2027-01-01'}]},
    {slots:[{...slots[0],theme:'script'}]},{slots:[]}]){
    assert.equal(boardSettings(JSON.stringify({...settings,...bad})),null);
  }
});
test('boards are explicit JSON only, a failed read returns neutral and playback cannot outlive expiry',async()=>{
  const url=new URL('https://school.invalid/playerx?boards=1');
  const req=(accept='application/json')=>new Request(url,{headers:{accept}});
  assert.equal(boardRequest(url,req()),true);
  for(const path of ['/playerx','/playerx/__data.json?boards=1','/playerx?boards=1&org=other'])
    assert.equal(boardRequest(new URL(path,url),req()),false);
  for(const accept of ['*/*','text/html'])assert.equal(boardRequest(url,req(accept)),false);
  const response=await boardResponse(async()=>{throw Error('offline');});
  assert.equal(response.headers.get('vary'),'Accept');
  assert.match(response.headers.get('cache-control'),/no-store/);
  assert.deepEqual((await response.json()).cards,[]);
  const current=await activeBoards([page(settings)],feed),player=boardRotation();
  player.install(current,0);
  assert.equal(player.frame(0,0,false).card.text,'Δοκιμή');
  assert.ok(player.frame(7700,7.7,false).blend>0);
  assert.equal(player.frame(7800,0,true).blend,0);
  assert.equal(player.frame(8200,.5,false).card.text,'PlayerX');
  assert.equal(player.frame(45001,0,false).card.text,'PLAYERX');
  assert.equal(validBoardFeed({...current,cards:[{text:'<bad>',theme:'gold'}]}),false);
});

test('optional venue chunk failure preserves the canonical playable 3D scene',async()=>{
  const scene={kind:'canonical'},venue={kind:'modern'};
  let attempts=0;
  const loadVenue=async()=>{attempts++;return venue;};
  assert.deepEqual(await loadSceneModules(false,async()=>scene,loadVenue),[scene,undefined]);
  assert.equal(attempts,0,'graded sessions must never load the PlayerX venue');
  assert.deepEqual(await loadSceneModules(true,async()=>scene,loadVenue),[scene,venue]);
  assert.equal(attempts,1);
  assert.deepEqual(await loadSceneModules(true,async()=>scene,async()=>{throw Error('offline chunk');}),[scene,undefined]);
  assert.deepEqual(await loadSceneModules(true,async()=>scene,()=>{throw Error('module setup');}),[scene,undefined]);
  await assert.rejects(loadSceneModules(true,async()=>{throw Error('renderer unavailable');},loadVenue),/renderer unavailable/);
});
