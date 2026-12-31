/**
 * Read-only football presentation: original assets and articulated animation.
 * It reads canonical Rule V1 frames and reports picks/camera orientation only.
 * No interpolation, pose, selection or camera value enters a submitted attempt.
 */
import * as THREE from 'three';
import type {PassingFrame,PassingScenario} from './football-iq-engine.ts';
import type {FootballCamera,FootballScene,FootballSceneOptions,FootballSceneFailure,FootballViewBasis} from './football-iq-scene-types.ts';
import {BROADCAST_SAFE_NDC,solveBroadcastFraming} from './football-iq-broadcast-framing.ts';
import {lookDelta,turnYaw} from './football-iq-practice-view.ts';
import {footballCameraPose,practiceCameraPose,normalisedPitchPointer,scenarioToWorld,worldToScenario} from './football-iq-input.ts';
import {createFootballResources,createFootballEnvironment,FOOTBALL_COLOURS} from './football-iq-environment.ts';
import {createFootballBall} from '../football/equipment.ts';
import {configureFootballRenderer,footballPixelRatio} from '../football/renderer.ts';
import type {FootballGraphicsQuality} from '../football/graphics-quality.ts';
import {createFootballAthletes,type FootballAthlete} from './football-iq-athlete.ts';
import {poseFootballPlayerMotion,selectFootballPlayerDetail} from '../football/players.ts';
import {createBallTrack,createMatchRun,createPassBlend,guardTouchline,touchlineFocus,turnFootballer} from './football-iq-tracking.ts';
import {createFootballPressure} from './football-iq-pressure.ts';
import {trainingHit} from './football-iq-picking.ts';
import {poseRecordedPlayers,practiceCloseView} from './football-iq-film-pose.ts';
import type {FilmFrame} from './football-iq-film.ts';
import {focusFootballPlayer} from '../football/player-pose.ts';
import {createGroundContact} from '../football/ground-contact.ts';
import {addFootballConcourse} from './football-iq-concourse.ts';
import {footballSegmentProgress,FOOTBALL_SEGMENT_MS,FOOTBALL_KICK_MS,FOOTBALL_RECEIVE_MS} from './football-iq-motion.ts';

const FLIGHT_CAMERA_CAP_METERS=32;
// The equipment sphere is .116 m; use a slightly conservative occupied box.
const BALL_FRAME_HALF_METERS=.12;
// A normal catch is neither another adaptive shot nor a hard camera cut.
const CATCH_POSITION_METERS_PER_SECOND=16;
const CATCH_LOOK_METERS_PER_SECOND=8;

