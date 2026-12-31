/** One academy ground for the school and coaching workspace. Dimensions are centimetres. */
import * as THREE from 'three';
import {footballGoal,GOAL_FRAME_RADIUS,matchFrameAxis} from './pitch-goal.ts';
import {FOOTBALL_COLOURS,type FootballResources,type MeshPiece} from './resources.ts';
export type FootballPitchDimensions={width:number;height:number};

function seeded(seed:number){return()=>{seed=(Math.imul(seed,1664525)+1013904223)|0;return(seed>>>0)/4294967296;};}

type OverheadBounds={centre:THREE.Vector3;half:THREE.Vector3};
type RoofSector={roof:OverheadBounds&{mesh:THREE.Mesh};eave:OverheadBounds&{matrix:THREE.Matrix4}};
export type UpperDeckSection=OverheadBounds&{group:THREE.Object3D};

/** Keep roof sections outside the swept volume from the final camera to play.
 * A supporting plane can prove a section irrelevant; uncertain overlap hides
 * that section only. The pitch frustum/picking state is not involved. */
export function roofSightlines(width:number,depth:number,sectors:readonly RoofSector[],eaves:THREE.InstancedMesh|null,upperDeck:readonly UpperDeckSection[]){
  const w=width/2+.24,d=depth/2+.24,lo=-.08,hi=2.2,epsilon=.012;
  const vertices=Array.from({length:8},(_,i)=>new THREE.Vector3(i&1?w:-w,i&2?hi:lo,i&4?d:-d));
  const edges:[THREE.Vector3,THREE.Vector3][]=[];
  for(let i=0;i<8;i++)for(const bit of [1,2,4])if(!(i&bit))edges.push([vertices[i],vertices[i|bit]]);
  const faces=[
    new THREE.Plane(new THREE.Vector3(1,0,0),-w),new THREE.Plane(new THREE.Vector3(-1,0,0),-w),
    new THREE.Plane(new THREE.Vector3(0,1,0),-hi),new THREE.Plane(new THREE.Vector3(0,-1,0),lo),
    new THREE.Plane(new THREE.Vector3(0,0,1),-d),new THREE.Plane(new THREE.Vector3(0,0,-1),-d)
  ];
  const planes=Array.from({length:12},()=>new THREE.Plane()),supports=Array<THREE.Plane>(18);
  const last=new THREE.Vector3(Infinity,Infinity,Infinity);
  return (position:THREE.Vector3)=>{
    if(last.equals(position))return;
    last.copy(position);let count=0;
    for(const face of faces)if(face.distanceToPoint(position)<=epsilon)supports[count++]=face;
    for(let i=0;i<edges.length;i++){
      const [a,b]=edges[i],plane=planes[i];
      plane.setFromCoplanarPoints(position,a,b);
      if(plane.normal.lengthSq()<.5)continue;
      let min=0,max=0;
      for(const point of vertices){const v=plane.distanceToPoint(point);min=Math.min(min,v);max=Math.max(max,v);}
      if(max<=epsilon)supports[count++]=plane;
      else if(min>=-epsilon)supports[count++]=plane.negate();
    }
    let changed=false;
    for(const {roof,eave} of sectors){
      let roofClear=false,eaveClear=false;
      for(let i=0;i<count&&!(roofClear&&eaveClear);i++){
        const plane=supports[i],{x,y,z}=plane.normal,ax=Math.abs(x),ay=Math.abs(y),az=Math.abs(z);
        if(!roofClear)roofClear=plane.distanceToPoint(roof.centre)>ax*roof.half.x+ay*roof.half.y+az*roof.half.z+epsilon;
        if(!eaveClear)eaveClear=plane.distanceToPoint(eave.centre)>ax*eave.half.x+ay*eave.half.y+az*eave.half.z+epsilon;
      }
      const visible=roofClear&&eaveClear;
      if(roof.mesh.visible!==visible){roof.mesh.visible=visible;changed=true;}
    }
    for(const {group,centre,half} of upperDeck){
      group.visible=false;
      for(let i=0;i<count;i++){
        const plane=supports[i],{x,y,z}=plane.normal;
        const radius=Math.abs(x)*half.x+Math.abs(y)*half.y+Math.abs(z)*half.z;
        if(plane.distanceToPoint(centre)>radius+epsilon){group.visible=true;break;}
      }
    }
    if(changed&&eaves){
      // The visible trim uses the original material in one bounded GPU batch.
      let visible=0;
      for(const {roof,eave} of sectors)if(roof.mesh.visible)eaves.setMatrixAt(visible++,eave.matrix);
      eaves.count=visible;eaves.visible=visible>0;eaves.instanceMatrix.needsUpdate=true;
    }
  };
}

