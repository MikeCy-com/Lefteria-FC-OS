import {Plane,Raycaster,Vector2,Vector3,type PerspectiveCamera} from 'three';
import type {FootballAthlete} from './football-iq-athlete.ts';
import type {PassingScenario} from './football-iq-engine.ts';
import type {PracticeHit} from './football-iq-gesture.ts';
import {footballGoal} from '../football/pitch-goal.ts';
import {normalisedPitchPointer,worldToScenario} from './football-iq-input.ts';

/** Use the actual view (including the orbit), and enlarge small projected
 * bodies in CSS pixels. Do not select the invisible first-person player. */
export function trainingHit(x:number,y:number,rect:DOMRect,camera:PerspectiveCamera,
  models:Iterable<FootballAthlete>,scenario:PassingScenario):PracticeHit|null{
  const uv=normalisedPitchPointer(x,y,rect);
  if(!uv)return null;
  const point=new Vector3(),ray=new Raycaster();
  ray.setFromCamera(new Vector2(uv.x,uv.y),camera);
  let nearest=Infinity,id:number|undefined;
  const pixelRadius=Math.max(15,Math.min(24,rect.width*.05));
  for(const player of models){
    if(!player.group.visible)continue;
    const pos=player.group.position;
    const foot=point.copy(pos).project(camera);
    if(foot.z>1||foot.z< -1)continue;
    const fx=foot.x,fy=foot.y;
    const head=point.set(pos.x,1.8,pos.z).project(camera);
    const dx=(uv.x-fx)*rect.width/2,dy=(uv.y-fy)*rect.height/2;
    const w=(head.x-fx)*rect.width/2,h=(head.y-fy)*rect.height/2;
    const u=Math.max(0,Math.min(1,(dx*w+dy*h)/(w*w+h*h||1)));
    const dist=Math.hypot(dx-u*w,dy-u*h);
    if(dist<Math.max(pixelRadius,Math.hypot(w,h)*.2)&&dist<nearest){nearest=dist;id=player.actor.id;}
  }
  if(id!==undefined)return {kind:'player',id};
  const goal=footballGoal(scenario.width/100,scenario.height/100);
  if(ray.ray.intersectPlane(new Plane(new Vector3(1,0,0),-goal.line),point)
    &&point.y>=-.48&&point.y<goal.height+.38&&Math.abs(point.z)<=goal.width/2+.24){
    return {kind:'goal',y:scenario.height/2+100*point.z};
  }
  if(!ray.ray.intersectPlane(new Plane(new Vector3(0,1,0),0),point))return null;
  if(point.x>=goal.line-.85&&point.x<=goal.line+1.6&&Math.abs(point.z)<=goal.width/2+.33)
    return {kind:'goal',y:scenario.height/2+100*point.z};
  if(Math.abs(point.x)>scenario.width/200||Math.abs(point.z)>scenario.height/200)return null;
  const destination=worldToScenario(point,scenario);
  return destination?{kind:'ground',point:destination}:null;
}