export function createFootballScene(canvas:HTMLCanvasElement,scenario:PassingScenario,options:FootballSceneOptions,
  practiceVenue?:typeof import('../playerx/stadium.ts').playerXVenue):FootballScene{
  let renderer:THREE.WebGLRenderer;
  try{renderer=new THREE.WebGLRenderer({canvas,antialias:true,alpha:false,powerPreference:options.quality==='high'?'high-performance':'low-power'});}
  catch{options.onFailure('webgl-unavailable');throw new Error('Football IQ 3D is unavailable.');}
  const resources=createFootballResources(renderer,()=>runLoop()),r=resources;
  const scene=new THREE.Scene(),camera=new THREE.PerspectiveCamera(49,1,.065,800);
  const raycaster=new THREE.Raycaster(),ground=new THREE.Plane(new THREE.Vector3(0,1,0),0);
  const point=new THREE.Vector3(),desiredCamera=new THREE.Vector3(),desiredLook=new THREE.Vector3(),cameraLook=new THREE.Vector3();
  // Keep the legacy track warm so a catch, mode switch or unsafe adaptive
  // shot can return to it without interpolating from an unrelated flight pose.
  const legacyPosition=new THREE.Vector3(),renderLook=new THREE.Vector3();
  const flightPosition=new THREE.Vector3(),flightLook=new THREE.Vector3(),flightPoint=new THREE.Vector3();
  const flightDesiredPosition=new THREE.Vector3(),flightDesiredLook=new THREE.Vector3();
  const flightCamera=new THREE.PerspectiveCamera(camera.fov,camera.aspect,camera.near,camera.far);
  let flightFramed=false,returningFromFlight=false;
  const venueLifetime=new AbortController();
  let protectRoofView:(position:THREE.Vector3,delta:number)=>void;
  const models=new Map<number,FootballAthlete>();
  const paths=new Map<number,ReturnType<typeof createMatchRun>>();
  const {pressure,pressurePending,resetPressure}=createFootballPressure(models);
  const passes=new Map<number,ReturnType<typeof createPassBlend>>();
  let groundContact:ReturnType<typeof createGroundContact>;
  const fieldWidth=scenario.width/100,fieldDepth=scenario.height/100;
  let alive=true,failed=false,paused=false,interactive=true,mode:FootballCamera='broadcast';
  let graphicsQuality:FootballGraphicsQuality=options.quality??'auto';
  let practiceZoom=1,yaw=0,pitch=0,previousTime=0,transitionAt=0,lastTick=-1,activeCarrier=scenario.initial_carrier;
  let film:FilmFrame|null=null;
  let currentFrame:PassingFrame|null=null,ballCarrier:number|null=scenario.initial_carrier;
  let selectedTarget:number|null=null,viewBasis:FootballViewBasis|null=null;
  let visible=document.visibilityState!=='hidden',cameraSettled=false,loopRunning=false;
  let drag:{id:number;x:number;y:number;lastX:number;lastY:number;moved:boolean}|null=null;
  let observer:ResizeObserver|undefined;
  let ball:THREE.Group,ballTrack:ReturnType<typeof createBallTrack>;
  let possession:THREE.Mesh,receiver:THREE.Mesh,targetMarker:THREE.Group,targetVisibleUntil=0;
  const previousTouchAction=canvas.style.touchAction,previousCursor=canvas.style.cursor;

  function markers(){
    function ring(colour:string,inner:number,outer:number){
      const value=r.mesh(r.geometry(new THREE.RingGeometry(inner,outer,48)),r.material(new THREE.MeshBasicMaterial({color:colour,transparent:true,opacity:.85,side:THREE.DoubleSide,depthWrite:false,toneMapped:false})),scene);
      value.rotation.x=-Math.PI/2;value.position.y=.033;return value;
    }
    possession=ring(FOOTBALL_COLOURS.gold,.34,.375);receiver=ring('#72d9ef',.44,.48);receiver.visible=false;
    targetMarker=new THREE.Group();scene.add(targetMarker);targetMarker.visible=false;
    const surface=r.material(new THREE.MeshBasicMaterial({color:'#d9eff5',transparent:true,opacity:.8,depthWrite:false,toneMapped:false}));
    for(const angle of [0,Math.PI/2]){
      const part=r.mesh(r.geometry(new THREE.PlaneGeometry(.42,.045)),surface,targetMarker);
      part.rotation.set(-Math.PI/2,0,angle);part.position.y=.035;
    }
  }
  function cameraTarget(){
    const actor=models.get(activeCarrier);if(!actor)return;
    const focus={x:actor.group.position.x*100+scenario.width/2,y:actor.group.position.z*100+scenario.height/2};
    if(film&&(mode==='goal'||mode==='broadcast'||mode==='follow')&&ballCarrier===null){
      focus.x=ball.position.x*100+scenario.width/2;focus.y=ball.position.z*100+scenario.height/2;
    }
    const closePractice=mode==='touchline'&&film?.controlled!=null;
    if(mode==='touchline'&&!closePractice){
      // Keep the body steady through the dribble and track the actual ball
      // through flight. Replays can seek directly to a different owner.
      const owner=models.get(ballCarrier??-1);
      touchlineFocus(point,ball.position,owner?.group.position);
      focus.x=point.x*100+scenario.width/2;focus.y=point.z*100+scenario.height/2;
    }
    const pose=closePractice&&film?practiceCloseView(film,scenario,camera.aspect,yaw,pitch):
      film?.controlled!=null?practiceCameraPose(mode,scenario,focus,camera.aspect,yaw,pitch,practiceZoom):
      footballCameraPose(mode,scenario,focus,camera.aspect,yaw,pitch);
    desiredCamera.set(pose.position.x,pose.position.y,pose.position.z);desiredLook.set(pose.target.x,pose.target.y,pose.target.z);
    if(film&&mode==='touchline'&&!closePractice){
      // Lift with a cross. Keep the receiver's feet in view as it comes down.
      const rise=Math.max(0,ball.position.y-1.08);
      desiredLook.y+=rise;desiredCamera.y+=rise*.8;
    }
    if(camera.fov!==pose.fov){camera.fov=pose.fov;camera.updateProjectionMatrix();}
    if(!cameraSettled||options.reducedMotion||closePractice&&!interactive){legacyPosition.copy(desiredCamera);cameraLook.copy(desiredLook);cameraSettled=true;}
  }
  function fitFlightPose(position:THREE.Vector3,target:THREE.Vector3){
    const distance=Math.hypot(position.x-target.x,position.y-target.y,position.z-target.z);
    if(!(distance>0&&distance<=FLIGHT_CAMERA_CAP_METERS))return false;
    flightCamera.position.copy(position);flightCamera.lookAt(target);flightCamera.updateMatrixWorld();
    const half=BALL_FRAME_HALF_METERS;
    for(const x of [-half,half])for(const z of [-half,half]){
      for(const y of [Math.max(0,ball.position.y-half),ball.position.y+half]){
        flightPoint.set(ball.position.x+x,y,ball.position.z+z).project(flightCamera);
        if(![flightPoint.x,flightPoint.y,flightPoint.z].every(Number.isFinite)||
           Math.max(Math.abs(flightPoint.x),Math.abs(flightPoint.y))>BROADCAST_SAFE_NDC||
           flightPoint.z<=-1||flightPoint.z>=1)return false;
      }
    }
    return true;
  }
  function resetFlightFraming(){flightFramed=false;returningFromFlight=false;}
  function frameFlight(alpha:number){
    const prior=flightFramed||returningFromFlight;
    resetFlightFraming();
    if(film||mode!=='broadcast'||paused||!interactive||!currentFrame||currentFrame.finished||ballCarrier!==null||!ball)return;
    const candidate=solveBroadcastFraming({pitch:scenario,aspect:camera.aspect,distanceBudgetMeters:FLIGHT_CAMERA_CAP_METERS,
      flightBall:{position:{x:ball.position.x*100+scenario.width/2,y:ball.position.z*100+scenario.height/2},
        heightMeters:ball.position.y}});
    if(candidate.kind!=='framed'||candidate.pose.fov!==camera.fov)return;
    const {position,target}=candidate.pose;
    flightDesiredPosition.set(position.x,position.y,position.z);flightDesiredLook.set(target.x,target.y,target.z);
    flightCamera.projectionMatrix.copy(camera.projectionMatrix);
    if(!options.reducedMotion){
      flightPosition.copy(prior?camera.position:legacyPosition).lerp(flightDesiredPosition,alpha);
      flightLook.copy(prior?renderLook:cameraLook).lerp(flightDesiredLook,alpha);
      if(fitFlightPose(flightPosition,flightLook)){flightFramed=true;return;}
    }
    if(fitFlightPose(flightDesiredPosition,flightDesiredLook)){
      flightPosition.copy(flightDesiredPosition);flightLook.copy(flightDesiredLook);flightFramed=true;
    }
  }
  function selectFinalPose(alpha:number,delta:number){
    if(mode==='broadcast'&&!options.reducedMotion&&!paused&&interactive&&
       currentFrame&&!currentFrame.finished&&ballCarrier!==null&&(flightFramed||returningFromFlight)){
      flightFramed=false;
      const positionGap=camera.position.distanceTo(legacyPosition),lookGap=renderLook.distanceTo(cameraLook);
      const blend=Math.min(1,positionGap===0?1:CATCH_POSITION_METERS_PER_SECOND*delta/positionGap,
        lookGap===0?1:CATCH_LOOK_METERS_PER_SECOND*delta/lookGap);
      if(blend<1){
        camera.position.lerp(legacyPosition,blend);
        renderLook.lerp(cameraLook,blend);
        returningFromFlight=true;
        return;
      }
    }else{
      frameFlight(alpha);
      if(flightFramed){
        camera.position.copy(flightPosition);
        renderLook.copy(flightLook);
        return;
      }
    }
    resetFlightFraming();
    camera.position.copy(legacyPosition);
    renderLook.copy(cameraLook);
  }
  function emitViewBasis(){
    const dx=renderLook.x-camera.position.x,dz=renderLook.z-camera.position.z,length=Math.hypot(dx,dz);
    if(length<.0001)return;
    const forward={x:dx/length,y:dz/length},right={x:-forward.y,y:forward.x};
    if(viewBasis&&Math.abs(viewBasis.forward.x-forward.x)+Math.abs(viewBasis.forward.y-forward.y)<.0002)return;
    viewBasis={forward,right};options.onViewBasis?.({forward:{...forward},right:{...right}});
  }
  function poseFilm(sample:FilmFrame){
    const pos=scenarioToWorld(sample.frame.ball,scenario);
    ball.position.set(pos.x,sample.height,pos.z);
    ball.quaternion.copy(sample.spin);
    poseRecordedPlayers(sample,scenario,models,mode,selectedTarget,ball.position,interactive||sample.controlled===null);
  }
  function showFilm(sample:FilmFrame){
    if(!alive||failed||sample===film)return;
    const seek=!film||sample.at<film.at||sample.at-film.at>150;
    if(seek||mode==='player'&&activeCarrier!==sample.focus){
      cameraSettled=false;resetFlightFraming();targetVisibleUntil=0;
    }
    film=sample;currentFrame=sample.frame;ballCarrier=sample.frame.carrier;activeCarrier=sample.focus;
    runLoop();
  }
  function render(now=performance.now()){
    if(!alive||failed||!visible)return;
    try{
      const delta=Math.min(.05,Math.max(0,(now-previousTime)/1000));previousTime=now;
      const active=!options.reducedMotion&&!paused&&interactive&&!currentFrame?.finished;
      const amount=footballSegmentProgress(now-transitionAt,!active);
      const owner=models.get(ballCarrier??-1),target=models.get(selectedTarget??-1);
      if(film)poseFilm(film);
      else{
        let challenge=0,pressureSide=0;
        // Place everyone first. The carrier sees the same challenge regardless
        // of whether the pressing player came before or after them in the list.
        for(const model of models.values()){
          paths.get(model.actor.id)!.place(model.group.position,now-transitionAt,!active);
        }
        for(const model of models.values()){
          const {dx,dz}=paths.get(model.actor.id)!.displacement;
          const angle=model.angle,travelled=Math.hypot(dx,dz);
          model.moving=active&&travelled>.00001;model.speed=delta>0?travelled/delta:0;
          const stance=pressure(model,ball.position,ballCarrier,dx,dz,now,delta,active);
          if(model.actor.id===ballCarrier){
            challenge=stance.footwork.pressure;pressureSide=stance.pressureSide;
          }
          model.angle=active?turnFootballer(angle,stance.heading,delta):model.targetAngle;
          model.group.rotation.y=model.angle;
          const pass=passes.get(model.actor.id)!;
          stance.footwork.strikeFoot=pass.strikeFoot(now);
          poseFootballPlayerMotion(model,now,delta,active,travelled,model.angle-angle,active?stance.footwork:undefined);
          pass.apply(now,active);
          model.group.visible=!(mode==='player'&&model.actor.id===activeCarrier);
          model.label.visible=model.group.visible&&(model.actor.id===selectedTarget||(mode!=='touchline'&&model.actor.id===ballCarrier));
          model.pick.position.copy(model.group.position);model.pick.position.y=.91;model.pick.updateMatrixWorld();
        }
        if(ball)ballTrack.draw(owner,amount,active,challenge,pressureSide,now);
        for(const model of models.values())focusFootballPlayer(model,ball.position,delta,active);
      }
      groundContact(models.values(),ball);
      const controlled=film?.controlled?models.get(film.controlled):owner;
      (possession.material as THREE.MeshBasicMaterial).color.set(film?.controlled?'#4afa29':FOOTBALL_COLOURS.gold);
      possession.visible=!!controlled&&mode!=='player'&&(interactive||film?.controlled==null);
      if(controlled)possession.position.set(controlled.group.position.x,.033,controlled.group.position.z);
      receiver.visible=!!target&&interactive&&selectedTarget!==ballCarrier&&target.actor.attacker;
      if(target)receiver.position.set(target.group.position.x,.036,target.group.position.z);
      targetMarker.visible=now<targetVisibleUntil&&mode!=='player'&&interactive;
      cameraTarget();
      const alpha=1-Math.exp(-delta*(mode==='player'||mode==='touchline'?23:mode==='broadcast'?8:12));
      if(!options.reducedMotion){
        legacyPosition.lerp(desiredCamera,alpha);cameraLook.lerp(desiredLook,alpha);
        if(mode==='touchline'){
          // A fast pass can travel several metres inside a single tick.
          // Retain the orbit while limiting lag to half a metre.
          point.subVectors(desiredLook,cameraLook);
          const gap=point.length();
          if(gap>.5){
            point.multiplyScalar(1-.5/gap);
            cameraLook.add(point);legacyPosition.add(point);
          }
        }
      }
      selectFinalPose(alpha,delta);
      if(mode==='touchline'||film&&(mode==='broadcast'||mode==='goal'||mode==='follow'))guardTouchline(camera.position,renderLook,ball.position,camera.aspect,camera.fov);
      camera.lookAt(renderLook);camera.updateMatrixWorld();emitViewBasis();
      // Detail follows the camera that actually draws this frame, including
      // flight and catch recovery; animation and the dribble phase ran once.
      for(const model of models.values()){
        // In explicit HD keep the ball carrier and intended receiver detailed
        // in wide shots. Other players retain the normal two-level budget.
        const featured=graphicsQuality==='high'&&(model===owner||model===target);
        selectFootballPlayerDetail(model,camera.position.distanceTo(model.group.position),featured);
      }
      protectRoofView(camera.position,paused?0:delta);
      renderer.render(scene,camera);
      if(paused||!needsAnimation(now))stopLoop();
    }catch{fail('render-failed');}
  }
  function needsAnimation(now:number){
    if(targetVisibleUntil>now&&interactive)return true;
    if(options.reducedMotion)return false;
    if(returningFromFlight||legacyPosition.distanceToSquared(desiredCamera)>.00001||cameraLook.distanceToSquared(desiredLook)>.00001||
       flightFramed&&(flightPosition.distanceToSquared(flightDesiredPosition)>.00001||
        flightLook.distanceToSquared(flightDesiredLook)>.00001))return true;
    if(film||!interactive||currentFrame?.finished)return false;
    if(now-transitionAt<FOOTBALL_SEGMENT_MS)return true;
    for(const model of models.values()){
      if(model.stride>.001||Math.abs(model.lean)>.0001||Math.abs(model.turn)>.0001||
        now-model.kickAt<FOOTBALL_KICK_MS||now-model.receiveAt<FOOTBALL_RECEIVE_MS||
        pressurePending(model))return true;
    }
    return false;
  }
  function stopLoop(){loopRunning=false;renderer.setAnimationLoop(null);}
  function runLoop(){
    if(!alive||failed||!visible)return;
    if(paused){render(performance.now());return;}
    if(loopRunning)return;
    previousTime=performance.now();loopRunning=true;renderer.setAnimationLoop(render);
  }
  function updateFrame(frame:PassingFrame,reviewFocus?:number){
    if(!alive||failed||frame===currentFrame&&frame.tick===lastTick)return;
    film=null;
    const now=performance.now(),previousCarrier=ballCarrier,previousStart=transitionAt;
    const continuous=frame.tick===lastTick+1&&lastTick>=0&&reviewFocus===undefined&&
      interactive&&!options.reducedMotion&&!paused&&!frame.finished;
    const previousBall=currentFrame?.ball;
    if(!continuous)resetPressure();
    currentFrame=frame;lastTick=frame.tick;transitionAt=now;ballCarrier=frame.carrier;
    const receiving=continuous&&ballCarrier!==null&&previousCarrier!==ballCarrier?models.get(ballCarrier):undefined;
    if(receiving)receiving.receiveAt=now+FOOTBALL_SEGMENT_MS;
    // In a read-only replay seek, use the historical attacking carrier rather
    // than retaining a carrier from a frame viewed later in the attempt.
    if(reviewFocus!==undefined&&models.get(reviewFocus)?.actor.attacker){
      if(activeCarrier!==reviewFocus&&mode==='player')cameraSettled=false;
      activeCarrier=reviewFocus;
    }else if(frame.carrier!==null&&models.get(frame.carrier)?.actor.attacker){
      if(activeCarrier!==frame.carrier){
        if(mode==='player')cameraSettled=false;
      }
      activeCarrier=frame.carrier;
    }
    if(selectedTarget===ballCarrier)selectedTarget=null;
    for(const actor of frame.actors){
      const model=models.get(actor.id);if(!model)continue;
      const pos=scenarioToWorld(actor.position,scenario);
      model.origin.copy(model.destination);model.destination.set(pos.x,0,pos.z);
      const heading=paths.get(actor.id)!.step(model.destination,now-previousStart,continuous);
      const dx=model.destination.x-model.origin.x,dz=model.destination.z-model.origin.z;
      model.speed=Math.hypot(dx,dz)*10;model.moving=model.speed>.05;
      if(model.moving)model.targetAngle=heading;
      else if(model===receiving&&previousBall){
        const incoming=scenarioToWorld(previousBall,scenario);
        model.targetAngle=Math.atan2(incoming.x-pos.x,incoming.z-pos.z);
      }
      else if(model.actor.id!==frame.carrier){
        const ballPos=scenarioToWorld(frame.ball,scenario);model.targetAngle=Math.atan2(ballPos.x-pos.x,ballPos.z-pos.z);
      }
      if(!continuous){
        model.origin.copy(model.destination);model.group.position.copy(model.destination);
        model.angle=model.targetAngle;
        model.kickAt=model.receiveAt=-Infinity;
      }
    }
    const pos=scenarioToWorld(frame.ball,scenario);
    ballTrack.start(now,previousStart,pos.x,pos.z,previousCarrier===null,receiving,continuous);
    if(continuous&&previousCarrier!==null&&previousCarrier!==frame.carrier){
      const kicker=models.get(previousCarrier);
      if(kicker){
        passes.get(previousCarrier)!.begin(now,ball.position);
        kicker.kickAt=now;kicker.targetAngle=Math.atan2(pos.x-kicker.group.position.x,pos.z-kicker.group.position.z);
      }
    }
    if(!continuous)ballTrack.draw(models.get(ballCarrier??-1),1,false);
    runLoop();
  }
  function resize(){
    if(!alive||failed)return;
    const rect=canvas.getBoundingClientRect();if(rect.width<1||rect.height<1)return;
    renderer.setPixelRatio(footballPixelRatio(rect.width,rect.height,window.devicePixelRatio,graphicsQuality));
    renderer.setSize(Math.round(rect.width),Math.round(rect.height),false);camera.aspect=rect.width/rect.height;camera.updateProjectionMatrix();
    resetFlightFraming();cameraSettled=false;cameraTarget();runLoop();
  }
  function pick(clientX:number,clientY:number){
    if(!alive||failed||!interactive)return;
    const ndc=normalisedPitchPointer(clientX,clientY,canvas.getBoundingClientRect());if(!ndc)return;
    raycaster.setFromCamera(new THREE.Vector2(ndc.x,ndc.y),camera);
    const targets=[...models.values()].filter(model=>model.group.visible&&model.actor.id!==ballCarrier).map(model=>model.pick);
    const hit=raycaster.intersectObjects(targets,false)[0];
    if(hit){options.onPick({kind:'player',id:hit.object.userData.playerId as number});return;}
    if(!raycaster.ray.intersectPlane(ground,point)||Math.abs(point.x)>fieldWidth/2||Math.abs(point.z)>fieldDepth/2)return;
    const destination=worldToScenario(point,scenario);if(!destination)return;
    targetMarker.position.set(point.x,0,point.z);targetVisibleUntil=performance.now()+900;options.onPick({kind:'ground',point:destination});runLoop();
  }
  function releasePointer(){
    if(!drag)return;const id=drag.id;drag=null;
    try{if(canvas.hasPointerCapture(id))canvas.releasePointerCapture(id);}catch{/* Detached canvas. */}
  }
  function down(event:PointerEvent){
    if(!alive||failed||!event.isPrimary||event.button!==0||drag)return;
    drag={id:event.pointerId,x:event.clientX,y:event.clientY,lastX:event.clientX,lastY:event.clientY,moved:false};
    try{canvas.setPointerCapture(event.pointerId);}catch{/* Pointer may already be released. */}
  }
  function move(event:PointerEvent){
    if(!drag||drag.id!==event.pointerId||!alive||failed)return;
    if(Math.hypot(event.clientX-drag.x,event.clientY-drag.y)>8)drag.moved=true;
    if(drag.moved&&(mode==='follow'||mode==='player'||mode==='touchline')){
      const rect=canvas.getBoundingClientRect(),dx=event.clientX-drag.lastX;
      yaw=turnYaw(yaw,mode==='player'&&film?.controlled!=null
        ?lookDelta(dx,rect.width):-dx/Math.max(200,rect.width)*Math.PI*1.6);
      pitch=Math.max(-.45,Math.min(.5,pitch+(event.clientY-drag.lastY)/Math.max(200,rect.height)*Math.PI*.65));
      cameraSettled=false;cameraTarget();runLoop();
    }
    drag.lastX=event.clientX;drag.lastY=event.clientY;
  }
  function up(event:PointerEvent){
    if(!drag||drag.id!==event.pointerId)return;
    const moved=drag.moved||Math.hypot(event.clientX-drag.x,event.clientY-drag.y)>8;releasePointer();if(!moved)pick(event.clientX,event.clientY);
  }
  function cancel(){releasePointer();}
  function onVisibility(){
    visible=document.visibilityState!=='hidden';resetFlightFraming();releasePointer();if(!visible){stopLoop();return;}cameraSettled=false;runLoop();
  }
  function fail(reason:FootballSceneFailure){
    if(!alive||failed)return;failed=true;releasePointer();stopLoop();options.onFailure(reason);
  }
  function contextLost(event:Event){event.preventDefault();fail('context-lost');}
  function dispose(){
    if(!alive)return;alive=false;releasePointer();observer?.disconnect();document.removeEventListener('visibilitychange',onVisibility);
    canvas.removeEventListener('webglcontextlost',contextLost);canvas.removeEventListener('pointerdown',down);canvas.removeEventListener('pointermove',move);
    canvas.removeEventListener('pointerup',up);canvas.removeEventListener('pointercancel',cancel);canvas.removeEventListener('lostpointercapture',cancel);
    canvas.style.touchAction=previousTouchAction;canvas.style.cursor=previousCursor;stopLoop();
    // Cancel pending local image/crest callbacks before the deferred GPU teardown.
    venueLifetime.abort();r.stopPendingImages();
    // Losing a WebGL context is itself a synchronous browser/GPU operation.
    // Calling loseContext() inside Svelte's unmount blocks the native click
    // acknowledgement in Chromium. Detach/cancel synchronously, then release
    // the old context in a later browser task after the input event has ended.
    window.setTimeout(()=>{
      try{
        const context=renderer.getContext();
        if(!context.isContextLost())context.getExtension('WEBGL_lose_context')?.loseContext();
      }catch{/* The detached browser context will be reclaimed with its canvas. */}
    },250);
    const idleHost=globalThis as typeof globalThis & {requestIdleCallback?:(callback:()=>void,options?:{timeout:number})=>number};
    const idle=()=>new Promise<void>(resolve=>{
      try{
        if(typeof idleHost.requestIdleCallback==='function'){
          idleHost.requestIdleCallback(()=>resolve(),{timeout:1000});return;
        }
      }catch{/* Fall back to a normal task if idle scheduling is unavailable. */}
      window.setTimeout(resolve,16);
    });
    void (async()=>{
      // A timer handoff is intentional: immediate and zero-delay teardown both
      // delayed native click acknowledgement in Chromium.
      await new Promise<void>(resolve=>window.setTimeout(resolve,500));
      const pending:THREE.Object3D[]=[scene];
      while(pending.length){
        for(let count=0;count<24&&pending.length;count++){
          const object=pending.pop()!;
          for(const child of object.children)pending.push(child);
          try{
            if(object instanceof THREE.InstancedMesh)object.dispose();
            if(object instanceof THREE.DirectionalLight)object.shadow.dispose();
          }catch{/* Continue releasing the remaining scene objects. */}
        }
        if(pending.length)await idle();
      }
      try{await r.disposeDeferred();}catch{/* Resource manager clears its sets in finally. */}
    })().catch(()=>{}).finally(()=>{
      // Each finalizer is isolated: one renderer/scene error cannot strand the
      // remaining teardown stages or leave stale references on a remount.
      models.clear();paths.clear();passes.clear();
      try{scene.clear();}catch{/* Detached scene is no longer reachable by input. */}
      try{renderer.renderLists.dispose();}catch{/* Context has already been released. */}
      try{renderer.dispose();}catch{/* Browser owns final reclamation of the context. */}
    });
  }
  try{
    configureFootballRenderer(renderer);
    // Graded Football IQ keeps its own arena, lighting and network boundary.
    // The local PlayerX practice host alone supplies the match venue.
    if(practiceVenue)protectRoofView=practiceVenue(scene,r,scenario,runLoop,venueLifetime.signal);
    else{
      protectRoofView=createFootballEnvironment(scene,r,scenario,{upperDeck:true});
      addFootballConcourse(scene,r,fieldWidth,fieldDepth);
    }
    const makeAthlete=createFootballAthletes(r);
    for(const actor of scenario.actors){
      const model=makeAthlete(actor),pos=scenarioToWorld(actor.start,scenario);
      model.group.position.set(pos.x,0,pos.z);model.group.rotation.y=model.angle;model.origin.copy(model.group.position);model.destination.copy(model.group.position);
      scene.add(model.group);models.set(actor.id,model);paths.set(actor.id,createMatchRun());
      passes.set(actor.id,createPassBlend(model));
    }
    ball=createFootballBall(r,scene);ballTrack=createBallTrack(ball);groundContact=createGroundContact(scene,r,models.size);markers();
    const initial:PassingFrame={tick:0,carrier:scenario.initial_carrier,ball:{...scenario.actors.find(a=>a.id===scenario.initial_carrier)!.start},
      actors:scenario.actors.map(actor=>({id:actor.id,position:{...actor.start}})),finished:false};
    canvas.style.touchAction='none';canvas.style.cursor='crosshair';
    canvas.addEventListener('pointerdown',down);canvas.addEventListener('pointermove',move);canvas.addEventListener('pointerup',up);
    canvas.addEventListener('pointercancel',cancel);canvas.addEventListener('lostpointercapture',cancel);canvas.addEventListener('webglcontextlost',contextLost);
    document.addEventListener('visibilitychange',onVisibility);observer=new ResizeObserver(resize);observer.observe(canvas);
    updateFrame(initial);resize();
    return {updateFrame,showFilm,resize,dispose,
      practiceHit(x,y){
        return alive&&!failed&&film?.controlled!=null
          ?trainingHit(x,y,canvas.getBoundingClientRect(),camera,models.values(),scenario):null;
      },
      setQuality(next){
        if(!alive||failed||graphicsQuality===next)return;
        graphicsQuality=next;resize();
      },
      turnPractice(angle,absolute=false){
        if(!alive||failed||mode!=='player'||film?.controlled==null)return;
        yaw=turnYaw(absolute?0:yaw,angle);
        if(absolute)pitch=0;
        cameraSettled=false;cameraTarget();runLoop();
      },
      setPracticeZoom(value){
        if(!alive||failed||practiceZoom===value)return;
        practiceZoom=value;releasePointer();cameraSettled=false;cameraTarget();runLoop();
      },
      setCamera(next){
        if(!alive||failed||next===mode)return;
        mode=next;yaw=0;pitch=0;viewBasis=null;resetFlightFraming();releasePointer();cameraSettled=false;cameraTarget();runLoop();
      },
      setSelectedTarget(id){
        if(!alive||failed)return;
        const candidate=models.get(id??-1),next=interactive&&candidate?.actor.attacker&&id!==ballCarrier?id:null;
        if(next===selectedTarget)return;selectedTarget=next;runLoop();
      },
      setPaused(value){
        if(!alive||failed||paused===value)return;paused=value;resetFlightFraming();releasePointer();if(paused){stopLoop();render();}else runLoop();
      },
      setInteractive(value){
        if(!alive||failed||value===interactive)return;interactive=value;if(!value){resetFlightFraming();selectedTarget=null;targetVisibleUntil=0;releasePointer();}
        canvas.style.cursor=value?'crosshair':mode==='follow'||mode==='player'||mode==='touchline'?'grab':'default';runLoop();
      }
    };
  }catch{fail('render-failed');dispose();throw new Error('Football IQ 3D is unavailable.');}
}
