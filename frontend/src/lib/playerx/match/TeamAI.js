import {Vector3} from 'three';
import {nextFootballMotion} from '../../football/motion.ts';

/** @import {Field,Format,Player,Side,Match,Role} from './types.ts' */
export const clamp=(n=0,min=-1,max=1)=>Math.max(min,Math.min(max,n));
/** Half extents to the painted lines, goal half-width and crossbar height (m).
 * @param {Format} size @returns {Field} */
export function fieldFor(size){
  if(size===5)return {size,x:20,z:12,goal:1.6,bar:2};
  if(size===7)return {size,x:30,z:20,goal:2.5,bar:2.05};
  if(size===11)return {size,x:52.5,z:34,goal:3.66,bar:2.44};
  throw new RangeError('Expected 5, 7 or 11 per side');
}

/** Shirt, role, depth and lane in own-half coordinates.
 * @type {Record<Format,[number,Role,number,number][]>} */
const lineups={
  5:[[1,'keeper',-.93,0],[4,'defender',-.57,0],[7,'midfielder',-.3,-.56],
    [11,'midfielder',-.3,.56],[9,'striker',-.12,0]],
  7:[[1,'keeper',-.95,0],[4,'defender',-.63,-.32],[5,'defender',-.63,.32],
    [7,'midfielder',-.31,-.68],[8,'midfielder',-.38,0],[11,'midfielder',-.31,.68],[9,'striker',-.1,0]],
  11:[[1,'keeper',-.96,0],[2,'defender',-.56,-.74],[4,'defender',-.67,-.23],
    [5,'defender',-.67,.23],[3,'defender',-.56,.74],[6,'midfielder',-.44,0],
    [8,'midfielder',-.32,-.4],[10,'midfielder',-.32,.4],[7,'striker',-.18,-.69],
    [11,'striker',-.18,.69],[9,'striker',-.11,0]]
};

/** @param {Field} field @param {Side} side @returns {Player[]} */
export function squad(field,side){
  return lineups[field.size].map(([number,role,x,z])=>{
    const home=new Vector3(x*field.x*side,0,z*field.z*side);
    return {side,number,role,home,pos:home.clone(),vel:new Vector3(),heading:side*Math.PI/2,
      motion:{phase:number*.71,stride:0,pace:0,lean:0,turn:0},kickAt:-10,receiveAt:-10,
      tackleAt:-10,diveAt:-10,diveSide:0,diveHeight:0,kick:'pass'};
  });
}

/** @param {Player} p @param {Vector3} target */
export const gap=(p,target)=>Math.hypot(p.pos.x-target.x,p.pos.z-target.z);

/** @param {Match} m @param {Side} team @param {Player|null} [except] */
export function closest(m,team,except=null){
  let best=Infinity,chosen=null;
  for(const p of m.players){
    if(p===except||p.side!==team||p.role==='keeper')continue;
    const d=gap(p,m.ball.pos);
    if(d<best){best=d;chosen=p;}
  }
  return chosen;
}

/** Rank pass corridors by current pressure, distance, direction and forward gain.
 * @param {Match} m @param {Player} p */
export function outlet(m,p,dx=0,dz=0){
  let best=-Infinity,chosen=null;
  const aim=Math.hypot(dx,dz);
  for(const mate of m.players){
    if(mate===p||mate.side!==p.side||mate.role==='keeper')continue;
    const x=mate.pos.x-p.pos.x,z=mate.pos.z-p.pos.z,d=Math.hypot(x,z);
    if(d<.8)continue;
    let lane=4;
    for(const opp of m.players){
      if(opp.side===p.side)continue;
      const u=opp.pos.x-p.pos.x,v=opp.pos.z-p.pos.z;
      const t=clamp((u*x+v*z)/(d*d),.12,1);
      lane=Math.min(lane,Math.hypot(u-x*t,v-z*t));
    }
    const alignment=aim>.1?((dx*x+dz*z)/(d*aim))*22:0;
    const value=alignment+lane*1.55+p.side*x*.39-d*.24-.36*Math.max(0,d-22)
      +(mate.role==='striker'?.7:0)-(lane<.85?7:0);
    if(value>best){chosen=mate;best=value;}
  }
  return chosen;
}

/** @param {Match} m @param {Player} p @param {Vector3} dest */
function keeperTarget(m,p,dest){
  const b=m.ball.pos,f=m.field,s=p.side,d=Math.max(.1,f.x+b.x*s);
  const advance=clamp(d*.16,.7,Math.min(3.9,f.x*.09));
  // Bisect the two post angles as the attacker moves wide.
  const bisector=(Math.atan2(b.z-f.goal,d)+Math.atan2(b.z+f.goal,d))*.5;
  let z=clamp(Math.tan(bisector)*advance,-f.goal*.76,f.goal*.76);
  const v=m.ball.vel,flight=(d-advance)/(-s*v.x);
  if(!m.carrier&&m.last.side!==s&&m.time-m.freeAt>.16&&v.x*s<-3&&flight>0&&flight<.68){
    const predicted=b.z+v.z*flight;
    if(Math.abs(predicted)<f.goal+1.1){
      z=clamp(predicted,-f.goal,f.goal);
      if(flight<.38&&m.time-p.diveAt>1.3){
        p.diveAt=m.time;
        p.diveSide=clamp((predicted-p.pos.z)/1.3);
        p.diveHeight=clamp(b.y+v.y*flight-4.905*flight*flight,.16,2.4);
      }
    }
  }
  return dest.set(-s*(f.x-advance),0,z);
}

