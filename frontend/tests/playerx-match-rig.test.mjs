import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {PerspectiveCamera,Texture,Vector3} from 'three';
import {parseHumanoid,squadFactory,teamColours} from '../src/lib/playerx/match/HumanoidLoader.js';
import {humanoidPlayer} from '../src/lib/playerx/match/HumanoidPlayer.js';
import {motionMixer,locomotion,fadeSeconds} from '../src/lib/playerx/match/PlayerAnimator.js';
import {createMatch} from '../src/lib/playerx/match/Match.js';
import {createFootballPlayerGeometry} from '../src/lib/football/players.ts';
import {playerXBoots} from '../src/lib/playerx/boots.ts';
import {steer} from '../src/lib/playerx/match/TeamAI.js';

// GLTFLoader decodes the real binary attributes, skin and clips. Only image
// pixels and drawing the shirt number require browser APIs in this Node test.
const pngs=[];
const paints=new Proxy({},{get:()=>()=>{}});
const resources={geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
  canvasMap(width,height,draw){draw(paints);return {map:new Texture()};}};
const bytes=readFileSync(new URL('../src/lib/playerx/match/assets/player.glb',import.meta.url));
const saved=[globalThis.self,globalThis.createImageBitmap];
globalThis.self=globalThis;
globalThis.createImageBitmap=async blob=>{pngs.push(blob.size);return {width:1,height:1};};
const asset=await parseHumanoid(bytes.buffer.slice(bytes.byteOffset,bytes.byteOffset+bytes.length),resources);
[globalThis.self,globalThis.createImageBitmap]=saved;

test('22 isolated skeletons retain both topologies, independent morphs and the same PBR surfaces',()=>{
  const game=createMatch(11),create=squadFactory(asset,resources);
  const squad=game.players.map(create),players=squad.map(a=>a.model);
  assert.equal(pngs.length,5);
  assert.equal(new Set(players.map(a=>a.mesh.skeleton)).size,22);
  assert.equal(new Set(players.map(a=>a.head)).size,22);
  assert.equal(new Set(players.map(a=>a.mesh.morphTargetInfluences)).size,22);
  assert.equal(new Set(players.map(a=>a.mesh.geometry)).size,1);
  assert.equal(new Set(players.map(a=>a.mesh.material[2].map)).size,22);
  for(const a of players){
    assert.equal(a.mesh.geometry.index.count,16679*3);
    assert.equal(a.distantMesh.geometry.index.count,4475*3);
    assert.equal(a.mesh.skeleton,a.distantMesh.skeleton);
    assert.equal(a.mesh.skeleton.bones.length,16);
    assert.equal(a.head.parent.name,'neck');
    let count=0;
    a.group.traverse(n=>{
      if(!n.isMesh)return;
      count++;assert.ok(n.isSkinnedMesh&&n.castShadow&&n.receiveShadow);
      assert.equal(n.geometry.groups.length,10);
      for(const name of ['skin','hands','boots','hair','eyes']){
        const m=n.material.find(m=>m.name===name);
        assert.ok(m.isMeshStandardMaterial&&m.map?.isTexture);
      }
    });
    assert.equal(count,2);
  }
  for(const i of [1,2,3,7,9,10]){
    const red=players[i].mesh.material,blue=players[i+11].mesh.material;
    for(const [j,m] of red.entries()){
      if(['jersey','sleeves','shorts'].includes(m.name))assert.notEqual(m,blue[j]);
      else{
        assert.equal(m.map,blue[j].map);assert.ok(m.color.equals(blue[j].color));
      }
    }
    assert.ok(red[3].color.r>red[3].color.b);
    assert.ok(blue[3].color.b>blue[3].color.r);
    assert.equal(red[7].name,'boots');assert.equal(red[7],blue[7]);
    assert.equal(red.length,10,'Studs and uppers use one shared material');
  }
  assert.notEqual(teamColours.blue,teamColours.red);
  players[0].head.rotation.y=.5;
  assert.equal(players[1].head.rotation.y,0);
});

