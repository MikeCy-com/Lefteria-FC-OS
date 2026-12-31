/** Presentation only. Rule V1 alone decides who presses, how far they move
 * and whether they intercept. All distances below are in rendered metres. */
import type {Actor} from './football-iq-engine.ts';
import type {FootballFootwork} from '../football/players.ts';
import {FOOTBALL_KICK_MS,FOOTBALL_RECEIVE_MS,FOOTBALL_SEGMENT_MS} from '../football/motion.ts';

type Point={x:number;z:number};
type FootballAthlete={actor:Actor;group:{position:Point};angle:number;targetAngle:number;kickAt:number;receiveAt:number};
type Stance={heading:number;footwork:FootballFootwork;pressureSide:number};
type Weights={pressure:number;ready:number;side:number};
type State=Weights&{heading:number;carrying:boolean;settling:boolean};
const clamp=(v:number)=>Math.max(-1,Math.min(1,v));
function ramp(lo:number,hi:number,v:number){
  const t=Math.max(0,Math.min(1,(v-lo)/(hi-lo)));
  return t*t*(3-2*t);
}
const turnGap=(a:number,b:number)=>Math.atan2(Math.sin(a-b),Math.cos(a-b));

/** Positive is an opponent on the carrier's right. Keep the arm on that side
 * and play the ball away from it. A head-on challenge has no lateral bias. */
function shielding(model:FootballAthlete,models:ReadonlyMap<number,FootballAthlete>):Weights{
  const origin=model.group.position;
  let gap=3,side=0,id=Infinity;
  const cos=Math.cos(model.angle),sin=Math.sin(model.angle);
  for(const other of models.values()){
    if(other.actor.attacker===model.actor.attacker)continue;
    const dx=other.group.position.x-origin.x,dz=other.group.position.z-origin.z;
    const distance=Math.hypot(dx,dz);
    if(distance>gap||distance===gap&&other.actor.id>=id)continue;
    gap=distance;id=other.actor.id;
    side=clamp((dx*cos-dz*sin)/(.33+.3*distance));
  }
  const pressure=1-ramp(.86,3,gap);
  return {pressure,ready:0,side:side*pressure};
}

/** Per scene, so a replay seek can discard all the previous closing angles. */
export function createFootballPressure(models:ReadonlyMap<number,FootballAthlete>){
  const state=new Map<FootballAthlete,State>();
  const resetPressure=()=>state.clear();
  function pressurePending(model:FootballAthlete){
    const prior=state.get(model);
    return !!prior?.settling||Math.abs(turnGap(prior?.heading??model.targetAngle,model.angle))>.001;
  }
  function pressure(model:FootballAthlete,ball:Point,carrier:number|null,dx:number,dz:number,
    now:number,delta:number,active:boolean):Stance{
    const carrying=model.actor.id===carrier;
    let heading=model.targetAngle;
    const kick=now-model.kickAt,receive=now-model.receiveAt;
    const contact=kick>=0&&kick<FOOTBALL_KICK_MS||receive>=-FOOTBALL_SEGMENT_MS&&receive<FOOTBALL_RECEIVE_MS;
    if(!active||contact){
      // When the boot releases, ease the shoulder and next touch out of this
      // neutral pose. Only pause/seek should forget the last pose completely.
      if(active)state.set(model,{pressure:0,ready:0,side:0,heading,carrying,settling:false});
      else state.delete(model);
      return {heading,pressureSide:0,footwork:{dx:active?dx:0,dz:active?dz:0,carrying,pressure:0,ready:0,pressureSide:0}};
    }

    const previous=state.get(model);
    let desired:Weights;
    if(carrying){
      desired=shielding(model,models);
    }else{
      const position=model.group.position,x=ball.x-position.x,z=ball.z-position.z;
      const distance=Math.hypot(x,z),step=Math.hypot(dx,dz);
      const speed=delta>0?step/delta:0;
      const moving=ramp(.12,1.3,speed);
      const close=1-ramp(1.35,4.7,distance),near=1-ramp(3,9,distance);
      const facing=Math.atan2(x,z);
      // Odd shirts advance the right foot, even shirts the left.
      const open=model.actor.id%2===0?1:-1;
      if(model.actor.attacker){
        // Show a supporting shoulder to the ball. No pass target, candidate
        // score or future frame is needed to prepare to receive.
        const ready=(.28+.64*near)*(1-moving);
        desired={pressure:0,ready,side:0};
        heading+=turnGap(facing,heading)*(1-moving)+open*.54*ready;
      }else{
        const toward=step>0&&distance>.2?(x*dx+z*dz)/(distance*step):0;
        const closing=moving*ramp(-.2,.9,toward);
        // Follow the run at pace. As space closes, turn toward the ball
        // and set one foot in front. A blocked player only loads the stance.
        const contest=.24*closing+close*(.76-.04*closing);
        const ready=(.24+.76*near)*(1-.55*closing*(1-close));
        desired={pressure:contest,ready,side:0};
        heading+=turnGap(facing,heading)*(1-moving*(1-.69*close))+
          open*(.19*ready+.35*close)*(1-.45*closing);
      }
      // At the boots there is no reliable bearing. Hold the previous target,
      // never add another shoulder offset to the rotating model itself.
      if(distance<=.2)heading=previous?.heading??model.targetAngle;
    }

    // Let the legs and shielding arm settle after an abrupt change of lane.
    // Facing is already integrated by the scene's bounded shortest turn.
    const prior=previous&&previous.carrying===carrying?previous:desired;
    const blend=1-Math.exp(-18*Math.max(0,Math.min(.05,delta)));
    const ease=(a:number,b:number)=>Math.abs(a-b)<.001?b:a+(b-a)*blend;
    const engagement=ease(prior.pressure,desired.pressure);
    const ready=ease(prior.ready,desired.ready),side=ease(prior.side,desired.side);
    const settling=engagement!==desired.pressure||ready!==desired.ready||side!==desired.side;
    state.set(model,{pressure:engagement,ready,side,heading,carrying,settling});
    return {heading,pressureSide:side,footwork:{dx,dz,carrying,pressure:engagement,ready,pressureSide:side}};
  }
  // A replay branch owns a different set of actor instances.
  function snapshot(){
    return Array.from(state,([model,weights])=>({id:model.actor.id,weights:{...weights}}));
  }
  function restore(saved:ReturnType<typeof snapshot>){
    state.clear();
    for(const {id,weights} of saved){
      const actor=models.get(id);
      if(actor)state.set(actor,{...weights});
    }
  }
  return {pressure,pressurePending,resetPressure,snapshot,restore};
}
