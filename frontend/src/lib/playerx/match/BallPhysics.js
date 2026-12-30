import {Vector3} from 'three';
import {BALL_RADIUS as R} from '../../football/ball-size.ts';
import {GOAL_FRAME_RADIUS,matchFrameAxis} from '../../football/pitch-goal.ts';

/** @import {Field,Player} from './types.ts' */
export const STEP=1/100;
const GRAVITY=9.81, DRAG=.0105, MAGNUS=.005, ROLL=1.55, RESTITUTION=.56;
const frameRadius=R+GOAL_FRAME_RADIUS;

/** Metres, seconds and radians. Integrate independently of the display frame rate. */
export class BallPhysics {
  pos=new Vector3(0,R,0);
  vel=new Vector3();
  spin=new Vector3();
  force=new Vector3();
  normal=new Vector3();

  reset(x=0,z=0){
    this.pos.set(x,R,z);
    this.vel.set(0,0,0);
    this.spin.set(0,0,0);
  }

  kick(x=1,z=0,speed=14,lift=0,curl=0){
    const scale=speed/(Math.hypot(x,z)||1);
    this.vel.set(x*scale,lift,z*scale);
    // Axis along the boot face imparts backspin. Positive Y bends +X towards -Z.
    this.spin.set(-z*scale*.9,curl,x*scale*.9);
  }

  /** Solve just the launch velocity. The real flight remains interruptible.
   * Estimate time of flight with horizontal drag, then compensate for the
   * signed lateral bend and backspin so a cross drops to boot height. */
  loft(x=1,z=0,speed=14,curl=0){
    const range=Math.hypot(x,z);
    const flight=Math.expm1(DRAG*range)/(DRAG*speed);
    const correction=.47*MAGNUS*curl*flight;
    const c=Math.cos(correction),s=Math.sin(correction);
    const lift=.5*flight*(GRAVITY-.68*MAGNUS*speed*speed)*(1+DRAG*range/6);
    this.kick(x*c-z*s,z*c+x*s,speed,Math.max(1.45,Math.min(10,lift+.10)),curl);
  }

  /** A touch is an impulse, never a constraint. A hard cut can lose the ball.
   * @param {Player} p */
  touch(p){
    const speed=p.vel.length(),sin=Math.sin(p.heading),cos=Math.cos(p.heading);
    const foot=Math.sin(p.motion.phase+Math.PI/2)>0?-1:1;
    const dx=p.pos.x-this.pos.x+sin*.46+cos*foot*.095;
    const dz=p.pos.z-this.pos.z+cos*.46-sin*foot*.095;
    const impulse=Math.min(5,1.9+speed*.55);
    this.vel.set(p.vel.x+dx*impulse,p.vel.y,p.vel.z+dz*impulse);
    if(speed>.4)this.vel.addScaledVector(p.vel,(.24+.12*speed)/speed);
    else this.vel.multiplyScalar(.5);
    this.spin.y*=.35;
  }

  /** @param {Field} field */
  step(field,dt=STEP){
    // A hard shot can move 29 cm per tick. Resolve approaches to the goal
    // frame in increments smaller than the post radius, on the incident side.
    const travel=this.vel.length()*dt;
    const steps=Math.abs(this.pos.x)+travel+frameRadius>=field.x?Math.max(1,Math.ceil(travel/.03)):1;
    for(let i=0;i<steps;i++){
      const crossing=this.integrate(field,dt/steps);
      if(crossing)return crossing;
    }
    return null;
  }

  /** @param {Field} field @param {number} dt */
  integrate(field,dt){
    const {pos:p,vel:v,spin:w}=this;
    const x=p.x,y=p.y,z=p.z;
    if(p.y>R+.00001||v.y>0){
      this.force.crossVectors(w,v).multiplyScalar(MAGNUS).addScaledVector(v,-DRAG*v.length());
      this.force.y-=GRAVITY;
      v.addScaledVector(this.force,dt);
      w.multiplyScalar(Math.exp(-.32*dt));
    }else{
      const speed=Math.hypot(v.x,v.z);
      if(speed>0)v.multiplyScalar(Math.max(0,1-(ROLL+.006*speed*speed)*dt/speed));
      v.y=0;
      w.set(v.z/R,w.y*Math.exp(-4*dt),-v.x/R);
    }
    p.addScaledVector(v,dt);
    if(p.y<=R){
      p.y=R;
      if(v.y<0){
        v.y=v.y<-.78?-v.y*RESTITUTION:0;
        v.x*=.86;v.z*=.86;w.multiplyScalar(.72);
      }
    }

    // Closest point on either upright or the crossbar. Substeps keep travel
    // below a post diameter, including a hard shot at the edge of the frame.
    const bar=matchFrameAxis(field.bar);
    if(Math.abs(Math.abs(p.x)-field.x)<frameRadius&&p.y<bar+frameRadius){
      const line=Math.sign(p.x)*field.x,post=(p.z<0?-1:1)*matchFrameAxis(field.goal);
      const n=this.normal;
      if(Math.abs(p.z-post)<Math.abs(p.y-bar)||Math.abs(p.z)>Math.abs(post))
        n.set(p.x-line,Math.max(p.y-bar,0),p.z-post);
      else n.set(p.x-line,p.y-bar,0);
      const distance=n.length();
      if(distance<frameRadius&&distance>0){
        n.multiplyScalar(1/distance);
        p.addScaledVector(n,frameRadius-distance);
        if(v.dot(n)<0)v.reflect(n).multiplyScalar(.69);
      }
    }

    // The entire ball must cross a boundary. Resolve a corner by first crossing.
    const tx=Math.abs(p.x)>field.x+R?(Math.sign(p.x)*(field.x+R)-x)/(p.x-x):Infinity;
    const tz=Math.abs(p.z)>field.z+R?(Math.sign(p.z)*(field.z+R)-z)/(p.z-z):Infinity;
    if(tx===Infinity&&tz===Infinity)return null;
    if(tz<tx)return {kind:'side',x:x+(p.x-x)*tz,z:Math.sign(p.z)*field.z};
    const height=y+(p.y-y)*tx,lateral=z+(p.z-z)*tx;
    const scored=height+R<field.bar&&Math.abs(lateral)+R<field.goal;
    return {kind:scored?'goal':'end',x:Math.sign(p.x)*field.x,z:lateral};
  }
}
