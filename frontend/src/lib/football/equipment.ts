/** Shared football equipment. Rolling follows the rendered path only. */
import * as THREE from 'three';
import type {FootballResources} from './resources.ts';

import {BALL_RADIUS as FOOTBALL_RADIUS} from './ball-size.ts';
export {FOOTBALL_RADIUS};
const ballAssets=new WeakMap<FootballResources,{shape:THREE.BufferGeometry;surface:THREE.MeshStandardMaterial}>();
const rollAxis=new THREE.Vector3();

/** Compose a world-space rotation about the ground tangent. Independent Euler
 * angles tumble sideways after a turn and depend on the render frame rate. */
export function rollFootballBall(ball:THREE.Object3D,dx:number,dz:number){
  const metres=Math.hypot(dx,dz);
  if(!Number.isFinite(metres)||metres<1e-8)return;
  rollAxis.set(dz/metres,0,-dx/metres);
  ball.rotateOnWorldAxis(rollAxis,metres/FOOTBALL_RADIUS);
  ball.quaternion.normalize();
}

/** Truncate an icosahedron at its edge thirds. Each corner belongs to one
 * pentagon and two hexagons. Build all 32 rounded panels in one indexed draw,
 * with a shallow stitched edge and no stretched texture at the poles. */
export function footballPanelGeometry(){
  const phi=(1+Math.sqrt(5))/2;
  const axes:THREE.Vector3[]=[];
  for(const a of [-1,1])for(const b of [-phi,phi]){
    axes.push(new THREE.Vector3(0,a,b),new THREE.Vector3(a,b,0),new THREE.Vector3(b,0,a));
  }
  const adjacent=(a:THREE.Vector3,b:THREE.Vector3)=>a.distanceToSquared(b)<4.01;
  const truncate=(a:THREE.Vector3,b:THREE.Vector3)=>a.clone().lerp(b,1/3);
  const position:number[]=[],normal:number[]=[],uv:number[]=[],indices:number[]=[];
  function panel(centre:THREE.Vector3,corners:THREE.Vector3[]){
    const dark=corners.length===5,n=centre.clone().normalize();
    const u=corners[0].clone().sub(centre).normalize(),v=n.clone().cross(u).normalize();
    const angle=(p:THREE.Vector3)=>Math.atan2(p.dot(v),p.dot(u));
    corners.sort((a,b)=>angle(a)-angle(b));
    const radius=centre.distanceTo(corners[0]);
    function vertex(p:THREE.Vector3,inset=0){
      const offset=p.clone().sub(centre);
      uv.push(((dark?128:384)+111*offset.dot(u)/radius)/512,(128+111*offset.dot(v)/radius)/256);
      p.normalize();
      normal.push(p.x,p.y,p.z);
      p.multiplyScalar(1-inset);
      position.push(p.x,p.y,p.z);
      return position.length/3-1;
    }
    const pole=vertex(centre.clone()),count=corners.length*2;
    for(const scale of [.5,.94,1]){
      const row=position.length/3;
      for(let j=0;j<count;j++){
        const side=j>>1,p=corners[side].clone().lerp(corners[(side+1)%corners.length],(j%2)/2);
        vertex(p.lerp(centre,1-scale),scale===1?.006:0);
        const here=row+j,next=row+(j+1)%count;
        if(scale===.5)indices.push(pole,here,next);
        else indices.push(here-count,here,next,here-count,next,next-count);
      }
    }
  }
  for(const a of axes){
    const neighbours=axes.filter(b=>a!==b&&adjacent(a,b));
    const corners=neighbours.map(b=>truncate(a,b));
    panel(corners.reduce((sum,c)=>sum.add(c),new THREE.Vector3()).multiplyScalar(1/5),corners);
  }
  for(const [i,a] of axes.entries())for(let j=i+1;j<axes.length;j++){
    const b=axes[j];if(!adjacent(a,b))continue;
    for(let k=j+1;k<axes.length;k++){
      const c=axes[k];if(!adjacent(a,c)||!adjacent(b,c))continue;
      panel(a.clone().add(b).add(c).multiplyScalar(1/3),
        [truncate(a,b),truncate(b,a),truncate(b,c),truncate(c,b),truncate(c,a),truncate(a,c)]);
    }
  }
  const geometry=new THREE.BufferGeometry();
  geometry.setAttribute('position',new THREE.Float32BufferAttribute(position,3));
  geometry.setAttribute('normal',new THREE.Float32BufferAttribute(normal,3));
  geometry.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2));
  geometry.setIndex(indices);
  return geometry;
}

function paintPanels(paint:CanvasRenderingContext2D){
  for(const sides of [5,6]){
    const dark=sides===5,x=dark?128:384;
    const gradient=paint.createRadialGradient(x,128,20,x,128,114);
    gradient.addColorStop(0,dark?'#273138':'#fffefa');gradient.addColorStop(1,dark?'#0c1117':'#dadbd6');
    paint.fillStyle=gradient;paint.fillRect(x-128,0,256,256);
    function edge(radius:number,width:number,colour:string){
      paint.beginPath();
      for(let j=0;j<=sides;j++){
        const angle=j*2*Math.PI/sides;
        const px=x+Math.cos(angle)*radius,py=128-Math.sin(angle)*radius;
        if(j)paint.lineTo(px,py);else paint.moveTo(px,py);
      }
      paint.lineJoin='round';paint.lineWidth=width;paint.strokeStyle=colour;paint.stroke();
    }
    edge(111,7,dark?'#050a0e':'#797c79');edge(105,2,dark?'#40464b':'#ffffff');
    if(dark)edge(91,3,'#cfa94f');
  }
}

export function createFootballBall(r:FootballResources,parent:THREE.Object3D){
  const group=new THREE.Group();group.name='football-ball';parent.add(group);
  let assets=ballAssets.get(r);
  if(!assets){
    const texture=r.canvasMap(512,256,paintPanels);
    assets={shape:r.geometry(footballPanelGeometry()),surface:r.standard('#ffffff',{map:texture.map,roughness:.6})};
    ballAssets.set(r,assets);
  }
  r.solid(assets.shape,assets.surface,group,0,0,0,FOOTBALL_RADIUS,FOOTBALL_RADIUS,FOOTBALL_RADIUS);
  return group;
}
