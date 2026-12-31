import * as THREE from 'three';
import {gunzipSync} from 'three/addons/libs/fflate.module.js';
import {createFootballEnvironment,roofSightlines,type FootballPitchDimensions,type UpperDeckSection} from '../football/environment.ts';
import type {FootballResources} from '../football/resources.ts';
import {stadiumRibbon} from './stadium-ribbon.ts';

// The source GLB uses a rounded rectangle. Shorten the straight spans around
// the regulation field instead of scaling the goal, the run-off or the ball.
export function decodeStand(compressed:Uint8Array,width:number,depth:number){
  const raw=gunzipSync(compressed);
  const bytes=new DataView(raw.buffer,raw.byteOffset,raw.byteLength);
  const chunks=bytes.getUint32(4,true);
  if(bytes.getUint32(0)!==0x50584231||chunks<16||chunks>32)throw Error('Invalid stadium');
  const q=Math.max(.6,Math.min(1,width/105)),segments=[];
  const table=new Uint8Array(256);
  for(let i=0;i<256;i++){
    const srgb=i/255;
    table[i]=Math.round(255*(srgb<=.04045?srgb/12.92:Math.pow((srgb+.055)/1.055,2.4)));
  }
  let cursor=8;
  for(let i=0;i<chunks;i++){
    const sector=raw[cursor++],roof=raw[cursor++],n=bytes.getUint16(cursor,true);cursor+=2;
    if(!n||n>16000||sector>7||roof>1||cursor+27*n>raw.length)throw Error('Damaged stand');
    const positions=new Float32Array(12*n),colors=new Uint8Array(12*n),indices=new Uint16Array(6*n);
    for(let col=0;col<12;col++){
      const axis=col%3,half=axis===0?58.04:38.70;
      const stretch=(axis===0?width/2+5.54:depth/2+4.70)/half;
      let cm=0;
      for(let j=0;j<n;j++,cursor+=2){
        cm+=bytes.getInt16(cursor,true);
        const v=cm*.01;
        positions[12*j+col]=axis===1?v*q:v*q+Math.max(-half,Math.min(half,v))*(stretch-q);
      }
    }
    for(let j=0;j<n;j++){
      const a=4*j,k=j*6;
      indices[k]=indices[k+5]=a;indices[k+1]=a+1;indices[k+2]=indices[k+3]=a+2;indices[k+4]=a+3;
      for(let c=0;c<3;c++){
        const tint=table[raw[cursor++]];
        for(let l=0;l<4;l++)colors[12*j+3*l+c]=tint;
      }
    }
    segments.push({positions,colors,indices,sector,roof});
  }
  if(cursor!==raw.length)throw Error('Unexpected stadium data');
  return segments;
}

export function mountStand(scene:THREE.Scene,r:FootballResources,width:number,depth:number,data:Uint8Array){
  const bounds:UpperDeckSection[]=[];
  const surface=r.material(new THREE.MeshBasicMaterial({side:THREE.DoubleSide,vertexColors:true,toneMapped:false}));
  for(const {positions,colors,indices,sector,roof} of decodeStand(data,width,depth)){
    const geometry=r.geometry(new THREE.BufferGeometry());
    geometry.setAttribute('position',new THREE.BufferAttribute(positions,3));
    geometry.setAttribute('color',new THREE.BufferAttribute(colors,3,true));
    geometry.setIndex(new THREE.BufferAttribute(indices,1));
    geometry.computeBoundingBox();geometry.computeBoundingSphere();
    const group=r.mesh(geometry,surface,scene);
    group.name='Modern Stadium '+(roof?'roof ':'lower ')+sector;
    const box=geometry.boundingBox!;
    bounds.push({group,centre:box.getCenter(new THREE.Vector3()),half:box.getSize(new THREE.Vector3()).multiplyScalar(.5)});
  }
  // Existing separating planes protect the entire field up to player height.
  // Culling applies to the complete roof structure including beams and lamps.
  return roofSightlines(width,depth,[],null,bounds);
}

export function playerXVenue(scene:THREE.Scene,r:FootballResources,scenario:FootballPitchDimensions,
  invalidate:()=>void,signal:AbortSignal,matchGoal?:{width:number;height:number}){
  const width=scenario.width/100,depth=scenario.height/100;
  let visibility=createFootballEnvironment(scene,r,scenario,{matchGoal,customVenue:true});
  const update=stadiumRibbon(scene,r,width,depth,signal,invalidate);
  // Bundle with the game under /_app/ so the school host needs no wider media access.
  const source=new URL('./modern.pxb',import.meta.url);
  const load=new AbortController();
  const cancel=()=>load.abort();
  signal.addEventListener('abort',cancel,{once:true});
  const timeout=window.setTimeout(cancel,6000);
  const ready=fetch(source,{signal:load.signal,credentials:'omit',redirect:'error'}).then(async response=>{
    if(!response.ok)throw Error('Stand not found');
    const data=new Uint8Array(await response.arrayBuffer());
    if(signal.aborted)return;
    visibility=mountStand(scene,r,width-.54,depth-.56,data);
    invalidate();
  }).catch(()=>{
    if(signal.aborted)return;
    // Keep a playable field on a broken download. Do not mount two stadiums.
    const wall=r.paint('#2a3a43');
    for(const side of [-1,1]){
      r.solid(r.box,wall,scene,0,.4,side*(depth/2+4),width+8,.8,.15,false);
      r.solid(r.box,wall,scene,side*(width/2+4),.4,0,.15,.8,depth+8,false);
    }
    invalidate();
  }).finally(()=>{
    clearTimeout(timeout);
    signal.removeEventListener('abort',cancel);
  });
  return Object.assign((position:THREE.Vector3,dt:number)=>{visibility(position);update(dt);},{ready});
}
