/** Original, bounded football-ground assets shared by the read-only renderer. */
import * as THREE from 'three';
import {mergeGeometries} from 'three/addons/utils/BufferGeometryUtils.js';
import type {PassingScenario} from './football-iq-engine.ts';

export const FOOTBALL_COLOURS={gold:'#f6c231',white:'#edece5',ink:'#13191d',red:'#a82238'};
export type MeshPiece={shape:THREE.BufferGeometry;surface:THREE.Material;
  position:[number,number,number];scale:[number,number,number];rotation?:[number,number,number]};
export type FootballResources=ReturnType<typeof createFootballResources>;

export function createFootballResources(renderer:THREE.WebGLRenderer,onTextureChange?:()=>void){
  const geometries=new Set<THREE.BufferGeometry>(),materials=new Set<THREE.Material>(),textures=new Set<THREE.Texture>();
  const colours=new Map<string,THREE.MeshStandardMaterial>();
  let disposed=false;
  const brandCallbacks:((image:HTMLImageElement)=>void)[]=[];
  const crest=new Image();
  const geometry=<T extends THREE.BufferGeometry>(value:T):T=>{geometries.add(value);return value;};
  const material=<T extends THREE.Material>(value:T):T=>{materials.add(value);return value;};
  const texture=<T extends THREE.Texture>(value:T,srgb=true):T=>{
    textures.add(value);value.colorSpace=srgb?THREE.SRGBColorSpace:THREE.NoColorSpace;
    value.anisotropy=Math.min(8,renderer.capabilities.getMaxAnisotropy());return value;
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
  function brand(callback:(image:HTMLImageElement)=>void){
    if(disposed)return;
    if(crest.complete&&crest.naturalWidth>0)callback(crest);else brandCallbacks.push(callback);
  }
  crest.onload=()=>{if(disposed)return;for(const callback of brandCallbacks.splice(0))callback(crest);onTextureChange?.();};
  crest.onerror=()=>{brandCallbacks.length=0;};
  // The same approved, same-origin crest is already used by the app shell.
  crest.src='/mobile/club-logo.png';
  function dispose(){
    if(disposed)return;disposed=true;crest.onload=null;crest.onerror=null;crest.removeAttribute('src');brandCallbacks.length=0;
    for(const value of geometries)value.dispose();for(const value of materials)value.dispose();for(const value of textures)value.dispose();
    geometries.clear();materials.clear();textures.clear();colours.clear();
  }
  return {geometry,material,texture,standard,paint,box,sphere,cylinder,capsule,mesh,solid,batch,canvasMap,brand,dispose};
}

function seeded(seed:number){return()=>{seed=(Math.imul(seed,1664525)+1013904223)|0;return(seed>>>0)/4294967296;};}

export function createFootballEnvironment(scene:THREE.Scene,r:FootballResources,scenario:PassingScenario){
  const width=scenario.width/100,depth=scenario.height/100,scale=Math.max(width,depth);
  const {gold,white,ink}=FOOTBALL_COLOURS;
  const linePaint=r.paint('#e5e8dc',1),concrete=r.paint('#788482',1),steel=r.paint('#344147',.52,.38);
  const darkSteel=r.paint('#202d32',.7,.22),seatSurface=r.standard('#ffffff',{roughness:.82});

  const sky=r.canvasMap(64,512,paint=>{
    const gradient=paint.createLinearGradient(0,0,0,512);
    gradient.addColorStop(0,'#527d9c');gradient.addColorStop(.38,'#9fbac8');gradient.addColorStop(.76,'#d7ddd4');gradient.addColorStop(1,'#e5e4d3');
    paint.fillStyle=gradient;paint.fillRect(0,0,64,512);
  });
  scene.background=sky.map;scene.fog=new THREE.Fog('#c8d3ce',scale*1.6,scale*4.5);
  scene.add(new THREE.HemisphereLight('#d5e5ee','#263f21',1.45));
  const sunlight=new THREE.DirectionalLight('#fff0d6',2.8);sunlight.position.set(-width*.35,22,-depth*.55);
  sunlight.castShadow=true;sunlight.shadow.mapSize.set(1024,1024);sunlight.shadow.normalBias=.023;sunlight.shadow.bias=-.00015;
  sunlight.shadow.camera.left=-width*.7;sunlight.shadow.camera.right=width*.7;
  sunlight.shadow.camera.top=depth;sunlight.shadow.camera.bottom=-depth;sunlight.shadow.camera.near=.5;sunlight.shadow.camera.far=120;
  scene.add(sunlight,sunlight.target);

  function turf(){
    const random=seeded(71);
    const grass=r.canvasMap(2048,1024,paint=>{
      const pixels=paint.createImageData(2048,1024);
      for(let y=0;y<1024;y++)for(let x=0;x<2048;x++){
        const index=(y*2048+x)*4;
        const band=Math.floor(x/2048*12)%2===0?1.055:.945;
        const grain=(random()-.5)*12,soft=Math.sin(x*.021+y*.009)*1.5+Math.cos(y*.037)*1.2;
        pixels.data[index]=(44+grain*.42+soft)*band;
        pixels.data[index+1]=(83+grain+soft)*band;
        pixels.data[index+2]=(35+grain*.37+soft*.4)*band;pixels.data[index+3]=255;
      }
      paint.putImageData(pixels,0,0);
      paint.lineWidth=.6;
      for(let i=0;i<26000;i++){
        const x=random()*2048,y=random()*1024;
        paint.strokeStyle=i%2?'rgba(152,175,89,.13)':'rgba(18,47,19,.14)';
        paint.beginPath();paint.moveTo(x,y);paint.lineTo(x+(random()-.5)*1.5,y-1.6-random()*2.2);paint.stroke();
      }
    });
    const detail=r.canvasMap(128,128,paint=>{
      const pixels=paint.createImageData(128,128);
      for(let i=0;i<pixels.data.length;i+=4){const value=100+random()*54;pixels.data[i]=pixels.data[i+1]=pixels.data[i+2]=value;pixels.data[i+3]=255;}
      paint.putImageData(pixels,0,0);
    },false).map;
    detail.wrapS=detail.wrapT=THREE.RepeatWrapping;detail.repeat.set(width*1.5,depth*1.5);
    const surrounding=r.mesh(r.geometry(new THREE.PlaneGeometry(width+48,depth+48)),r.paint('#3f5932',1),scene);
    surrounding.rotation.x=-Math.PI/2;surrounding.position.y=-.018;surrounding.receiveShadow=true;
    const field=r.mesh(r.geometry(new THREE.PlaneGeometry(width+1.6,depth+1.6)),r.standard('#ffffff',{map:grass.map,bumpMap:detail,bumpScale:.018,roughness:1}),scene);
    field.rotation.x=-Math.PI/2;field.receiveShadow=true;
    // Narrow worn shoulders and a continuous access path outside the boards.
    const paths:MeshPiece[]=[];
    for(const side of [-1,1]){
      paths.push({shape:r.box,surface:r.paint('#8a8067',1),position:[0,-.045,side*(depth/2+3.4)],scale:[width+11,.08,2.1]});
      paths.push({shape:r.box,surface:r.paint('#8a8067',1),position:[side*(width/2+3.4),-.045,0],scale:[2.1,.08,depth+7]});
    }
    r.batch(paths,scene,false);
  }

  function markings(){
    const vertices:number[]=[],normals:number[]=[],uv:number[]=[];
    function segment(x1:number,z1:number,x2:number,z2:number,line=.064){
      const length=Math.hypot(x2-x1,z2-z1);if(length<.0001)return;
      const dx=-(z2-z1)/length*line/2,dz=(x2-x1)/length*line/2;
      const corners=[[x1+dx,.015,z1+dz],[x1-dx,.015,z1-dz],[x2+dx,.015,z2+dz],[x2-dx,.015,z2-dz]];
      for(const i of [0,2,1,2,3,1]){vertices.push(...corners[i]);normals.push(0,1,0);uv.push(0,0);}
    }
    function rectangle(left:number,top:number,right:number,bottom:number){segment(left,top,right,top);segment(right,top,right,bottom);segment(right,bottom,left,bottom);segment(left,bottom,left,top);}
    function arc(cx:number,cz:number,radius:number,start:number,end:number,parts=64){
      for(let i=0;i<parts;i++){const a=start+(end-start)*i/parts,b=start+(end-start)*(i+1)/parts;segment(cx+Math.cos(a)*radius,cz+Math.sin(a)*radius,cx+Math.cos(b)*radius,cz+Math.sin(b)*radius);}
    }
    const x=width/2-.28,z=depth/2-.28,penalty=depth*.24,boxDepth=width*.16;
    rectangle(-x,-z,x,z);segment(0,-z,0,z);arc(0,0,depth*.15,0,Math.PI*2);
    for(const side of [-1,1]){
      rectangle(side<0?-x:x-boxDepth,-penalty,side<0?-x+boxDepth:x,penalty);
      rectangle(side<0?-x:x-boxDepth*.37,-penalty*.58,side<0?-x+boxDepth*.37:x,penalty*.58);
      arc(side*(x-boxDepth),0,depth*.085,side<0?-Math.PI/2:Math.PI/2,side<0?Math.PI/2:Math.PI*1.5,32);
      for(const end of [-1,1])arc(side*x,end*z,.45,side<0?(end<0?0:-Math.PI/2):(end<0?Math.PI/2:Math.PI),side<0?(end<0?Math.PI/2:0):(end<0?Math.PI:Math.PI*1.5),12);
    }
    const data=r.geometry(new THREE.BufferGeometry());data.setAttribute('position',new THREE.Float32BufferAttribute(vertices,3));
    data.setAttribute('normal',new THREE.Float32BufferAttribute(normals,3));data.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2));
    const lines=r.mesh(data,linePaint,scene);lines.receiveShadow=true;
    for(const x of [0,-width*.34,width*.34]){
      const dot=r.mesh(r.geometry(new THREE.CircleGeometry(.075,20)),linePaint,scene);dot.rotation.x=-Math.PI/2;dot.position.set(x,.017,0);dot.receiveShadow=true;
    }
  }

  function goals(){
    const goalWidth=Math.min(5.2,depth*.33),height=2.05,netDepth=1.25;
    for(const side of [-1,1]){
      const goal=new THREE.Group();goal.position.x=side*(width/2-.27);scene.add(goal);
      const pieces:MeshPiece[]=[];
      for(const z of [-goalWidth/2,goalWidth/2]){
        pieces.push({shape:r.cylinder,surface:linePaint,position:[0,height/2,z],scale:[.045,height,.045]});
        pieces.push({shape:r.cylinder,surface:steel,position:[side*netDepth,height*.43,z],scale:[.027,height*.86,.027],rotation:[0,0,-side*.1]});
        pieces.push({shape:r.cylinder,surface:linePaint,position:[side*netDepth/2,.04,z],scale:[.027,netDepth,.027],rotation:[0,0,Math.PI/2]});
      }
      pieces.push({shape:r.cylinder,surface:linePaint,position:[0,height,0],scale:[.045,goalWidth,.045],rotation:[Math.PI/2,0,0]});
      pieces.push({shape:r.cylinder,surface:steel,position:[side*netDepth,height*.86,0],scale:[.027,goalWidth,.027],rotation:[Math.PI/2,0,0]});
      r.batch(pieces,goal);
      const lines:number[]=[];const line=(a:number[],b:number[])=>lines.push(...a,...b);
      const cells=Math.max(26,Math.round(goalWidth/.14));
      for(let i=0;i<=cells;i++){
        const z=-goalWidth/2+goalWidth*i/cells;
        line([side*netDepth,0,z],[side*netDepth,height*.86,z]);line([0,height,z],[side*netDepth,height*.86,z]);
      }
      for(let i=0;i<=14;i++){
        const y=height*.86*i/14;line([side*netDepth,y,-goalWidth/2],[side*netDepth,y,goalWidth/2]);
        for(const z of [-goalWidth/2,goalWidth/2])line([0,y,z],[side*netDepth,y,z]);
      }
      for(let i=1;i<=8;i++)for(const z of [-goalWidth/2,goalWidth/2])line([side*netDepth*i/8,0,z],[side*netDepth*i/8,height-height*.14*i/8,z]);
      const shape=r.geometry(new THREE.BufferGeometry());shape.setAttribute('position',new THREE.Float32BufferAttribute(lines,3));
      goal.add(new THREE.LineSegments(shape,r.material(new THREE.LineBasicMaterial({color:'#e4e6dc',transparent:true,opacity:.58}))));
    }
  }

  function advertising(text:string,boardWidth:number,x:number,z:number,rotation:number){
    const board=r.canvasMap(1536,192,paint=>{
      paint.fillStyle=ink;paint.fillRect(0,0,1536,192);paint.fillStyle=gold;paint.fillRect(0,176,1536,5);
      paint.fillStyle=white;paint.font='800 79px sans-serif';paint.textBaseline='middle';paint.textAlign='center';paint.fillText(text,824,93,1260);
    });
    r.brand(image=>{board.context.drawImage(image,36,24,128,128);board.map.needsUpdate=true;});
    const panel=r.mesh(r.geometry(new THREE.PlaneGeometry(boardWidth,.85)),r.standard('#ffffff',{map:board.map,roughness:1,side:THREE.DoubleSide}),scene);
    panel.position.set(x,.47,z);panel.rotation.y=rotation;panel.receiveShadow=true;
  }

  function stadium(){
    const rows=5,longColumns=Math.max(20,Math.floor((width+2)/.58)),endColumns=Math.max(16,Math.floor((depth+2)/.58));
    type Seat={x:number;y:number;z:number;turn:number;colour:string};
    // Independent bounds let a follow/eye camera reject stands behind it.
    const sections=Array.from({length:4},()=>({seats:[] as Seat[],crowd:[] as Seat[]}));
    const seatShape=r.geometry(new THREE.BoxGeometry(.46,.13,.42)),backShape=r.geometry(new THREE.BoxGeometry(.45,.32,.08));
    const transform=new THREE.Object3D(),colour=new THREE.Color(),pieces:MeshPiece[]=[],random=seeded(1447);
    function seating(section:number,x:number,y:number,z:number,turn:number,row:number,column:number){
      sections[section].seats.push({x,y,z,turn,colour:(column+row*2)%9===0?gold:row%2?'#344247':'#b8c2bb'});
      if(random()>.64)sections[section].crowd.push({x,y:y+.2,z:z-.02,turn,colour:[ink,'#cfcbc0','#a88c43','#52646c','#728078'][Math.floor(random()*5)]});
    }
    for(const side of [-1,1]){
      const start=side*(depth/2+5.4);
      for(let row=0;row<rows;row++){
        const z=start+side*row*.7,y=.16+row*.36;
        pieces.push({shape:r.box,surface:concrete,position:[0,y-.06,z],scale:[width+5,.3,.78]});
        for(let column=0;column<longColumns;column++)seating(side<0?0:1,(column-(longColumns-1)/2)*.58,y+.27,z,side>0?0:Math.PI,row,column);
      }
      pieces.push({shape:r.box,surface:darkSteel,position:[0,4.35,start+side*1.2],scale:[width+7,.14,4.8],rotation:[-side*.065,0,0]});
      pieces.push({shape:r.box,surface:steel,position:[0,4.22,start-side*1.18],scale:[width+7,.22,.11]});
      for(const x of [-width/2-2,0,width/2+2])pieces.push({shape:r.cylinder,surface:steel,position:[x,2.05,start+side*2.7],scale:[.065,4.1,.065]});
      pieces.push({shape:r.box,surface:darkSteel,position:[0,.43,side*(depth/2+2.1)],scale:[width+7,.86,.12]});
      advertising('LEFTERIA FC',Math.min(width*.43,12),-width*.25,side*(depth/2+2.02),side<0?0:Math.PI);
      advertising('ONE TEAM · ONE DREAM',Math.min(width*.48,14),width*.25,side*(depth/2+2.02),side<0?0:Math.PI);
    }
    for(const side of [-1,1]){
      const start=side*(width/2+5.4);
      for(let row=0;row<rows;row++){
        const x=start+side*row*.7,y=.16+row*.36;
        pieces.push({shape:r.box,surface:concrete,position:[x,y-.06,0],scale:[.78,.3,depth+5]});
        for(let column=0;column<endColumns;column++)seating(side<0?2:3,x,y+.27,(column-(endColumns-1)/2)*.58,side>0?Math.PI/2:-Math.PI/2,row,column);
      }
      pieces.push({shape:r.box,surface:darkSteel,position:[start+side*1.2,4.35,0],scale:[4.8,.14,depth+7],rotation:[0,0,side*.065]});
      pieces.push({shape:r.box,surface:steel,position:[start-side*1.18,4.22,0],scale:[.11,.22,depth+7]});
      for(const z of [-depth/2-2,0,depth/2+2])pieces.push({shape:r.cylinder,surface:steel,position:[start+side*2.7,2.05,z],scale:[.065,4.1,.065]});
      pieces.push({shape:r.box,surface:darkSteel,position:[side*(width/2+2.6),.43,0],scale:[.12,.86,depth+4]});
      advertising('LEFTERIA · FOOTBALL SCHOOL',Math.min(depth+1,17),side*(width/2+2.52),0,side<0?Math.PI/2:-Math.PI/2);
    }
    r.batch(pieces,scene,false);
    const crowdBody=r.geometry(new THREE.CapsuleGeometry(.13,.25,1,6));
    const crowdHead=r.geometry(new THREE.SphereGeometry(.082,6,4)),crowdSurface=r.standard('#ffffff',{roughness:1});
    for(const section of sections){
      const seats=new THREE.InstancedMesh(seatShape,seatSurface,section.seats.length),backs=new THREE.InstancedMesh(backShape,seatSurface,section.seats.length);
      scene.add(seats,backs);seats.receiveShadow=backs.receiveShadow=true;
      section.seats.forEach((seat,index)=>{
        transform.position.set(seat.x,seat.y,seat.z);transform.rotation.set(0,seat.turn,0);transform.scale.set(1,1,1);transform.updateMatrix();seats.setMatrixAt(index,transform.matrix);seats.setColorAt(index,colour.set(seat.colour));
        transform.position.x+=Math.sin(seat.turn)*.18;transform.position.z+=Math.cos(seat.turn)*.18;transform.position.y+=.2;transform.updateMatrix();backs.setMatrixAt(index,transform.matrix);backs.setColorAt(index,colour);
      });
      for(const value of [seats,backs]){value.instanceMatrix.needsUpdate=true;value.computeBoundingSphere();}
      if(section.crowd.length){
        const bodies=new THREE.InstancedMesh(crowdBody,crowdSurface,section.crowd.length),heads=new THREE.InstancedMesh(crowdHead,crowdSurface,section.crowd.length);scene.add(bodies,heads);
        section.crowd.forEach((person,i)=>{
          transform.position.set(person.x,person.y+.16,person.z);transform.rotation.set(.08,person.turn,0);transform.scale.set(1,1,1);transform.updateMatrix();bodies.setMatrixAt(i,transform.matrix);bodies.setColorAt(i,colour.set(person.colour));
          transform.position.y+=.32;transform.updateMatrix();heads.setMatrixAt(i,transform.matrix);heads.setColorAt(i,colour.set(i%3?'#ac8666':'#6f5039'));
        });
        for(const value of [bodies,heads]){value.instanceMatrix.needsUpdate=true;value.computeBoundingSphere();}
      }
    }
    const fittings:MeshPiece[]=[];
    const lamp=r.material(new THREE.MeshBasicMaterial({color:'#eee2bd',toneMapped:false}));
    for(const x of [-width/2-3.7,width/2+3.7])for(const z of [-depth/2-3.7,depth/2+3.7]){
      fittings.push({shape:r.cylinder,surface:steel,position:[x,5,z],scale:[.07,10,.07]});
      fittings.push({shape:r.box,surface:darkSteel,position:[x,9.95,z],scale:[1.65,.58,.18]});
      for(const offset of [-.54,0,.54])fittings.push({shape:r.box,surface:lamp,position:[x+offset,9.95,z+(z>0?-.1:.1)],scale:[.39,.35,.025]});
    }
    for(const x of [-width/2+.28,width/2-.28])for(const z of [-depth/2+.28,depth/2-.28]){
      fittings.push({shape:r.cylinder,surface:linePaint,position:[x,.59,z],scale:[.012,1.18,.012]});
      fittings.push({shape:r.box,surface:r.paint(gold),position:[x+.12,1.03,z],scale:[.24,.15,.008]});
    }
    r.batch(fittings,scene,false);
    // Modest academy dugouts, kept outside every playable/pickable coordinate.
    const dugouts:MeshPiece[]=[];
    for(const side of [-1,1]){
      const x=side*width*.27,z=-depth/2-3.5;
      dugouts.push({shape:r.box,surface:steel,position:[x,1.65,z],scale:[3.4,.08,1.4]});
      dugouts.push({shape:r.box,surface:r.paint('#50646b',.4,.15),position:[x,.94,z-.62],scale:[3.4,1.35,.055]});
      dugouts.push({shape:r.box,surface:steel,position:[x,.42,z],scale:[3,.11,.44]});
      for(const sign of [-1,1])dugouts.push({shape:r.cylinder,surface:steel,position:[x+sign*1.63,.8,z],scale:[.025,1.6,.025]});
    }
    r.batch(dugouts,scene,false);
  }
  turf();markings();goals();stadium();
}