test('the shipped match uses the practice boots and sock weights for every format and keeper',()=>{
  const map=asset.scene.getObjectByName('near').material[7].map;
  const jpeg=readFileSync(new URL('../static/football/players/playerx-boots.jpg',import.meta.url));
  assert.ok(bytes.includes(jpeg));assert.equal(bytes.indexOf(jpeg),bytes.lastIndexOf(jpeg));
  assert.ok(bytes.includes('Football 3 Colors by f3c'));
  assert.ok(bytes.length<=1927464);
  for(const level of ['near','distant']){
    const g=asset.scene.getObjectByName(level).geometry;
    const source=createFootballPlayerGeometry(resources,level,playerXBoots);
    assert.deepEqual(g.index.array,source.index.array);
    for(const slot of [5,7]){
      const {start,count}=g.groups[slot];
      for(const i of new Set(g.index.array.subarray(start,start+count))){
        for(const name of ['position','skinIndex','skinWeight']){
          const a=g.attributes[name],b=source.attributes[name];
          for(let k=0;k<a.itemSize;k++)assert.ok(Math.abs(a.getComponent(i,k)-b.getComponent(i,k))<1e-6);
        }
        const u=g.attributes.uv,v=source.attributes.uv;
        assert.equal(u.getX(i),v.getX(i));assert.ok(Math.abs(u.getY(i)+v.getY(i)-1)<1e-6);
      }
    }
  }
  for(const size of [5,7,9,11]){
    const squad=createMatch(size).players.map(squadFactory(asset,resources));
    assert.equal(squad.length,2*size);
    assert.equal(squad.filter(({model})=>model.identity.kit==='keeper').length,2);
    for(const {model} of squad)for(const mesh of [model.mesh,model.distantMesh]){
      assert.equal(mesh.material[7].map,map);
      assert.equal(mesh.skeleton.bones[10],model.leftLeg.end);
      assert.equal(mesh.skeleton.bones[13],model.rightLeg.end);
    }
  }
});

test('direction weights are continuous, normalized and responsive to lateral velocity',()=>{
  assert.deepEqual(locomotion(),[1,0,0,0,0,0]);
  assert.deepEqual(locomotion(0,7.55),[0,0,0,1,0,0]);
  assert.equal(locomotion(-3,0)[4],1);assert.equal(locomotion(3,0)[5],1);
  for(let speed=-8;speed<=8;speed+=.037){
    const w=locomotion(speed,2),next=locomotion(speed+.0001,2);
    assert.ok(w.every((v,i)=>v>=-1e-8&&v<=1&&Math.abs(v-next[i])<.001));
    assert.ok(Math.abs(w.reduce((a,b)=>a+b)-1)<1e-9);
  }
});

test('the 150 ms action fade samples real joints and leaves the other player and paused stride unchanged',()=>{
  const game=createMatch(7),player=game.control,make=squadFactory(asset,resources);
  const a=make(player),b=make(game.players[3]);
  const mix=motionMixer(a.model.group,asset.animations);
  player.vel.z=3;player.motion.phase=2;
  mix.sample(player,1,0,.2);
  const jogTime=mix.tracks[1].time;
  const angle=b.model.leftArm.root.quaternion.clone();
  assert.ok(a.model.leftArm.root.quaternion.angleTo(angle)>.1);
  for(const [name,key] of [['Kick','kickAt'],['Pass','kickAt'],['Tackle','tackleAt'],['GoalkeeperDive','diveAt']]){
    player.kick=name==='Pass'?'pass':'shot';player[key]=1;
    const track=mix.tracks.find(t=>t.getClip().name===name);
    mix.sample(player,1+fadeSeconds*.5,0,.075);
    assert.ok(Math.abs(track.getEffectiveWeight()-.5)<.00001);
    mix.sample(player,1+fadeSeconds,0,.075);
    assert.ok(track.getEffectiveWeight()>.99999);
    const pose=a.model.rightArm.root.quaternion.clone();
    mix.sample(player,1+fadeSeconds,0,0);
    assert.ok(pose.equals(a.model.rightArm.root.quaternion));
    mix.sample(player,2,0,.01);assert.equal(track.getEffectiveWeight(),0);
    assert.equal(mix.tracks[1].time,jogTime);player[key]=-10;
  }
  assert.ok(b.model.leftArm.root.quaternion.equals(angle));
  mix.dispose();
});