/** @param {Match} m @param {Player} p @param {Player|null} press @param {Vector3} dest */
export function formation(m,p,press,dest){
  const f=m.field,b=m.ball.pos,s=p.side,attack=(m.carrier??m.last).side===s;
  if(p.role==='keeper')return keeperTarget(m,p,dest);
  if(m.carrier===p){
    const width=clamp(p.pos.z*.43,-f.goal,f.goal);
    return dest.set(s*(f.x-.7),0,width);
  }
  if(m.receiver===p||(!m.carrier&&p===press)||(!attack&&p===press)){
    const lead=clamp(gap(p,b)/10,0,.32);
    return dest.set(clamp(b.x+m.ball.vel.x*lead,-f.x+.35,f.x-.35),0,
      clamp(b.z+m.ball.vel.z*lead,-f.z+.35,f.z-.35));
  }
  const lane=p.home.z/f.z;
  let x=b.x*s*.58,z=p.home.z*.8+b.z*.27;
  if(p.role==='defender'){
    x+=(attack?-.30:-.52)*f.x;
    // The defender with the closest starting lane picks up each runner.
    let nearest=Number.POSITIVE_INFINITY;
    for(const runner of m.players){
      if(runner.side===s||runner.role!=='striker'||runner===m.carrier)continue;
      const distance=Math.abs(p.home.z-runner.pos.z);
      if(distance>=nearest||runner.pos.x*s>x+f.x*.38)continue;
      if(m.players.some(q=>q.side===s&&q.role==='defender'&&Math.abs(q.home.z-runner.pos.z)<distance))continue;
      nearest=distance;
      if(!attack){z=.75*runner.pos.z+.25*z;x=Math.min(x,runner.pos.x*s-1.6);}
    }
  }else if(p.role==='midfielder'){
    x+=(attack?.14:-.17)*f.x+(p.number===6?-.18:0)*f.x;
    if(attack&&Math.abs(p.home.z-b.z)<f.z*.29)x-=f.x*.18;
  }else{
    x+=(attack?.56:.19)*f.x;
    if(attack&&s*b.x>f.x*.2)z*=.6;
  }
  return dest.set(s*clamp(x,-f.x*.89,f.x-.95-Math.abs(lane)),0,clamp(z,-f.z+.8,f.z-.8));
}

/** Accelerate and brake before changing direction. The same distance clock
 * drives both rendered footwork and live dribble impulses.
 * @param {Match} m @param {Player} p */
export function steer(m,p,vx=0,vz=0,dt=.01){
  const brake=p.vel.x*vx+p.vel.z*vz<p.vel.lengthSq();
  const dx=vx-p.vel.x,dz=vz-p.vel.z,step=Math.min(1,dt*(brake?10.6:6.8)/(Math.hypot(dx,dz)||1));
  p.vel.x+=dx*step;p.vel.z+=dz*step;
  const f=m.field,x=p.pos.x,z=p.pos.z;
  p.pos.addScaledVector(p.vel,dt);
  p.pos.x=clamp(p.pos.x,.24-f.x,f.x-.24);
  p.pos.z=clamp(p.pos.z,.24-f.z,f.z-.24);
  const speed=p.vel.length(),ball=m.ball.pos;
  const faceBall=p.role==='keeper'||(p!==m.carrier&&speed<3.6&&gap(p,ball)<9);
  const target=faceBall?Math.atan2(ball.x-p.pos.x,ball.z-p.pos.z):
    speed>.18?Math.atan2(p.vel.x,p.vel.z):p.heading;
  const err=target-p.heading;
  const turn=clamp(Math.atan2(Math.sin(err),Math.cos(err)),-8*dt,8*dt);
  p.heading+=turn;
  p.motion=nextFootballMotion(p.motion,Math.hypot(p.pos.x-x,p.pos.z-z),dt,turn,true);
}

/** @param {Match} m @param {Player} p @param {Player|null} press @param {Vector3} dest */
export function moveAI(m,p,press,dest,dt=.01){
  formation(m,p,press,dest);
  const dx=dest.x-p.pos.x,dz=dest.z-p.pos.z;
  const cap=p.role==='keeper'?3.4:p===press||p===m.receiver?6.6:p===m.carrier?5.15:5.7;
  const k=Math.min(3.4,cap/(Math.hypot(dx,dz)||1));
  let vx=dx*k,vz=dz*k;
  // Spread before contact, including at the edges of the penalty area.
  for(const other of m.players){
    if(other===p||other===m.carrier||p===press&&other.side!==p.side)continue;
    const x=p.pos.x-other.pos.x,z=p.pos.z-other.pos.z,d2=x*x+z*z;
    const range=p.side===other.side?2.45:.95;
    if(d2>=range*range||d2<.00001)continue;
    const force=(range/Math.sqrt(d2)-1)*2.1;
    vx+=x*force;vz+=z*force;
  }
  const dive=m.time-p.diveAt;
  if(dive<.95){vx=0;vz=dive<.39?5.8*p.diveSide:0;}
  const scale=Math.min(1,(dive<.39?6:cap)/(Math.hypot(vx,vz)||1));
  steer(m,p,vx*scale,vz*scale,dt);
}
