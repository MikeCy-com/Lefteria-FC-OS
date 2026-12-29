/** Presentation adapter for existing v1 drill frames. It never writes a drill. */
import * as THREE from 'three';
import {createFootballResources,FOOTBALL_COLOURS,type FootballResources} from '../football/resources.ts';
import {createFootballEnvironment} from '../football/environment.ts';
import {createFootballBall,FOOTBALL_RADIUS,rollFootballBall} from '../football/equipment.ts';
import {createFootballPlayers,poseFootballPlayer,type FootballPlayer} from '../football/players.ts';
import {configureFootballRenderer,footballPixelRatio} from '../football/renderer.ts';
import type {FootballGraphicsQuality} from '../football/graphics-quality.ts';
import {objectKinds,type ObjectKind,type Position} from './drill-animation.ts';
import type {TacticalCamera} from './drill-perspective.ts';
import {DRILL_PITCH,drillPointToWorld,drillWorldToPoint,drillPointerNdc,nearestDrillTouchTarget,drillDragPosition,drillCameraPose,type DrillWorldPoint} from './drill-scene-input.ts';

export type DrillSceneState={
  positions:readonly Position[];objects:readonly ObjectKind[];nextPositions?:readonly Position[];
  selected:number;editable:boolean;playing:boolean;reducedMotion:boolean;frameIndex:number;
  camera:TacticalCamera;focused:boolean;zoom:number;
};
export type DrillSceneOptions={
  onSelect:(index:number)=>void;onPosition:(index:number,point:Position)=>void;
  onFailure:()=>void;
  quality?:FootballGraphicsQuality;
};
export type DrillScene={update:(state:DrillSceneState)=>void;resize:()=>void;setQuality:(quality:FootballGraphicsQuality)=>void;cancelDrag:()=>void;dispose:()=>void};
type Item={key:string;kind:ObjectKind;index:number;group:THREE.Group;pick:THREE.Mesh;player?:FootballPlayer;last:THREE.Vector3};
type Drag={id:number;index:number;start:Position;ground:DrillWorldPoint;x:number;y:number;moved:boolean;target:Position|null};

function validState(state:DrillSceneState){
  return state.objects.length>0&&state.objects.length<=16&&state.positions.length===state.objects.length&&
    state.objects.every(kind=>objectKinds.includes(kind))&&state.positions.every(point=>
      Number.isFinite(point.x)&&Number.isFinite(point.y)&&point.x>=0&&point.x<=100&&point.y>=0&&point.y<=100);
}

/** Props are snapshots. Never retain writable arrays owned by the editor. */
function copyState(state:DrillSceneState):DrillSceneState{
  return {...state,objects:[...state.objects],positions:state.positions.map(point=>({...point})),
    nextPositions:state.nextPositions?.map(point=>({...point}))};
}

function equipment(r:FootballResources,kind:ObjectKind,index:number):Item{
  const group=new THREE.Group(),surface=r.paint(FOOTBALL_COLOURS.white),ink=r.paint(FOOTBALL_COLOURS.ink);
  let box:[number,number,number]=[.7,.7,.7],height=.3;
  if(kind==='ball'){
    const ball=createFootballBall(r,group);ball.position.y=FOOTBALL_RADIUS;
  }else if(kind==='cone'){
    const orange=r.paint('#ef8338',.8);
    r.solid(r.box,orange,group,0,.035,0,.44,.07,.44);
    r.solid(r.geometry(new THREE.ConeGeometry(.17,.48,16)),orange,group,0,.3,0,1,1,1);
    r.solid(r.geometry(new THREE.CylinderGeometry(.085,.108,.07,16)),surface,group,0,.32,0,1,1,1);
  }else if(kind==='mannequin'){
    const gold=r.paint(FOOTBALL_COLOURS.gold,.7),post=r.paint('#485054',.65,.3);
    r.solid(r.box,ink,group,0,.055,0,.7,.11,.5);
    r.solid(r.cylinder,post,group,0,.58,0,.035,1.05,.035);
    r.solid(r.box,gold,group,0,1.18,0,.48,.65,.08);
    r.solid(r.sphere,gold,group,0,1.66,0,.13,.16,.065);
    box=[.7,1.9,.45];height=.95;
  }else if(kind==='goal'){
    const frame=r.paint('#e5e8e4',.5,.15);
    for(const side of [-1,1]){
      r.solid(r.cylinder,frame,group,0,.95,side*1.5,.045,1.9,.045);
      r.solid(r.box,frame,group,.55,.045,side*1.5,1.18,.065,.065);
    }
    const bar=r.solid(r.cylinder,frame,group,0,1.9,0,.045,3.06,.045);bar.rotation.x=Math.PI/2;
    const net:number[]=[];
    for(let i=0;i<=15;i++){
      const z=-1.5+i*.2;net.push(0,1.89,z,1.1,.04,z,1.1,.04,z,1.1,1.53,z);
    }
    for(let i=0;i<=9;i++){
      const y=.04+i*.165;net.push(1.1,y,-1.5,1.1,y,1.5);
      for(const side of [-1,1])net.push(0,y*1.23,side*1.5,1.1,y,side*1.5);
    }
    const shape=r.geometry(new THREE.BufferGeometry());shape.setAttribute('position',new THREE.Float32BufferAttribute(net,3));
    group.add(new THREE.LineSegments(shape,r.material(new THREE.LineBasicMaterial({color:'#e4e6dc',transparent:true,opacity:.7}))));
    box=[1.25,2.1,3.2];height=1.05;
  }
  const pick=new THREE.Mesh(r.box,r.material(new THREE.MeshBasicMaterial({side:THREE.DoubleSide})));
  pick.scale.set(...box);pick.position.y=height;pick.userData.drillIndex=index;
  return {key:`${index}:${kind}`,kind,index,group,pick,last:new THREE.Vector3()};
}