export function createFootballEnvironment(scene:THREE.Scene,r:FootballResources,scenario:FootballPitchDimensions,
  {upperDeck=false,matchGoal,customVenue=false}:{upperDeck?:boolean;customVenue?:boolean;matchGoal?:{width:number;height:number}}={}){
  const width=scenario.width/100,depth=scenario.height/100,scale=Math.max(width,depth);
  const mouth={...footballGoal(width,depth),...matchGoal};
  const fullSize=matchGoal!==undefined&&mouth.width===7.32;
  const boxDepth=fullSize?16.5:Math.min(width*.16,depth*.4),spot=mouth.line-(fullSize?11:boxDepth*.66);
  const {gold,white,ink}=FOOTBALL_COLOURS;
  const linePaint=r.paint('#e5e7d8',1),concrete=r.paint('#788482',1),steel=r.paint('#344147',.52,.38);
  const darkSteel=r.paint('#202d32',.7,.22),seatSurface=r.standard('#ffffff',{roughness:.82});

  const sky=r.canvasMap(1024,512,paint=>{
    const gradient=paint.createLinearGradient(0,0,0,512);
    gradient.addColorStop(0,'#426f99');gradient.addColorStop(.28,'#84b0cc');
    gradient.addColorStop(.46,'#b6d2e1');gradient.addColorStop(.5,'#c9dce1');
    gradient.addColorStop(.56,'#6e8360');gradient.addColorStop(1,'#243621');
    paint.fillStyle=gradient;paint.fillRect(0,0,1024,512);
    // A broad overcast band gives the fabric/skin a soft sky reflection.
    const random=seeded(6104);
    for(let i=0;i<34;i++){
      const x=random()*1024,y=75+random()*135,w=35+random()*115;
      const cloud=paint.createRadialGradient(x,y,0,x,y,w);
      cloud.addColorStop(0,'rgba(239,243,235,.12)');cloud.addColorStop(1,'rgba(239,243,235,0)');
      paint.fillStyle=cloud;paint.fillRect(x-w,y-w,w*2,w*2);
    }
  });
  sky.map.mapping=THREE.EquirectangularReflectionMapping;
  scene.background=sky.map;scene.environment=sky.map;scene.environmentIntensity=.4;
  scene.fog=new THREE.Fog('#c8d6d8',scale*2.2,scale*5);
  // Open the shaded side of the kit and face without a second shadow pass.
  scene.add(new THREE.HemisphereLight('#e2efff','#777c52',1.14));
  const fill=new THREE.DirectionalLight('#dae9ff',1.16);
  fill.position.set(.56,.38,.82);scene.add(fill);
  const sunlight=new THREE.DirectionalLight('#fff0d6',3.1);sunlight.position.set(-width*.45,26,-depth*.6);
  sunlight.castShadow=true;sunlight.shadow.mapSize.set(2048,2048);sunlight.shadow.normalBias=.012;sunlight.shadow.bias=-.0001;
  sunlight.shadow.radius=2;
  sunlight.shadow.camera.left=-width*.68;sunlight.shadow.camera.right=width*.68;
  sunlight.shadow.camera.top=depth*.8;sunlight.shadow.camera.bottom=-depth*.8;sunlight.shadow.camera.near=.5;sunlight.shadow.camera.far=120;
  scene.add(sunlight,sunlight.target);

  function turf(){
    const random=seeded(71);
    // These modest procedural canvases remain a valid offline/error fallback.
    const base=r.canvasMap(256,256,paint=>{
      const pixels=paint.createImageData(256,256);
      for(let i=0;i<pixels.data.length;i+=4){
        const grain=(random()-.5)*18;
        pixels.data[i]=72+grain*.7;pixels.data[i+1]=91+grain;pixels.data[i+2]=47+grain*.4;pixels.data[i+3]=255;
      }
      paint.putImageData(pixels,0,0);
    });
    const flat=r.canvasMap(8,8,paint=>{paint.fillStyle='rgb(128,128,255)';paint.fillRect(0,0,8,8);},false);
    const colour=r.imageMap('/football/pitch/grass_ground_diff_1k.jpg',base.canvas);
    const normal=r.imageMap('/football/pitch/grass_ground_nor_gl_1k.jpg',flat.canvas,false);
    for(const map of [colour,normal]){map.wrapS=map.wrapT=THREE.RepeatWrapping;map.repeat.set((width+1.6)/4,(depth+1.6)/4);}
    // A rough, fiber-like surface catches only subdued glancing highlights.
    // Keep photographic albedo/normal maps and offline procedural fallbacks.
    const grass=r.material(new THREE.MeshPhysicalMaterial({
      color:'#ffffff',map:colour,normalMap:normal,normalScale:new THREE.Vector2(.66,.66),
      roughness:.96,metalness:0,sheen:.08,sheenColor:new THREE.Color('#a4b88e'),sheenRoughness:1
    }));
    // Colour comes from photographed short turf; the mowing direction and wear
    // are in world metres, so they do not stretch with camera or device size.
    grass.onBeforeCompile=shader=>{
      shader.uniforms.pitchCut={value:new THREE.Vector2(mouth.line,Math.PI*Math.max(4,Math.min(10,Math.round(width/5.4)))/mouth.line)};
      shader.uniforms.pitchWear={value:new THREE.Vector2(spot,mouth.width/2)};
      shader.vertexShader='varying vec3 vFootballGround;\n'+shader.vertexShader;
      shader.vertexShader=shader.vertexShader.replace('#include <worldpos_vertex>',
        '#include <worldpos_vertex>\nvFootballGround=(modelMatrix*vec4(transformed,1.0)).xyz;');
      shader.fragmentShader='varying vec3 vFootballGround;\nuniform vec2 pitchCut;\nuniform vec2 pitchWear;\n'+shader.fragmentShader;
      shader.fragmentShader=shader.fragmentShader.replace('#include <map_fragment>',`#include <map_fragment>
        #ifdef USE_MAP
          vec2 ground=vFootballGround.xz;
          // Opposing cuts catch the light differently. Filter the edge in
          // screen space to keep long shots stable when the camera travels.
          float row=(ground.x+pitchCut.x)*pitchCut.y;
          float edge=max(.085,fwidth(row)*.75);
          float cut=smoothstep(-edge,edge,sin(row));
          vec3 bladeTint=mix(vec3(.215,.92,.238),vec3(.38,1.18,.254),cut);
          // Resample the local scan across and along the grain. Different
          // scales break up repetition, down to small scuffs around the spots.
          float nap=texture2D(map,vec2(vMapUv.y,-vMapUv.x)*4.7).g;
          float patchTone=texture2D(map,mat2(.31,.17,-.17,.31)*vMapUv).g;
          float turfLight=mix(.11,dot(sampledDiffuseColor.rgb,vec3(.2126,.7152,.0722)),.57);
          vec2 goalZone=vec2((abs(ground.x)-pitchCut.x+.62)/1.18,ground.y/pitchWear.y);
          vec2 penaltyZone=vec2(abs(ground.x)-pitchWear.x,ground.y);
          float wear=.55*exp(-dot(goalZone,goalZone))+.39*exp(-3.2*dot(penaltyZone,penaltyZone))
            +.24*exp(-1.35*dot(ground,ground));
          float scuff=clamp(wear*(.5+3.1*nap+1.9*patchTone),0.,.65);
          float grain=clamp(.76+nap*1.48+patchTone*.96,.78,1.44);
          vec3 sward=mix(bladeTint,vec3(.94,.83,.44),scuff)*turfLight;
          diffuseColor.rgb=mix(sward,sampledDiffuseColor.rgb,.085)*grain;
        #endif`);
    };
    grass.customProgramCacheKey=()=>`academy-turf-v6-${width}-${depth}`;
    const surrounding=r.mesh(r.geometry(new THREE.PlaneGeometry(width+60,depth+60)),r.paint('#52663c',1),scene);
    surrounding.rotation.x=-Math.PI/2;surrounding.position.y=-.018;surrounding.receiveShadow=true;
    const field=r.mesh(r.geometry(new THREE.PlaneGeometry(width+1.6,depth+1.6)),grass,scene);
    field.name='football-playing-surface';
    field.rotation.x=-Math.PI/2;field.receiveShadow=true;

    // Low grass tips give near-foot views a real silhouette without a
    // transparent texture forest or a separate draw for every blade.
    const vertices:number[]=[],normals:number[]=[],colours:number[]=[];
    const blades=Math.min(16000,Math.round(width*depth*32));
    const shade=new THREE.Color();
    for(let i=0;i<blades;i++){
      const x=(random()-.5)*(width+.7),z=(random()-.5)*(depth+.7),height=.012+random()*.014;
      const angle=random()*Math.PI*2,dx=Math.cos(angle)*.004,dz=Math.sin(angle)*.004;
      const leanX=Math.sin(angle)*height*.2,leanZ=Math.cos(angle)*height*.2;
      shade.setHSL(.32+random()*.035,.44+random()*.12,.29+random()*.055);
      const points=[[x-dx,.001,z-dz],[x+dx,.001,z+dz],[x+leanX,height,z+leanZ]];
      for(const point of points){vertices.push(...point);normals.push(0,.82,.57);colours.push(shade.r,shade.g,shade.b);}
    }
    const bladeShape=r.geometry(new THREE.BufferGeometry());
    bladeShape.setAttribute('position',new THREE.Float32BufferAttribute(vertices,3));
    bladeShape.setAttribute('normal',new THREE.Float32BufferAttribute(normals,3));
    bladeShape.setAttribute('color',new THREE.Float32BufferAttribute(colours,3));
    const tipSurface=r.standard('#ffffff',{vertexColors:true,side:THREE.DoubleSide,roughness:1,transparent:true,depthWrite:false,alphaTest:.05});
    tipSurface.onBeforeCompile=shader=>{
      shader.vertexShader='varying vec3 vFootballBlade;\n'+shader.vertexShader;
      shader.vertexShader=shader.vertexShader.replace('#include <worldpos_vertex>','#include <worldpos_vertex>\nvFootballBlade=(modelMatrix*vec4(transformed,1.0)).xyz;');
      shader.fragmentShader='varying vec3 vFootballBlade;\n'+shader.fragmentShader;
      shader.fragmentShader=shader.fragmentShader.replace('#include <alphatest_fragment>','diffuseColor.a*=1.0-smoothstep(3.0,7.0,distance(cameraPosition,vFootballBlade));\n#include <alphatest_fragment>');
    };
    tipSurface.customProgramCacheKey=()=> 'academy-grass-tips-v2';
    const tips=r.mesh(bladeShape,tipSurface,scene);
    tips.receiveShadow=true;
    // Continuous access paths remain outside every editable/playable point.
    const paths:MeshPiece[]=[];
    for(const side of [-1,1]){
      paths.push({shape:r.box,surface:r.paint('#8a8067',1),position:[0,-.045,side*(depth/2+3.4)],scale:[width+11,.08,2.1]});
      paths.push({shape:r.box,surface:r.paint('#8a8067',1),position:[side*(width/2+3.4),-.045,0],scale:[2.1,.08,depth+7]});
    }
    r.batch(paths,scene,false);
  }

  function markings(){
    const vertices:number[]=[],normals:number[]=[],uv:number[]=[];
    function segment(x1:number,z1:number,x2:number,z2:number,line=.089){
      const length=Math.hypot(x2-x1,z2-z1);if(length<.0001)return;
      const dx=-(z2-z1)/length*line/2,dz=(x2-x1)/length*line/2;
      const corners=[[x1+dx,.015,z1+dz],[x1-dx,.015,z1-dz],[x2+dx,.015,z2+dz],[x2-dx,.015,z2-dz]];
      for(const i of [0,2,1,2,3,1]){vertices.push(...corners[i]);normals.push(0,1,0);uv.push(0,0);}
    }
    function rectangle(left:number,top:number,right:number,bottom:number){segment(left,top,right,top);segment(right,top,right,bottom);segment(right,bottom,left,bottom);segment(left,bottom,left,top);}
    function arc(cx:number,cz:number,radius:number,start:number,end:number,parts=64){
      for(let i=0;i<parts;i++){const a=start+(end-start)*i/parts,b=start+(end-start)*(i+1)/parts;segment(cx+Math.cos(a)*radius,cz+Math.sin(a)*radius,cx+Math.cos(b)*radius,cz+Math.sin(b)*radius);}
    }
    const x=mouth.line,z=depth/2-.28,penalty=fullSize?20.16:depth*.24;
    const six=fullSize?9.16:Math.max(penalty*.58,mouth.width*.5+.24);
    const radius=fullSize?9.15:Math.min(boxDepth*.55,penalty*.8);
    // Clip the arc where it meets the box. Its centre is the penalty spot.
    const halfAngle=Math.acos((spot-(x-boxDepth))/radius);
    rectangle(-x,-z,x,z);segment(0,-z,0,z);arc(0,0,fullSize?9.15:Math.min(depth*.15,width*.2),0,Math.PI*2);
    for(const side of [-1,1]){
      rectangle(side<0?-x:x-boxDepth,-penalty,side<0?-x+boxDepth:x,penalty);
      rectangle(side<0?-x:x-(fullSize?5.5:boxDepth*.37),-six,side<0?-x+(fullSize?5.5:boxDepth*.37):x,six);
      const direction=side<0?0:Math.PI;
      arc(side*spot,0,radius,direction-halfAngle,direction+halfAngle,32);
      for(const end of [-1,1])arc(side*x,end*z,fullSize?1:.45,side<0?(end<0?0:-Math.PI/2):(end<0?Math.PI/2:Math.PI),side<0?(end<0?Math.PI/2:0):(end<0?Math.PI:Math.PI*1.5),12);
    }
    const data=r.geometry(new THREE.BufferGeometry());data.setAttribute('position',new THREE.Float32BufferAttribute(vertices,3));
    data.setAttribute('normal',new THREE.Float32BufferAttribute(normals,3));data.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2));
    const lines=r.mesh(data,linePaint,scene);lines.name='football-pitch-markings';lines.receiveShadow=true;
    const mark=r.geometry(new THREE.CircleGeometry(.09,24));
    for(const x of [0,-spot,spot]){
      const dot=r.mesh(mark,linePaint,scene);dot.rotation.x=-Math.PI/2;dot.position.set(x,.017,0);dot.receiveShadow=true;
    }
  }

  function goals(){
    // Keep the net and supports attached to the frame. Practice already
    // supplies centre distances, while matchGoal specifies the clear opening.
    const goalWidth=matchGoal?2*matchFrameAxis(mouth.width/2):mouth.width;
    const height=matchGoal?matchFrameAxis(mouth.height):mouth.height;
    const radius=GOAL_FRAME_RADIUS,netDepth=1.25;
    for(const side of [-1,1]){
      const goal=new THREE.Group();goal.name='football-goal';goal.position.x=side*mouth.line;scene.add(goal);
      const pieces:MeshPiece[]=[];
      for(const z of [-goalWidth/2,goalWidth/2]){
        pieces.push({shape:r.cylinder,surface:linePaint,position:[0,height/2,z],scale:[radius,height,radius]});
        pieces.push({shape:r.cylinder,surface:steel,position:[side*netDepth,height*.43,z],scale:[.027,height*.86,.027],rotation:[0,0,-side*.1]});
        pieces.push({shape:r.cylinder,surface:linePaint,position:[side*netDepth/2,.04,z],scale:[.027,netDepth,.027],rotation:[0,0,Math.PI/2]});
      }
      pieces.push({shape:r.cylinder,surface:linePaint,position:[0,height,0],scale:[radius,goalWidth,radius],rotation:[Math.PI/2,0,0]});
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

  // Three static, scene-owned LED designs are shared between the opposite sides.
  // Illustration only: approved campaign content and scheduling are separate.
  function ledSurface(text:string,tint:string,accent:string,crest=false){
    const board=r.canvasMap(1536,192,paint=>{
      const background=paint.createLinearGradient(0,0,1536,192);
      background.addColorStop(0,ink);background.addColorStop(.64,tint);background.addColorStop(1,ink);
      paint.fillStyle=background;paint.fillRect(0,0,1536,192);
      paint.fillStyle=accent;paint.globalAlpha=.22;
      for(let x=14;x<1536;x+=192){paint.fillRect(x,15,114,2);paint.fillRect(x+48,160,103,2);}
      paint.globalAlpha=1;
      paint.fillRect(0,176,1536,5);
      paint.fillStyle=white;paint.font='800 79px sans-serif';paint.textBaseline='middle';paint.textAlign='center';
      paint.fillText(text,824,93,1260);
    });
    if(crest)r.brand(image=>{board.context.drawImage(image,36,24,128,128);board.map.needsUpdate=true;});
    return r.material(new THREE.MeshBasicMaterial({map:board.map,side:THREE.DoubleSide}));
  }
  function ledPerimeter(){
    const club=ledSurface('ΛΕΥΤΕΡΙΑ FC','#352a12',gold,true);
    const school=ledSurface('ΣΧΟΛΗ ΠΟΔΟΣΦΑΙΡΟΥ','#132d33','#83b4b1');
    const training=ledSurface('ΜΑΘΑΙΝΟΥΜΕ ΜΑΖΙ','#243015','#a0b977');
    const height=.84,y=.47; // Top .89m, fractionally lower than the previous board.
    const longRun=width*.90,gap=Math.min(.72,width*.07),strip=(longRun-gap)/2;
    for(const panel of [club,school,training]){
      const map=panel.map!;
      map.wrapS=THREE.RepeatWrapping;
      map.repeat.x=Math.max(1,Math.round((panel===training?depth*.88:strip)/(8*height)));
    }
    const touchline=r.geometry(new THREE.PlaneGeometry(strip,height));
    const goalLine=r.geometry(new THREE.PlaneGeometry(depth*.88,height));
    for(const side of [-1,1]){
      const z=side*(depth/2+2.02),x=side*(width/2+2.52);
      const turn=side<0?0:Math.PI;
      for(const [offset,surface] of [[-1,club],[1,school]] as const){
        const panel=r.mesh(touchline,surface,scene);
        panel.name='Stadium LED touchline';panel.position.set(offset*(strip+gap)/2,y,z);panel.rotation.y=turn;
      }
      const panel=r.mesh(goalLine,training,scene);
      panel.name='Stadium LED goal line';panel.position.set(x,y,0);panel.rotation.y=side<0?Math.PI/2:-Math.PI/2;
    }
  }

  /** Game-only upper deck: two independent halves on each of four sides,
   * with separate rear backing; no detailed second crowd or extra maps. */
  function createUpperDeck(){
    const sections:UpperDeckSection[]=[],stone=r.paint('#82908c',.85),detail=r.paint('#293a42',.68,.16);
    for(const alongX of [true,false]){
      const span=(alongX?width:depth)+3.6,joint=.68,length=(span-joint)/2;
      const columns=Math.min(22,Math.max(9,Math.ceil(length/.84))),columnWidth=length/columns;
      for(const side of [-1,1])for(const end of [-1,1]){
        const group=new THREE.Group(),pieces:MeshPiece[]=[];
        const centre=end*(length+joint)/2,start=(alongX?depth:width)/2+3.2;
        group.name=alongX?`Stadium upper deck ${side} ${end}`:`Stadium upper deck end ${side} ${end}`;scene.add(group);
        const put=(surface:THREE.Material,x:number,y:number,z:number,w:number,h:number,l:number)=>
          pieces.push({shape:r.box,surface,position:alongX?[centre+x,y,side*z]:[side*z,y,centre+x],
            scale:alongX?[w,h,l]:[l,h,w]});
        // Vertical joints and lintel break up the strip beneath the stepped tier.
        put(detail,0,4.91,start,length,.64,.20);
        put(stone,0,5.25,start-.08,length,.10,.38);
        put(stone,0,4.52,start+.67,length,.45,1.48);
        for(const pier of [-1,1])put(stone,pier*(length/2-.28),5.03,start+.16,.32,.80,.56);
        for(let row=0;row<7;row++){
          const height=5.32+row*.43,z=start+.64+row*.68;
          put(stone,0,height-.15,z,length,.32,.76);
          put(detail,0,height-.08,z-.34,length,.095,.07);
          for(let column=0;column<columns;column++){
            if(column===Math.floor(columns/2))continue; // one open aisle per section
            const x=(column+.5-columns/2)*columnWidth;
            put(detail,x,height+.13,z+.09,columnWidth*.68,.27,.25);
          }
        }
        put(detail,0,8.43,start+5.34,length,.20,.27);
        put(stone,0,8.02,start+5.42,length,.70,.24);
        r.batch(pieces,group,false);
        const box=new THREE.Box3().setFromObject(group);
        sections.push({group,centre:box.getCenter(new THREE.Vector3()),half:box.getSize(new THREE.Vector3()).multiplyScalar(.5)});

        // Recessed panels leave open bays behind the lower seats. Keep their
        // bounds separate so a local cut never removes the tier above them.
        const backing=new THREE.Group(),parts:MeshPiece[]=[],radial=(alongX?depth:width)/2,clear=length-.88;
        backing.name=alongX?`Stadium backing ${side} ${end}`:`Stadium backing end ${side} ${end}`;scene.add(backing);
        const part=(x:number,y:number,q:number,w:number,h:number,l:number)=>
          parts.push({shape:r.box,surface:stone,position:alongX?[centre+x,y,side*(radial+q)]:[side*(radial+q),y,centre+x],
            scale:alongX?[w,h,l]:[l,h,w]});
        // The piers cross the ground and existing roof, then meet the rear
        // upper stone; these are deliberate structural joints.
        for(const pier of [-1,1])part(pier*(length/2-.28),3.83,8.85,.32,7.74,.40);
        part(0,2.72,8.85,clear,.16,.40);
        part(0,3.975,8.85,clear,.15,.40);
        for(const panel of [-1,1])part(panel*clear*.36,3.35,8.81,clear*.28,1.10,.16);
        r.batch(parts,backing,false);
        const backingBox=new THREE.Box3().setFromObject(backing);
        sections.push({group:backing,centre:backingBox.getCenter(new THREE.Vector3()),
          half:backingBox.getSize(new THREE.Vector3()).multiplyScalar(.5)});
      }
    }
    return sections;
  }

  function stadium(){
    const roofs:RoofSector[]=[];
    const eaves=new THREE.InstancedMesh(r.box,steel,8),trim=new THREE.Object3D();
    eaves.name='Stadium eaves';eaves.instanceMatrix.setUsage(THREE.DynamicDrawUsage);scene.add(eaves);
    function roof(axis:'x'|'z',side:number,start:number,span:number){
      // Off-centre architectural seam, fixed for all pitch sizes and poses.
      let begin=-span/2;
      for(const [index,fraction] of [.62,.38].entries()){
        const length=span*fraction,centre=begin+length/2;
        const alongX=axis==='x';
        const slab=r.solid(r.box,darkSteel,scene,alongX?centre:start+side*1.2,4.35,
          alongX?start+side*1.2:centre,alongX?length:4.8,.14,alongX?4.8:length,false);
        slab.name=`Stadium roof ${axis} ${side} ${index}`;
        if(alongX)slab.rotation.x=-side*.065;else slab.rotation.z=side*.065;
        trim.position.set(alongX?centre:start-side*1.18,4.22,alongX?start-side*1.18:centre);
        trim.scale.set(alongX?length:.11,.22,alongX?.11:length);trim.updateMatrix();
        const box=new THREE.Box3().setFromObject(slab);
        eaves.setMatrixAt(roofs.length,trim.matrix);
        // Test both authored boxes independently, not their empty combined volume.
        roofs.push({
          roof:{mesh:slab,centre:box.getCenter(new THREE.Vector3()),half:box.getSize(new THREE.Vector3()).multiplyScalar(.5)},
          eave:{matrix:trim.matrix.clone(),centre:trim.position.clone(),half:trim.scale.clone().multiplyScalar(.5)}
        });
        begin+=length;
      }
    }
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
      roof('x',side,start,width+7);
      for(const x of [-width/2-2,0,width/2+2])pieces.push({shape:r.cylinder,surface:steel,position:[x,2.05,start+side*2.7],scale:[.065,4.1,.065]});
      pieces.push({shape:r.box,surface:darkSteel,position:[0,.43,side*(depth/2+2.1)],scale:[width+7,.86,.12]});
    }
    for(const side of [-1,1]){
      const start=side*(width/2+5.4);
      for(let row=0;row<rows;row++){
        const x=start+side*row*.7,y=.16+row*.36;
        pieces.push({shape:r.box,surface:concrete,position:[x,y-.06,0],scale:[.78,.3,depth+5]});
        for(let column=0;column<endColumns;column++)seating(side<0?2:3,x,y+.27,(column-(endColumns-1)/2)*.58,side>0?Math.PI/2:-Math.PI/2,row,column);
      }
      roof('z',side,start,depth+7);
      for(const z of [-depth/2-2,0,depth/2+2])pieces.push({shape:r.cylinder,surface:steel,position:[start+side*2.7,2.05,z],scale:[.065,4.1,.065]});
      pieces.push({shape:r.box,surface:darkSteel,position:[side*(width/2+2.6),.43,0],scale:[.12,.86,depth+4]});
    }
    eaves.computeBoundingSphere();
    r.batch(pieces,scene,false);
    if(!customVenue)ledPerimeter();
    const crowdSurface=r.standard('#ffffff',{roughness:1});
    const crowdUnit=r.geometry(new THREE.SphereGeometry(1,8,6));
    const joint=r.geometry(new THREE.CylinderGeometry(1,1,1,6));
    const crowdTemplate=new THREE.Group();
    const crowdBody=r.batch([
      {shape:crowdUnit,surface:crowdSurface,position:[0,.16,0],scale:[.145,.23,.105]},
      {shape:joint,surface:crowdSurface,position:[-.155,.1,-.025],scale:[.047,.25,.047],rotation:[-.22,0,-.1]},
      {shape:joint,surface:crowdSurface,position:[.155,.1,-.025],scale:[.047,.25,.047],rotation:[-.22,0,.1]},
      {shape:joint,surface:crowdSurface,position:[-.14,-.025,-.105],scale:[.035,.2,.035],rotation:[-1.25,0,.1]},
      {shape:joint,surface:crowdSurface,position:[.14,-.025,-.105],scale:[.035,.2,.035],rotation:[-1.25,0,-.1]}
    ],crowdTemplate,false)[0].geometry;
    const trousers=r.paint('#263038',1);
    const crowdLegs=r.batch([-1,1].flatMap(sign=>([
      {shape:joint,surface:trousers,position:[sign*.09,-.075,-.12],scale:[.066,.27,.066],rotation:[Math.PI/2,0,0]} as MeshPiece,
      {shape:joint,surface:trousers,position:[sign*.09,-.24,-.255],scale:[.046,.3,.046]},
      {shape:crowdUnit,surface:trousers,position:[sign*.09,-.39,-.29],scale:[.055,.035,.1]}
    ])),crowdTemplate,false)[0].geometry;
    const crowdHead=r.geometry(new THREE.SphereGeometry(1,8,6));
    const crowdHair=r.geometry(new THREE.SphereGeometry(1,8,5,0,Math.PI*2,0,Math.PI*.56));
    for(const section of sections){
      const seats=new THREE.InstancedMesh(seatShape,seatSurface,section.seats.length),backs=new THREE.InstancedMesh(backShape,seatSurface,section.seats.length);
      scene.add(seats,backs);seats.receiveShadow=backs.receiveShadow=true;
      section.seats.forEach((seat,index)=>{
        transform.position.set(seat.x,seat.y,seat.z);transform.rotation.set(0,seat.turn,0);transform.scale.set(1,1,1);transform.updateMatrix();seats.setMatrixAt(index,transform.matrix);seats.setColorAt(index,colour.set(seat.colour));
        transform.position.x+=Math.sin(seat.turn)*.18;transform.position.z+=Math.cos(seat.turn)*.18;transform.position.y+=.2;transform.updateMatrix();backs.setMatrixAt(index,transform.matrix);backs.setColorAt(index,colour);
      });
      for(const value of [seats,backs]){value.instanceMatrix.needsUpdate=true;value.computeBoundingSphere();}
      if(section.crowd.length){
        const bodies=new THREE.InstancedMesh(crowdBody,crowdSurface,section.crowd.length);
        const legs=new THREE.InstancedMesh(crowdLegs,trousers,section.crowd.length);
        const heads=new THREE.InstancedMesh(crowdHead,crowdSurface,section.crowd.length);
        const hair=new THREE.InstancedMesh(crowdHair,r.paint('#28241f',1),section.crowd.length);
        scene.add(bodies,legs,heads,hair);
        section.crowd.forEach((person,i)=>{
          transform.position.set(person.x,person.y,person.z);transform.rotation.set(.08,person.turn,0);transform.scale.set(1,1,1);transform.updateMatrix();
          bodies.setMatrixAt(i,transform.matrix);legs.setMatrixAt(i,transform.matrix);bodies.setColorAt(i,colour.set(person.colour));
          transform.position.y+=.49;transform.scale.set(.078,.106,.08);transform.updateMatrix();heads.setMatrixAt(i,transform.matrix);heads.setColorAt(i,colour.set(i%3?'#ac8666':'#6f5039'));
          transform.position.y+=.006;transform.scale.set(.08,.107,.081);transform.updateMatrix();hair.setMatrixAt(i,transform.matrix);
        });
        for(const value of [bodies,legs,heads,hair]){value.instanceMatrix.needsUpdate=true;value.computeBoundingSphere();}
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
    return roofSightlines(width,depth,roofs,eaves,upperDeck?createUpperDeck():[]);
  }
  turf();markings();goals();
  if(!customVenue)return stadium();
  const flags:MeshPiece[]=[];
  for(const x of [-mouth.line,mouth.line])for(const z of [-depth/2+.28,depth/2-.28]){
    flags.push({shape:r.cylinder,surface:linePaint,position:[x,.75,z],scale:[.014,1.5,.014]});
    flags.push({shape:r.box,surface:r.paint(gold),position:[x+.12,1.38,z],scale:[.24,.19,.008]});
  }
  r.batch(flags,scene,false);
  return (_position:THREE.Vector3)=>{};
}
