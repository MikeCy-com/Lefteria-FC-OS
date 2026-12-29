import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {createFootballAthletes} from '../src/lib/mobile/football-iq-athlete.ts';
import {poseRecordedPlayers,practiceCloseView} from '../src/lib/mobile/football-iq-film-pose.ts';
import {practiceExample,momentsOf} from '../src/lib/mobile/football-iq-rehearsal.ts';
import {practiceScenario} from '../src/lib/mobile/football-iq-practice.ts';
import {guardTouchline} from '../src/lib/mobile/football-iq-tracking.ts';
import {directReplay} from '../src/lib/mobile/football-iq-director.ts';
import {sampleFilm} from '../src/lib/mobile/football-iq-film.ts';
import {scenarioToWorld} from '../src/lib/mobile/football-iq-input.ts';
import {BALL_RADIUS} from '../src/lib/football/ball-size.ts';
const make=createFootballAthletes({
  geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
  standard:(color,params)=>new THREE.MeshStandardMaterial({color,...params}),
  canvasMap:()=>({map:new THREE.Texture()}),imageMap:()=>new THREE.Texture()
});
const pitch=practiceScenario(),actors=new Map(pitch.actors.map(a=>[a.id,make(a)]));
const keys=practiceExample(),contacts=momentsOf(keys).filter(e=>e.action!=='goal');
function draw(ms){
  const film=sampleFilm(keys,ms),p=scenarioToWorld(film.frame.ball,pitch);
  const ball=new THREE.Vector3(p.x,film.height,p.z);
  poseRecordedPlayers(film,pitch,actors,'touchline',null,ball);
  for(const a of actors.values()){a.group.updateMatrixWorld(true);a.mesh.skeleton.update();}
  return {film,ball};
}
function members(mesh,slot){
  const g=mesh.geometry,{start,count}=g.groups[slot];
  return new Set(g.index.array.subarray(start,start+count));
}
function contactDistance(mesh,ball,sign){
  const v=new THREE.Vector3(),body=mesh.geometry.attributes.position;
  let gap=Infinity;
  for(const i of members(mesh,7)){
    if(Math.sign(body.getX(i))!==sign)continue;
    mesh.getVertexPosition(i,v).applyMatrix4(mesh.matrixWorld);
    gap=Math.min(gap,v.distanceTo(ball));
  }
  return gap-BALL_RADIUS;
}

const world=node=>node.getWorldPosition(new THREE.Vector3());
const levels=['mesh','distantMesh'];
function actorAt(at){
  const {film,ball}=draw(at),id=film.frame.carrier??film.frame.practice.from;
  return {film,ball,model:actors.get(id),pose:film.poses.find(p=>p.id===id)};
}

test('either instep meets the displayed ball on both meshes, including a dropping cross',()=>{
  const sides=new Set();
  assert.deepEqual(contacts.map(e=>e.action),['pass','first-touch','cross','first-touch','shot']);
  for(const event of contacts){
    const {model,pose,ball}=actorAt(event.at);
    const sign=event.action==='first-touch'?pose.work.receiveBoot.sign:pose.plant.sign;
    sides.add(sign);
    for(const level of levels){
      const gap=contactDistance(model[level],ball,sign);
      assert.ok(Math.abs(gap)<.012,`${level} at ${event.at} ms has gap ${gap} m`);
    }
  }
  assert.equal(sides.size,2);
});

test('the heel draws back, the opposite foot plants early and the shot follows through',()=>{
  const {at}=contacts.find(e=>e.action==='shot'),{pose,model}=actorAt(at);
  const [kick,support]=pose.plant.sign<0?[model.leftLeg,model.rightLeg]:[model.rightLeg,model.leftLeg];
  const anchor=world(support.end),impact=world(kick.end);
  const setup=draw(at-100).film.poses.find(p=>p.id===pose.id);
  assert.ok(setup.work.backswing>.95&&world(kick.end).y>impact.y+.15);
  for(const offset of [-55,-33,-10,0,20,60,96]){
    draw(at+offset);
    assert.ok(world(support.end).distanceTo(anchor)<.002,`support ankle at ${offset}`);
    assert.ok(Math.abs(world(model.leftLeg.root).distanceTo(world(model.rightLeg.root))-.202)<1e-6);
  }
  assert.ok(world(kick.end).distanceTo(impact)>.4&&world(kick.end).y>impact.y+.16);
});

test('jersey and waistband move together and poses are stable on a reverse seek',()=>{
  const model=actors.values().next().value;
  for(const level of levels){
    const mesh=model[level],{position,skinWeight,skinIndex}=mesh.geometry.attributes;
    const seam=[...members(mesh,4)].filter(i=>position.getY(i)>.9);
    assert.ok(seam.length>10);
    for(const i of seam){
      let torso=0;
      for(let j=4*i;j<4*i+4;j++)if(skinIndex.array[j]===0)torso+=skinWeight.array[j];
      assert.ok(torso>.999,`${level} split at waistband ${i} (${torso})`);
    }
  }
  function matrices(ms){
    draw(ms);
    return [...actors.values()].flatMap(a=>Array.from(a.mesh.skeleton.boneMatrices));
  }
  const times=[0,1255,2350,2610,3125,3362,3892,5325,5580,5692,5796];
  const forward=times.map(matrices);
  for(const i of times.keys())assert.ok(forward[i].every(Number.isFinite));
  for(let i=times.length-1;i>=0;i--)assert.deepEqual(matrices(times[i]),forward[i]);
});

test('the close camera holds the player and ball through impact in both phone orientations',()=>{
  const events=momentsOf(keys);
  for(let at=contacts[0].at;at<=contacts[1].at;at+=10)assert.equal(directReplay(events,at).camera,'touchline');
  for(const event of contacts){
    const {model}=actorAt(event.at);
    for(const offset of [0,96]){
      const {film,ball}=draw(event.at+offset);
      for(const aspect of [390/660,812/330,16/9]){
        const view=practiceCloseView(film,pitch,aspect);
        const camera=new THREE.PerspectiveCamera(view.fov,aspect,.04,300);
        camera.position.copy(view.position);
        const target=new THREE.Vector3().copy(view.target);
        guardTouchline(camera.position,target,ball,aspect,view.fov);
        camera.lookAt(target);camera.updateMatrixWorld();
        const points=[ball.clone(),world(model.head).add(new THREE.Vector3(0,.22,0)),world(model.leftLeg.end),world(model.rightLeg.end)];
        for(const point of points){
          const {x,y,z}=point.project(camera);
          assert.ok(Math.max(Math.abs(x),Math.abs(y),Math.abs(z))<1,`${film.at} ms, aspect ${aspect}: ${x},${y},${z}`);
        }
      }
    }
  }
});
