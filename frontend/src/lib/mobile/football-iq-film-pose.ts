import type {FootballAthlete} from './football-iq-athlete.ts';
import type {PassingScenario} from './football-iq-engine.ts';
import type {FootballCamera} from './football-iq-scene-types.ts';
import {scenarioToWorld,type FootballCameraPose} from './football-iq-input.ts';
import {animateFootballRig,focusFootballPlayer} from '../football/player-pose.ts';
import {filmPlant,type FilmFrame} from './football-iq-film.ts';

/** Draw both renderers from the same immutable motion sample. */
export function poseRecordedPlayers(sample:FilmFrame,scenario:PassingScenario,models:Map<number,FootballAthlete>,
  mode:FootballCamera,selectedTarget:number|null,ball:{x:number;y:number;z:number},indicators=true){
  const {at,frame,poses}=sample;
  for(const [i,pose] of poses.entries()){
    const model=models.get(pose.id)!;
    const position=frame.actors[i].position,p=scenarioToWorld(position,scenario);
    model.group.position.set(p.x,0,p.z);
    model.group.rotation.y=model.angle=pose.angle;
    model.speed=pose.speed;model.moving=pose.speed>.01;
    model.phase=pose.phase;model.pace=pose.pace;model.stride=pose.stride;
    model.lean=pose.lean;model.turn=pose.turn;model.receiveAt=pose.receiveAt;model.kickAt=pose.kickAt;
    const work={...pose.work,strikeFoot:filmPlant(pose,position,at)};
    animateFootballRig(model,at,true,work);
    // Reset the gaze filter so a reverse seek cannot inherit the last view.
    focusFootballPlayer(model,ball,0,false);
    focusFootballPlayer(model,ball,0,true,pose.work.scan);
    model.group.visible=!(mode==='player'&&pose.id===sample.focus);
    model.label.visible=indicators&&model.group.visible&&(pose.id===selectedTarget||mode!=='touchline'&&pose.id===sample.focus);
    model.pick.position.copy(model.group.position);model.pick.position.y=.91;model.pick.updateMatrixWorld();
  }
}

const ramp=(t:number)=>{const a=Math.min(1,Math.max(0,t));return a*a*(3-2*a);};

/** Fit a foot-to-head shot and the path of the ball in one moving frame.
 * All inputs are sampled. A paused cut has the same composition after a seek.
 * Actor and ball positions are metres in the same scene as the orbit. */
export function practiceCloseView(sample:FilmFrame,scene:PassingScenario,aspect:number,yaw=0,tilt=0):FootballCameraPose{
  const {at,frame,poses,height}=sample;
  const ball=scenarioToWorld(frame.ball,scene);
  let ax=ball.x,az=ball.z,weight=0;
  let index=frame.actors.findIndex(actor=>actor.id===frame.carrier);
  if(index>=0)weight=1;
  else{
    // Stay beside the kicker through extension, then hand the track to the
    // flight. Close in on the receiver before the first touch, not after it.
    index=poses.findIndex(p=>at>=p.kickAt&&at-p.kickAt<270);
    if(index>=0)weight=1-ramp((at-poses[index].kickAt-128)/142);
    const arriving=poses.findIndex(p=>p.receiveAt>=at&&p.receiveAt-at<=100);
    if(arriving>=0){
      const inFrame=ramp((at-poses[arriving].receiveAt+100)/100);
      if(inFrame>weight){index=arriving;weight=inFrame;}
    }
  }
  if(index>=0){
    const runner=scenarioToWorld(frame.actors[index].position,scene);
    ax=runner.x;az=runner.z;
  }
  const span=Math.hypot(ax-ball.x,az-ball.z);
  const split=(.71-.24*ramp((span-.5)/1.46))*weight;
  const x=ball.x+(ax-ball.x)*split,z=ball.z+(az-ball.z)*split;
  const y=.895+Math.max(0,height-1.04)*(1-.67*weight);
  const c=Math.cos(.32-yaw),s=Math.sin(.32-yaw);
  const side=Math.abs((ax-ball.x)*c-(az-ball.z)*s);
  const along=Math.abs((ax-ball.x)*s+(az-ball.z)*c);
  const ratio=Math.max(.32,aspect);
  // Add distance only for projected separation. A portrait still sees the
  // whole stride with room for a raised elbow, plus the moving ball.
  const extent=Math.max(.65,.39+.55*side*weight);
  const distance=Math.max(3.59,extent/(.27*ratio))+.49*along*weight;
  const clearance=Math.min(scene.width/200-Math.abs(x),scene.height/200-Math.abs(z));
  const elevation=Math.max(.1,.165+tilt+.61*ramp((distance-clearance)/3));
  const reach=distance*Math.cos(elevation);
  return {fov:36,position:{x:x+s*reach,y:y+distance*Math.sin(elevation),z:z+c*reach},target:{x,y,z}};
}