test('gaze is limited, a turn banks the body, and foot contacts follow the same skeleton at both distances',()=>{
  const game=createMatch(11),p=game.players[2],create=squadFactory(asset,resources);
  const person=create(p),actor=humanoidPlayer(p,person),camera=new PerspectiveCamera();
  const {model,neck}=person;
  game.ball.pos.copy(p.pos).add(new Vector3(3,.1,-4));camera.position.copy(p.pos);
  for(let i=0;i<24;i++)actor.render(game,camera,.016);
  assert.ok(neck.rotation.y>0&&neck.rotation.y<.31);
  assert.ok(model.head.rotation.y>0&&model.head.rotation.y<.6);
  assert.ok(model.mesh.visible&&!model.distantMesh.visible);
  const boot=model.leftLeg.end.getWorldPosition(new Vector3());
  camera.position.z+=30;actor.render(game,camera,0);
  assert.ok(!model.mesh.visible&&model.distantMesh.visible);
  assert.ok(model.leftLeg.end.getWorldPosition(new Vector3()).distanceTo(boot)<.000001);
  assert.ok(boot.y>=.073&&boot.y<.1);
  p.vel.set(6,0,0);
  for(let i=0;i<12;i++){
    steer(game,p,1,5,.01);actor.render(game,camera,.01);
  }
  assert.ok(Math.abs(model.body.rotation.z)>.02);
  actor.dispose();
});

test('planted boot stays close to the same patch of turf throughout a running contact',()=>{
  const m=createMatch(7),p=m.players[2],camera=new PerspectiveCamera();
  const a=humanoidPlayer(p,squadFactory(asset,resources)(p));
  p.vel.set(4,0,0);p.motion.stride=1;p.motion.pace=4/5.5;p.motion.phase=.1;
  const pts=[];
  for(let i=0;i<14;i++){
    steer(m,p,4,0,.01);a.render(m,camera,.01);
    pts.push(a.model.leftLeg.end.getWorldPosition(new Vector3()));
  }
  assert.ok(pts.every(v=>v.y>.07&&v.y<.10));
  assert.ok(pts[0].distanceTo(pts.at(-1))<.035);
  a.dispose();
});

test('decoded player textures close once on disposal, a rejected rig, and cancellation mid-parse',async()=>{
  const saved=[globalThis.self,globalThis.createImageBitmap];
  try{
    globalThis.self=globalThis;
    for(const mode of ['dispose','reject','abort']){
      const controller=new AbortController(),images=[],textures=new Set();
      globalThis.createImageBitmap=async()=>{
        const image={width:1,height:1,count:0,close(){this.count++;}};
        images.push(image);
        if(mode==='abort')controller.abort();
        return image;
      };
      const input=Buffer.from(bytes);
      if(mode==='reject'){
        const at=input.indexOf('"name":"neck"');
        assert.ok(at>0);input.write('"name":"gone"',at);
      }
      const promise=parseHumanoid(input.buffer.slice(input.byteOffset,input.byteOffset+input.length),
        {...resources,texture:t=>textures.add(t)},controller.signal);
      if(mode==='dispose'){
        await promise;assert.equal(images.length,5);
        assert.ok(images.every(b=>b.count===0));
        for(const t of textures)t.dispose();
        assert.ok(images.every(b=>b.count===1));
      }else await assert.rejects(promise,mode==='reject'?/Incomplete PlayerX rig/:{name:'AbortError'});
      controller.abort();
      for(const t of textures)t.dispose();
      assert.ok(images.length>=4);assert.ok(images.every(b=>b.count===1));
    }
  }finally{[globalThis.self,globalThis.createImageBitmap]=saved;}
});
