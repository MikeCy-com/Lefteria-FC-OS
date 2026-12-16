/** Shared football equipment; these objects never modify training state. */
import * as THREE from 'three';
import type {FootballResources} from './resources.ts';

const ballAssets=new WeakMap<FootballResources,{shape:THREE.BufferGeometry;surface:THREE.MeshStandardMaterial}>();

export function createFootballBall(r:FootballResources,parent:THREE.Object3D){
    const group=new THREE.Group();parent.add(group);
    const cached=ballAssets.get(r);
    if(cached){r.solid(cached.shape,cached.surface,group,0,0,0,.116,.116,.116);return group;}
    const texture=r.canvasMap(1024,512,paint=>{
      paint.fillStyle='#eeeedd';paint.fillRect(0,0,1024,512);paint.fillStyle='#20272a';paint.strokeStyle='#7d857f';paint.lineWidth=2;
      const phi=(1+Math.sqrt(5))/2;
      const axes=[[0,1,phi],[0,-1,phi],[0,1,-phi],[0,-1,-phi],[1,phi,0],[-1,phi,0],[1,-phi,0],[-1,-phi,0],[phi,0,1],[phi,0,-1],[-phi,0,1],[-phi,0,-1]];
      for(const axis of axes){
        const centre=new THREE.Vector3(axis[0],axis[1],axis[2]).normalize();
        const tangent=new THREE.Vector3(0,1,0).cross(centre).normalize(),other=centre.clone().cross(tangent).normalize();
        const u=(Math.atan2(centre.z,-centre.x)/(2*Math.PI)+1)%1,vertices:{x:number;y:number}[]=[];
        for(let n=0;n<5;n++){
          const value=centre.clone().addScaledVector(tangent,Math.cos(n*Math.PI*2/5)*.36).addScaledVector(other,Math.sin(n*Math.PI*2/5)*.36).normalize();
          let x=(Math.atan2(value.z,-value.x)/(2*Math.PI)+1)%1;
          if(x-u>.5)x-=1;else if(x-u<-.5)x+=1;
          vertices.push({x:x*1024,y:Math.acos(value.y)/Math.PI*512});
        }
        for(const offset of [-1024,0,1024]){
          paint.beginPath();vertices.forEach((v,index)=>index?paint.lineTo(v.x+offset,v.y):paint.moveTo(v.x+offset,v.y));
          paint.closePath();paint.fill();paint.stroke();
        }
      }
    });
    const shape=r.geometry(new THREE.SphereGeometry(1,28,20)),surface=r.standard('#ffffff',{map:texture.map,roughness:.72});
    ballAssets.set(r,{shape,surface});
    r.solid(shape,surface,group,0,0,0,.116,.116,.116);
    return group;
  }
