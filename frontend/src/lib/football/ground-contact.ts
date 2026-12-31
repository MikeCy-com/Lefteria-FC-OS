import * as THREE from 'three';
import type {FootballPlayer} from './players.ts';
import type {FootballResources} from './resources.ts';
import {FOOTBALL_RADIUS} from './equipment.ts';

/** Small, soft contact shadows under the actual boots and ball. The stadium
 * shadow map covers the whole pitch and cannot resolve individual studs.
 * One scene-owned instanced draw, including all players, even in close-up. */
export function createGroundContact(scene:THREE.Scene,r:FootballResources,count:number){
  const texture=r.canvasMap(64,64,paint=>{
    const fade=paint.createRadialGradient(32,32,1,32,32,32);
    fade.addColorStop(0,'rgba(9,17,13,.61)');
    fade.addColorStop(.4,'rgba(9,17,13,.34)');
    fade.addColorStop(1,'rgba(9,17,13,0)');
    paint.fillStyle=fade;paint.fillRect(0,0,64,64);
  }).map;
  const geometry=r.geometry(new THREE.PlaneGeometry(1,1).rotateX(-Math.PI/2));
  const surface=r.material(new THREE.MeshBasicMaterial({map:texture,transparent:true,
    depthWrite:false,toneMapped:false,polygonOffset:true,polygonOffsetFactor:-1,polygonOffsetUnits:-1}));
  const marks=new THREE.InstancedMesh(geometry,surface,2*count+1);
  marks.name='Football ground contact';
  marks.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
  marks.frustumCulled=false;marks.renderOrder=-1;scene.add(marks);
  const stamp=new THREE.Object3D(),point=new THREE.Vector3(),forward=new THREE.Vector3();
  return function update(players:Iterable<FootballPlayer>,ball:THREE.Group){
    let n=0;
    function put(x:number,z:number,angle:number,width:number,length:number){
      stamp.position.set(x,.016,z);stamp.rotation.y=angle;stamp.scale.set(width,1,length);
      stamp.updateMatrix();marks.setMatrixAt(n++,stamp.matrix);
    }
    const size=.39*THREE.MathUtils.clamp(1-(ball.position.y-FOOTBALL_RADIUS)*4,0,1);
    put(ball.position.x,ball.position.z,0,size,size);
    for(const player of players){
      if(!player.group.visible)continue;
      for(const leg of [player.leftLeg,player.rightLeg]){
        leg.end.updateWorldMatrix(true,false);
        point.set(0,-.074,.052).applyMatrix4(leg.end.matrixWorld);
        const weight=1-THREE.MathUtils.clamp(point.y/.2,0,1);
        if(weight<.05)continue;
        forward.setFromMatrixColumn(leg.end.matrixWorld,2);
        put(point.x,point.z,Math.atan2(forward.x,forward.z),.27*weight,.49*weight);
      }
    }
    marks.count=n;marks.instanceMatrix.needsUpdate=true;
  };
}