export function createDrillScene(canvas:HTMLCanvasElement,initial:DrillSceneState,options:DrillSceneOptions):DrillScene{
  if(!validState(initial))throw new Error('Invalid drill scene.');
  const renderer=new THREE.WebGLRenderer({canvas,antialias:true,alpha:false,powerPreference:options.quality==='high'?'high-performance':'low-power'});
  configureFootballRenderer(renderer);
  const scene=new THREE.Scene(),camera=new THREE.PerspectiveCamera(44,1,.08,600);
  const raycaster=new THREE.Raycaster(),ground=new THREE.Plane(new THREE.Vector3(0,1,0),0),intersection=new THREE.Vector3();
  const r=createFootballResources(renderer,()=>requestRender());
  let protectRoofView:ReturnType<typeof createFootballEnvironment>;
  let makePlayer:ReturnType<typeof createFootballPlayers>;
  const pool=new Map<string,Item>();
  let state=copyState(initial),items:Item[]=[],alive=true,failed=false,frame=0,lastTime=0,lastWidth=0,lastHeight=0;
  let graphicsQuality:FootballGraphicsQuality=options.quality??'auto';
  let drag:Drag|null=null,visible=document.visibilityState!=='hidden',inView=true;
  let resizeObserver:ResizeObserver|undefined,visibilityObserver:IntersectionObserver|undefined;
  const oldTouchAction=canvas.style.touchAction,oldCursor=canvas.style.cursor;
  const selection=r.mesh(r.geometry(new THREE.RingGeometry(.39,.43,48)),
    r.material(new THREE.MeshBasicMaterial({color:FOOTBALL_COLOURS.gold,side:THREE.DoubleSide,transparent:true,opacity:.9,depthWrite:false,toneMapped:false})),scene);
  selection.rotation.x=-Math.PI/2;selection.position.y=.025;
  const pathGeometry=r.geometry(new THREE.BufferGeometry());
  pathGeometry.setAttribute('position',new THREE.Float32BufferAttribute(new Float32Array(16*6),3).setUsage(THREE.DynamicDrawUsage));
  pathGeometry.setAttribute('lineDistance',new THREE.Float32BufferAttribute(new Float32Array(16*2),1).setUsage(THREE.DynamicDrawUsage));
  const paths=new THREE.LineSegments(pathGeometry,r.material(new THREE.LineDashedMaterial({color:FOOTBALL_COLOURS.gold,dashSize:.28,gapSize:.2,transparent:true,opacity:.65,depthWrite:false})));
  paths.frustumCulled=false;scene.add(paths);

  function stopFrame(){if(frame)cancelAnimationFrame(frame);frame=0;}
  function requestRender(){if(!alive||failed||!visible||!inView||frame)return;frame=requestAnimationFrame(render);}
  function pointFor(index:number){return drag?.index===index&&drag.target?drag.target:state.positions[index];}
  function placeCamera(){
    const focus=state.positions[state.selected]??{x:50,y:50};
    const pose=drillCameraPose(state.camera,focus,camera.aspect,state.focused,state.zoom);
    // Keep the camera fixed under the pointer while dragging; the next render
    // after release can follow the committed player position again.
    if(drag)return;
    camera.position.set(pose.position.x,pose.position.y,pose.position.z);
    camera.lookAt(pose.target.x,pose.target.y,pose.target.z);camera.updateMatrixWorld();
  }
  function updatePaths(){
    const position=pathGeometry.getAttribute('position') as THREE.BufferAttribute;
    const distances=pathGeometry.getAttribute('lineDistance') as THREE.BufferAttribute;
    let count=0;
    if(!state.playing&&state.nextPositions?.length===state.positions.length){
      for(let index=0;index<state.positions.length;index++){
        const from=pointFor(index),to=state.nextPositions[index];
        if(!to||!Number.isFinite(to.x)||!Number.isFinite(to.y)||(from.x===to.x&&from.y===to.y))continue;
        const a=drillPointToWorld(from),b=drillPointToWorld(to);
        distances.setX(count,0);position.setXYZ(count++,a.x,.028,a.z);
        distances.setX(count,Math.hypot(b.x-a.x,b.z-a.z));position.setXYZ(count++,b.x,.028,b.z);
      }
    }
    pathGeometry.setDrawRange(0,count);position.needsUpdate=true;distances.needsUpdate=true;paths.visible=count>0;
  }
  function syncObjects(){
    for(const item of pool.values())item.group.visible=false;
    items=state.objects.map((kind,index)=>{
      const key=`${index}:${kind}`;
      let item=pool.get(key);
      if(!item){
        if(kind==='player'||kind==='opponent'||kind==='keeper'){
          const player=makePlayer({id:index+1,kit:kind==='player'?'home':kind==='opponent'?'away':'keeper'});
          player.pick.userData.drillIndex=index;
          item={key,kind,index,group:player.group,pick:player.pick,player,last:new THREE.Vector3()};
        }else item=equipment(r,kind,index);
        const point=drillPointToWorld(state.positions[index]);
        item.group.position.set(point.x,0,point.z);item.last.copy(item.group.position);
        if(item.player){item.player.angle=Math.atan2(-point.x,-point.z)||0;item.player.targetAngle=item.player.angle;}
        pool.set(key,item);scene.add(item.group);
      }
      item.group.visible=true;return item;
    });
  }
  function render(now:number){
    frame=0;if(!alive||failed||!visible||!inView)return;
    try{
      const delta=lastTime?Math.max(.001,Math.min(.05,(now-lastTime)/1000)):1/60;lastTime=now;
      placeCamera();
      let settling=false;
      for(const item of items){
        const point=drillPointToWorld(pointFor(item.index));
        const dx=point.x-item.last.x,dz=point.z-item.last.z,distance=Math.hypot(dx,dz);
        item.group.position.set(point.x,0,point.z);
        if(item.player){
          const player=item.player,previousAngle=player.angle;
          if(distance>.00001&&state.playing)player.targetAngle=Math.atan2(dx,dz);
          const turn=Math.atan2(Math.sin(player.targetAngle-player.angle),Math.cos(player.targetAngle-player.angle));
          const animate=state.playing&&!state.reducedMotion;
          player.angle+=turn*(animate?1-Math.exp(-delta*17):1);item.group.rotation.y=player.angle;
          poseFootballPlayer(player,now,delta,animate,camera.position.distanceTo(item.group.position),animate?distance:0,player.angle-previousAngle);
          const labelSize=state.focused?.34:Math.max(.45,camera.position.distanceTo(item.group.position)*.027);
          player.label.visible=!state.focused||state.selected===item.index;player.label.scale.set(labelSize,labelSize,1);
          if(animate&&(player.stride>.001||Math.abs(player.lean)>.0001||Math.abs(player.turn)>.0001||Math.abs(turn)>.001))settling=true;
          item.pick.position.set(point.x,.91,point.z);
        }else{
          item.pick.position.x=point.x;item.pick.position.z=point.z;
          if(item.kind==='ball'&&state.playing&&!state.reducedMotion)rollFootballBall(item.group.children[0],dx,dz);
        }
        item.pick.updateMatrixWorld();item.last.copy(item.group.position);
      }
      const selected=items[state.selected];selection.visible=!!selected;
      if(selected){
        const size=selected.kind==='goal'?3:selected.kind==='ball'?.65:1;
        selection.scale.set(size,size,1);selection.position.set(selected.group.position.x,.025,selected.group.position.z);
      }
      updatePaths();protectRoofView(camera.position);renderer.render(scene,camera);
      if(settling)requestRender();
    }catch{fail();}
  }
  function fail(){if(!alive||failed)return;failed=true;stopFrame();releaseDrag(false);options.onFailure();}
  function resize(){
    if(!alive||failed)return;const rect=canvas.getBoundingClientRect();if(rect.width<1||rect.height<1)return;
    if(drag&&(rect.width!==lastWidth||rect.height!==lastHeight))releaseDrag(false);
    lastWidth=rect.width;lastHeight=rect.height;
    renderer.setPixelRatio(footballPixelRatio(rect.width,rect.height,window.devicePixelRatio||1,graphicsQuality));
    renderer.setSize(Math.round(rect.width),Math.round(rect.height),false);camera.aspect=rect.width/rect.height;camera.updateProjectionMatrix();
    requestRender();
  }
  function ray(clientX:number,clientY:number,captured=false){
    const point=drillPointerNdc(clientX,clientY,canvas.getBoundingClientRect(),captured);if(!point)return false;
    raycaster.setFromCamera(new THREE.Vector2(point.x,point.y),camera);return true;
  }
  function groundPoint(clientX:number,clientY:number,captured=false):DrillWorldPoint|null{
    if(!ray(clientX,clientY,captured)||!raycaster.ray.intersectPlane(ground,intersection))return null;
    return {x:intersection.x,z:intersection.z};
  }
  function releaseDrag(commit:boolean){
    const active=drag;if(!active)return;drag=null;
    try{if(canvas.hasPointerCapture(active.id))canvas.releasePointerCapture(active.id);}catch{/* Detached canvas. */}
    canvas.style.cursor=state.editable?'crosshair':'default';
    if(commit&&state.editable&&active.moved&&active.target){
      state.positions=state.positions.map((point,index)=>index===active.index?{...active.target!}:point);
      options.onPosition(active.index,{...active.target});
    }
    requestRender();
  }
  function down(event:PointerEvent){
    if(!event.isPrimary){releaseDrag(false);return;}
    if(!alive||failed||!state.editable||event.button!==0||drag||!ray(event.clientX,event.clientY))return;
    const hit=raycaster.intersectObjects(items.map(item=>item.pick),false)[0];
    const point=groundPoint(event.clientX,event.clientY);if(!point)return;
    let index=hit?Number(hit.object.userData.drillIndex):-1;
    if(index<0&&event.pointerType==='touch'){
      const rect=canvas.getBoundingClientRect();
      const targets=items.map(item=>{
        const centre=item.group.position.clone();centre.y=item.player?.9:item.kind==='goal'?.95:item.kind==='mannequin'?.9:.2;
        centre.project(camera);
        return {index:item.index,x:rect.left+(centre.x+1)*rect.width/2,y:rect.top+(1-centre.y)*rect.height/2,
          depth:Math.abs(centre.x)>1||Math.abs(centre.y)>1?2:centre.z};
      });
      index=nearestDrillTouchTarget({x:event.clientX,y:event.clientY},targets)??-1;
    }
    if(index>=0&&index<items.length){
      state.selected=index;options.onSelect(index);
      drag={id:event.pointerId,index,start:{...state.positions[index]},ground:point,x:event.clientX,y:event.clientY,moved:false,target:null};
      try{canvas.setPointerCapture(event.pointerId);}catch{/* Browser may already have canceled the pointer. */}
      canvas.style.cursor='grabbing';requestRender();
    }else{
      // Ground taps are committed on pointerup only. A scroll/cancel or a
      // second pointer must never move the selected object accidentally.
      drag={id:event.pointerId,index:-1,start:{x:50,y:50},ground:point,x:event.clientX,y:event.clientY,moved:false,target:null};
      try{canvas.setPointerCapture(event.pointerId);}catch{/* Pointer may already be released. */}
    }
  }
  function move(event:PointerEvent){
    if(!alive||failed||!drag||drag.id!==event.pointerId||!state.editable)return;
    if(Math.hypot(event.clientX-drag.x,event.clientY-drag.y)>5)drag.moved=true;
    if(!drag.moved||drag.index<0)return;
    const point=groundPoint(event.clientX,event.clientY,true);if(!point)return;
    drag.target=drillDragPosition(drag.start,drag.ground,point);requestRender();
  }
  function up(event:PointerEvent){
    if(!drag||drag.id!==event.pointerId)return;
    if(state.editable&&drag.index<0&&!drag.moved){
      const world=groundPoint(event.clientX,event.clientY),point=world?drillWorldToPoint(world):null;
      if(point&&state.selected>=0&&state.selected<items.length){
        state.positions=state.positions.map((old,index)=>index===state.selected?point:old);
        options.onPosition(state.selected,point);
      }
    }
    releaseDrag(true);
  }
  function cancel(event:PointerEvent){if(drag?.id===event.pointerId)releaseDrag(false);}
  function contextLost(event:Event){event.preventDefault();fail();}
  function visibility(){visible=document.visibilityState!=='hidden';if(!visible){stopFrame();releaseDrag(false);}else{lastTime=0;requestRender();}}
  function dispose(){
    if(!alive)return;alive=false;stopFrame();releaseDrag(false);resizeObserver?.disconnect();visibilityObserver?.disconnect();
    canvas.removeEventListener('pointerdown',down);canvas.removeEventListener('pointermove',move);canvas.removeEventListener('pointerup',up);
    canvas.removeEventListener('pointercancel',cancel);canvas.removeEventListener('lostpointercapture',cancel);canvas.removeEventListener('webglcontextlost',contextLost);
    document.removeEventListener('visibilitychange',visibility);canvas.style.touchAction=oldTouchAction;canvas.style.cursor=oldCursor;
    scene.traverse(object=>{
      if(object instanceof THREE.InstancedMesh)object.dispose();
      if(object instanceof THREE.DirectionalLight)object.shadow.dispose();
    });
    const context=renderer.getContext();
    r.dispose();pool.clear();items=[];scene.clear();renderer.renderLists.dispose();renderer.dispose();
    // Context loss already releases native GPU storage. The optional extension
    // is unavailable on some devices and after an intentional loss.
    if(!context.isContextLost())context.getExtension('WEBGL_lose_context')?.loseContext();
  }
  try{
    protectRoofView=createFootballEnvironment(scene,r,DRILL_PITCH);makePlayer=createFootballPlayers(r);syncObjects();
    canvas.style.touchAction='none';canvas.style.cursor=state.editable?'crosshair':'default';
    canvas.addEventListener('pointerdown',down);canvas.addEventListener('pointermove',move);canvas.addEventListener('pointerup',up);
    canvas.addEventListener('pointercancel',cancel);canvas.addEventListener('lostpointercapture',cancel);canvas.addEventListener('webglcontextlost',contextLost);
    document.addEventListener('visibilitychange',visibility);
    resizeObserver=new ResizeObserver(resize);resizeObserver.observe(canvas);
    visibilityObserver=new IntersectionObserver(entries=>{
      inView=entries[entries.length-1]?.isIntersecting??true;
      if(inView){lastTime=0;requestRender();}else{stopFrame();releaseDrag(false);}
    });visibilityObserver.observe(canvas);
    resize();
    return {resize,dispose,cancelDrag:()=>releaseDrag(false),setQuality(next){
      if(!alive||failed||graphicsQuality===next)return;
      graphicsQuality=next;resize();
    },update(next){
      if(!alive||failed)return;if(!validState(next)){fail();return;}
      const changedObjects=next.objects.length!==state.objects.length||next.objects.some((kind,index)=>kind!==state.objects[index]);
      const changedFrame=next.frameIndex!==state.frameIndex||next.playing!==state.playing||next.editable!==state.editable||next.camera!==state.camera||next.focused!==state.focused||next.zoom!==state.zoom;
      if(drag&&(changedObjects||changedFrame))releaseDrag(false);
      const changed=changedObjects||changedFrame||next.selected!==state.selected||next.reducedMotion!==state.reducedMotion||
        next.positions.some((point,index)=>point.x!==state.positions[index]?.x||point.y!==state.positions[index]?.y)||
        JSON.stringify(next.nextPositions)!==JSON.stringify(state.nextPositions);
      state=copyState(next);if(changedObjects)syncObjects();
      canvas.style.cursor=drag?'grabbing':state.editable?'crosshair':'default';
      if(changed)requestRender();
    }};
  }catch(error){dispose();throw error;}
}
