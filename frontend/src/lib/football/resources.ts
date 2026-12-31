/** Scene-owned GPU resources shared by the school and drill editor. */
import * as THREE from 'three';
import {mergeGeometries} from 'three/addons/utils/BufferGeometryUtils.js';

export const FOOTBALL_COLOURS={gold:'#f6c231',white:'#edece5',ink:'#13191d',red:'#a82238'};
export type MeshPiece={shape:THREE.BufferGeometry;surface:THREE.Material;
  position:[number,number,number];scale:[number,number,number];rotation?:[number,number,number]};
export type FootballResources=ReturnType<typeof createFootballResources>;

export function createFootballResources(renderer:THREE.WebGLRenderer|null,onTextureChange?:()=>void){
  const geometries=new Set<THREE.BufferGeometry>(),materials=new Set<THREE.Material>(),textures=new Set<THREE.Texture>();
  const colours=new Map<string,THREE.MeshStandardMaterial>();
  let disposed=false,closing=false;
  const pendingImages=new Set<HTMLImageElement>();
  const brandCallbacks:((image:HTMLImageElement)=>void)[]=[];
  const crest=new Image();
  const geometry=<T extends THREE.BufferGeometry>(value:T):T=>{geometries.add(value);return value;};
  const material=<T extends THREE.Material>(value:T):T=>{materials.add(value);return value;};
  const texture=<T extends THREE.Texture>(value:T,srgb=true):T=>{
    textures.add(value);value.colorSpace=srgb?THREE.SRGBColorSpace:THREE.NoColorSpace;
    value.anisotropy=Math.min(8,renderer?.capabilities.getMaxAnisotropy()??1);return value;
  };
  const standard=(colour:string,parameters:THREE.MeshStandardMaterialParameters={})=>
    material(new THREE.MeshStandardMaterial({color:colour,roughness:.88,metalness:0,...parameters}));
  function paint(colour:string,roughness=.88,metalness=0){
    const key=`${colour}/${roughness}/${metalness}`;
    let value=colours.get(key);
    if(!value){value=standard(colour,{roughness,metalness});colours.set(key,value);}
    return value;
  }
  const box=geometry(new THREE.BoxGeometry(1,1,1));
  const sphere=geometry(new THREE.SphereGeometry(1,20,14));
  const cylinder=geometry(new THREE.CylinderGeometry(1,1,1,12));
  const capsule=geometry(new THREE.CapsuleGeometry(1,1,4,12));
  function mesh(shape:THREE.BufferGeometry,surface:THREE.Material,parent:THREE.Object3D){
    const value=new THREE.Mesh(shape,surface);parent.add(value);return value;
  }
  function solid(shape:THREE.BufferGeometry,surface:THREE.Material,parent:THREE.Object3D,
    x:number,y:number,z:number,sx:number,sy:number,sz:number,shadow=true){
    const value=mesh(shape,surface,parent);value.position.set(x,y,z);value.scale.set(sx,sy,sz);
    value.castShadow=shadow;value.receiveShadow=shadow;return value;
  }
  /** Static details sharing a material become one draw per articulated joint. */
  function batch(pieces:MeshPiece[],parent:THREE.Object3D,shadow=true){
    const byMaterial=new Map<THREE.Material,THREE.BufferGeometry[]>();
    const matrix=new THREE.Matrix4(),rotation=new THREE.Quaternion(),euler=new THREE.Euler();
    const position=new THREE.Vector3(),scale=new THREE.Vector3();
    for(const piece of pieces){
      position.set(...piece.position);scale.set(...piece.scale);euler.set(...(piece.rotation??[0,0,0]));rotation.setFromEuler(euler);
      matrix.compose(position,rotation,scale);
      let copy=piece.shape.clone().applyMatrix4(matrix);
      if(copy.index){const plain=copy.toNonIndexed();copy.dispose();copy=plain;}
      const entries=byMaterial.get(piece.surface)??[];entries.push(copy);byMaterial.set(piece.surface,entries);
    }
    const meshes:THREE.Mesh[]=[];
    for(const [surface,parts] of byMaterial){
      const joined=mergeGeometries(parts,false);for(const part of parts)part.dispose();
      if(!joined)throw new Error('Football geometry is unavailable.');
      const value=mesh(geometry(joined),surface,parent);value.castShadow=shadow;value.receiveShadow=shadow;meshes.push(value);
    }
    return meshes;
  }
  function canvasMap(width:number,height:number,draw:(paint:CanvasRenderingContext2D)=>void,srgb=true){
    const canvas=document.createElement('canvas');canvas.width=width;canvas.height=height;
    const context=canvas.getContext('2d');if(!context)throw new Error('Football texture is unavailable.');
    draw(context);return {canvas,context,map:texture(new THREE.CanvasTexture(canvas),srgb)};
  }
  /** Local authored assets replace a valid procedural fallback when decoded. */
  function imageMap(path:string,fallback:HTMLCanvasElement,srgb=true){
    const map=texture(new THREE.Texture<HTMLCanvasElement|HTMLImageElement>(fallback),srgb);map.needsUpdate=true;
    const source=new Image();pendingImages.add(source);
    const complete=()=>{source.onload=null;source.onerror=null;pendingImages.delete(source);};
    source.onload=()=>{
      complete();if(closing||disposed)return;
      // Three keeps the first GPU storage dimensions. Release that storage
      // before replacing a small fallback with the full local surface map.
      map.dispose();
      map.image=source;map.needsUpdate=true;onTextureChange?.();
    };
    // Missing surface detail must not discard a coach's diagram or stop play.
    source.onerror=complete;source.decoding='async';source.src=path;
    return map;
  }
  function brand(callback:(image:HTMLImageElement)=>void){
    if(closing||disposed)return;
    if(crest.complete&&crest.naturalWidth>0)callback(crest);else brandCallbacks.push(callback);
  }
  crest.onload=()=>{if(closing||disposed)return;for(const callback of brandCallbacks.splice(0))callback(crest);onTextureChange?.();};
  crest.onerror=()=>{brandCallbacks.length=0;};
  // The same approved, same-origin crest is already used by the app shell.
  crest.src='/mobile/club-logo.png';
  function stopPendingImages(){
    if(closing)return;
    closing=true;
    crest.onload=null;crest.onerror=null;crest.removeAttribute('src');brandCallbacks.length=0;
    for(const image of pendingImages){image.onload=null;image.onerror=null;image.removeAttribute('src');}pendingImages.clear();
  }
  function clearResourceSets(){
    geometries.clear();materials.clear();textures.clear();colours.clear();
  }
  function disposeValues(values:Array<THREE.BufferGeometry|THREE.Material|THREE.Texture>){
    let failed=0;
    for(const value of values){
      try{value.dispose();}catch{failed++;}
    }
    return failed;
  }
  function dispose(){
    if(disposed)return;disposed=true;stopPendingImages();
    try{disposeValues([...geometries,...materials,...textures]);}
    finally{clearResourceSets();}
  }
  async function disposeDeferred(){
    if(disposed)return {attempted:0,failed:0};
    disposed=true;stopPendingImages();
    const values:Array<THREE.BufferGeometry|THREE.Material|THREE.Texture>=[...geometries,...materials,...textures];
    let failed=0;
    const idleHost=globalThis as typeof globalThis & {requestIdleCallback?:(callback:()=>void,options?:{timeout:number})=>number};
    const idle=()=>new Promise<void>(resolve=>{
      try{
        if(typeof idleHost.requestIdleCallback==='function'){
          idleHost.requestIdleCallback(()=>resolve(),{timeout:1000});return;
        }
      }catch{/* Fall back to a normal task if idle scheduling is unavailable. */}
      setTimeout(resolve,16);
    });
    try{
      for(let offset=0;offset<values.length;offset+=24){
        await idle();
        for(let index=offset;index<Math.min(offset+24,values.length);index++){
          try{values[index].dispose();}catch{failed++;}
        }
      }
    }finally{
      clearResourceSets();
    }
    return {attempted:values.length,failed};
  }
  return {geometry,material,texture,standard,paint,box,sphere,cylinder,capsule,mesh,solid,batch,canvasMap,imageMap,brand,stopPendingImages,dispose,disposeDeferred};
}
