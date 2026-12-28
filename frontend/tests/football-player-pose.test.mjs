import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import data from '../src/lib/football/player-mesh.json' with {type:'json'};
import {animateFootballRig} from '../src/lib/football/player-pose.ts';
import {footballKits} from '../src/lib/football/player-kit.ts';
import {footballFootstep,footballStrideLength} from '../src/lib/football/motion.ts';

const tau=Math.PI*2;
const close=(actual,expected)=>assert.ok(Math.abs(actual-expected)<1e-8,actual+' vs '+expected);
const position=bone=>new THREE.Vector3().setFromMatrixPosition(bone.matrixWorld);

// Use the shipped bind hierarchy, not a reconstruction of the solver's angles.
function rig(kit='home'){
  const group=new THREE.Group();
  const bones=data.bones.map(b=>{
    const bone=new THREE.Bone();
    bone.position.fromArray(b.position);
    return bone;
  });
  data.bones.forEach((b,i)=>(b.parent<0?group:bones[b.parent]).add(bones[i]));
  const limb=i=>({root:bones[i],joint:bones[i+1],end:bones[i+2]});
  return {group,identity:{kit,id:7},body:bones[0],head:bones[1],leftArm:limb(2),rightArm:limb(5),
    leftLeg:limb(8),rightLeg:limb(11),phase:0,stride:1,pace:1,turn:0,lean:.1,kickAt:-1000,receiveAt:-1000};
}
function sample(model,phase,now=0){
  model.phase=phase;
  animateFootballRig(model,now,true);
  model.group.updateMatrixWorld(true);
  return [position(model.leftLeg.end),position(model.rightLeg.end)];
}

test('both ankles retain the full measured stride without sliding sideways, locking out or clipping their reach',()=>{
  const player=rig();
  for(const pace of [0,.25,.5,.75,1]){
    player.pace=pace;
    for(let i=0;i<240;i++){
      const phase=tau*i/240;
      player.turn=.16*Math.sin(phase);
      const points=sample(player,phase);
      for(const [index,leg] of [player.leftLeg,player.rightLeg].entries()){
        const step=footballFootstep(phase+index*Math.PI,pace,1);
        close(points[index].z,step.forward);
        close(points[index].y,.081+step.lift);
        close(points[index].x,index===0?-.089:.089);
        assert.ok(leg.joint.rotation.x>.19&&leg.joint.rotation.x<2.1,'Knees retain flexion');
        // The lowest moulded studs in the authored boot, front and rear.
        for(const z of [-.027,.14]){
          const stud=new THREE.Vector3(.034,-.08,z).applyMatrix4(leg.end.matrixWorld);
          assert.ok(stud.y>=0&&stud.y<.24,'Stud clears the pitch');
          if(step.lift===0)close(stud.y,.001);
        }
      }
    }
    const length=footballStrideLength(pace),stance=.56-.27*pace;
    const initial=sample(player,0)[0],final=sample(player,tau*stance)[0];
    close(initial.z-final.z,stance*length);
  }
  assert.deepEqual(player.group.position.toArray(),[0,0,0]);
});

test('release and reception plant the support foot and use the same instep from every incoming stride',()=>{
  const player=rig();
  for(let i=0;i<24;i++){
    const phase=tau*i/24;
    player.kickAt=0;player.receiveAt=-1000;
    const [support,strike]=sample(player,phase);
    close(support.y,.081);close(support.z,.045);close(strike.z,.115);close(strike.y,.110);
    const follow=sample(player,phase,96)[1];
    assert.ok(follow.z>strike.z+.08&&follow.y>strike.y+.08,'Follow-through lifts and extends the strike');
    player.kickAt=-1000;player.receiveAt=0;
    const [plant,trap]=sample(player,phase);
    close(plant.y,.081);close(trap.z,.044);close(trap.y,.098);
    const returned=sample(player,phase,220)[1];
    close(returned.z,footballFootstep(phase+Math.PI,1,1).forward);
  }
});

test('only an announced arrival eases into a trap over the final segment, without a discontinuity at contact',()=>{
  const player=rig(),phase=Math.PI;
  const normal=sample(player,phase,0)[1];
  player.receiveAt=150;
  close(sample(player,phase,0)[1].z,normal.z);
  close(sample(player,phase,50)[1].z,normal.z);
  const halfway=sample(player,phase,100)[1];
  const before=sample(player,phase,149.99)[1],arrival=sample(player,phase,150)[1];
  const after=sample(player,phase,150.01)[1];
  close(halfway.y,(normal.y+arrival.y)/2);
  close(halfway.z,(normal.z+arrival.z)/2);
  assert.ok(before.distanceTo(arrival)<1e-7&&after.distanceTo(arrival)<1e-7);
  animateFootballRig(player,135,false);player.group.updateMatrixWorld(true);
  close(position(player.rightLeg.end).z,normal.z);
});

test('opposite shoulder and arm lead, and the keeper sets wider and lower than an outfielder',()=>{
  const player=rig(),keeper=rig('keeper');
  for(const phase of [0,Math.PI]){
    const [left,right]=sample(player,phase);
    const lead=Math.sign(left.z-right.z);
    assert.ok((position(player.rightArm.root).z-position(player.leftArm.root).z)*lead>.01);
    assert.ok((position(player.rightArm.end).z-position(player.leftArm.end).z)*lead>.25);
    assert.ok(Math.abs(player.body.rotation.x+player.head.rotation.x)<.09);
  }
  player.stride=keeper.stride=0;
  player.lean=keeper.lean=0;
  const [left,right]=sample(player,0),[gl,gr]=sample(keeper,0);
  assert.ok(gr.x-gl.x>right.x-left.x+.1);
  assert.ok(keeper.body.position.y<player.body.position.y-.035);
  assert.ok(position(keeper.leftArm.end).x<position(player.leftArm.end).x-.08);
});

test('Academy gold and dark trim, real crest and both numbers share each scene’s accessory maps',()=>{
  const resources={
    standard:(color,params)=>new THREE.MeshStandardMaterial({color,...params}),
    material:m=>m,brand:paint=>paint('crest'),
    canvasMap(width,height,draw){
      const canvas={width,height,base:null,text:[],badge:null};
      const context={
        fillRect(){canvas.base??=this.fillStyle;},
        fillText(text,x){canvas.text.push([text,x]);},drawImage(image){canvas.badge=image;},
        createLinearGradient:()=>({addColorStop(){}}),beginPath(){},moveTo(){},lineTo(){},stroke(){},strokeText(){}
      };
      draw(context);
      return {context,map:new THREE.CanvasTexture(canvas)};
    }
  };
  const make=footballKits(resources,new THREE.Texture());
  const first=make({kit:'home',id:7}),second=make({kit:'home',id:12});
  const chest=first.jersey.map.image;
  assert.equal(chest.base,'#f6c231');
  assert.equal(chest.badge,'crest');
  assert.deepEqual(chest.text.filter(([value])=>value==='7'),[['7',256],['7',768]]);
  assert.ok(first.trim.color.r<.03);
  assert.equal(first.shorts.map.image.base,'#14191f');
  for(const key of ['sleeves','socks','shorts','trim'])assert.equal(first[key],second[key]);
  assert.notEqual(first.jersey.map,second.jersey.map);
  const colours=['home','away','keeper'].map(kit=>make({kit,id:1}).jersey.map.image.base);
  assert.equal(new Set(colours).size,3);
});
