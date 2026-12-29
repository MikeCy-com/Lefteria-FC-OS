import type {PassingScenario,Point} from './football-iq-engine.ts';
import type {FootballCamera} from './football-iq-scene-types.ts';

type PitchBounds=Pick<PassingScenario,'width'|'height'|'contact_radius'>;
type MovementBounds=PitchBounds&Pick<PassingScenario,'move_speed'>;
export type CardinalStep={x:-1|0|1;y:-1|0|1};
const finitePoint=(point:Point)=>Number.isFinite(point.x)&&Number.isFinite(point.y);
function validBounds(s:PitchBounds){
  return Number.isFinite(s.width)&&Number.isFinite(s.height)&&Number.isFinite(s.contact_radius)&&
    s.contact_radius>0&&s.width>2*s.contact_radius&&s.height>2*s.contact_radius;
}

/** Untrusted pointer geometry is clamped before it can become a destination. */
export function clampPitchPoint(point:Point,scenario:PitchBounds):Point|null{
  if(!finitePoint(point)||!validBounds(scenario))return null;
  const radius=scenario.contact_radius;
  return {x:Math.round(Math.max(radius,Math.min(scenario.width-radius,point.x))),
    y:Math.round(Math.max(radius,Math.min(scenario.height-radius,point.y)))};
}

/**
 * One intended destination becomes the existing engine's cardinal commands.
 * Rendering does not call this function. The authorized controller owns the
 * 100ms cadence, collision/arrival cancellation and all attempt boundaries.
 */
export function nextCardinalStep(current:Point,target:Point,scenario:MovementBounds):CardinalStep|null{
  const goal=clampPitchPoint(target,scenario);
  if(!goal||!finitePoint(current)||!Number.isFinite(scenario.move_speed)||scenario.move_speed<=0)return null;
  const dx=goal.x-current.x,dy=goal.y-current.y,arrival=scenario.move_speed/2;
  // Half a step avoids endlessly walking either side of an off-grid tap.
  if(Math.abs(dx)<=arrival&&Math.abs(dy)<=arrival)return null;
  return Math.abs(dx)>=Math.abs(dy)?{x:dx>0?1:-1,y:0}:{x:0,y:dy>0?1:-1};
}

/** Scenario centimetres map to a centred metre-scale Three.js X/Z plane. */
export function scenarioToWorld(point:Point,scenario:Pick<PassingScenario,'width'|'height'>):{x:number;z:number}{
  return {x:(point.x-scenario.width/2)/100,z:(point.y-scenario.height/2)/100};
}
export function worldToScenario(point:{x:number;z:number},scenario:PitchBounds):Point|null{
  return clampPitchPoint({x:point.x*100+scenario.width/2,y:point.z*100+scenario.height/2},scenario);
}

/** Local, bounded NDC; page scroll/offset and CSS resize cannot mis-aim a tap. */
export function normalisedPitchPointer(clientX:number,clientY:number,rect:{left:number;top:number;width:number;height:number}):Point|null{
  if(![clientX,clientY,rect.left,rect.top,rect.width,rect.height].every(Number.isFinite)||rect.width<=0||rect.height<=0)return null;
  const x=(clientX-rect.left)/rect.width,y=(clientY-rect.top)/rect.height;
  return x<0||x>1||y<0||y>1?null:{x:x*2-1,y:1-y*2};
}

export type FootballCameraPose={fov:number;position:{x:number;y:number;z:number};target:{x:number;y:number;z:number}};
/** Camera fitting is shared by rendering and projection checks; it never edits a frame. */
export function footballCameraPose(mode:FootballCamera,scenario:Pick<PassingScenario,'width'|'height'>,
  focus:Point,aspect:number,yaw=0,pitch=0):FootballCameraPose{
  const centre=scenarioToWorld(focus,scenario);
  if(mode==='tactical'){
    const fov=50,ratio=Number.isFinite(aspect)&&aspect>0?aspect:1;
    const radius=Math.hypot(scenario.width,scenario.height)/200+1.2;
    const halfAngle=Math.atan(Math.tan(fov*Math.PI/360)*Math.min(ratio,1));
    const distance=radius/Math.sin(halfAngle)*1.04;
    return {fov,position:{x:0,y:distance*.86,z:distance*.51},target:{x:0,y:.25,z:0}};
  }
  if(mode==='goal'){
    // Above and just outside the attacking net. Rise for a narrow screen.
    const extra=Math.max(0,1/Math.max(.34,aspect)-1);
    const line=scenario.width/200;
    return {fov:51,position:{x:line+5.4+3.1*extra,y:5.25+extra*3,z:1.55},
      target:{x:Math.min(line-2,centre.x+.22*(line-centre.x)),y:.75,z:centre.z*.82}};
  }
  if(mode==='broadcast'){
    // Keep active play in a stable television-style frame. A portrait display
    // looks more along the field, leaving useful space ahead of the carrier;
    // a wide display moves toward the touchline. Neither placement uses orbit
    // input, so switching views cannot leave a hidden camera rotation behind.
    const fov=49,ratio=Number.isFinite(aspect)&&aspect>0?aspect:1;
    const radius=Math.min(11,Math.max(5.5,Math.min(scenario.width,scenario.height)/100*.47));
    const halfAngle=Math.atan(Math.tan(fov*Math.PI/360)*Math.min(ratio,1));
    const distance=radius/Math.sin(halfAngle);
    const along=Math.max(.22,Math.min(.62,.62-(ratio-.65)*.34));
    const across=Math.sqrt(1-along*along),horizontal=distance*Math.sqrt(1-.64*.64);
    const target={x:centre.x+Math.max(-radius*.75,Math.min(radius*.75,-centre.x*.8)),y:.4,
      z:centre.z+Math.max(-radius*.4,Math.min(radius*.4,-centre.z*.7))};
    return {fov,position:{x:target.x-along*horizontal,y:target.y+distance*.64,z:target.z+across*horizontal},target};
  }
  const angle=Number.isFinite(yaw)?yaw:0,tilt=Math.max(-.45,Math.min(.5,Number.isFinite(pitch)?pitch:0));
  const dx=Math.cos(angle),dz=Math.sin(angle);
  if(mode==='touchline'){
    // Keep an entire stride in view. Portrait screens need more room
    // horizontally. Dragging orbits the action without rotating the player.
    const ratio=Number.isFinite(aspect)&&aspect>0?aspect:1;
    const distance=Math.max(4.05,3.8/Math.max(.35,ratio));
    const x=Math.sin(.32-angle),z=Math.cos(.32-angle);
    const clearance=Math.min(scenario.width/200-Math.abs(centre.x),
      scenario.height/200-Math.abs(centre.z));
    // Rise above goals, boards and dugouts near the edges of a small pitch.
    const lift=Math.max(0,Math.min(1,(distance-clearance)/2.8));
    const elevation=Math.max(.10,.18+tilt+.62*lift);
    const reach=distance*Math.cos(elevation);
    return {fov:36,position:{x:centre.x+x*reach,y:.92+distance*Math.sin(elevation),z:centre.z+z*reach},
      target:{x:centre.x,y:.92,z:centre.z}};
  }
  if(mode==='player')return {fov:72,
    position:{x:centre.x+dx*.06,y:1.6,z:centre.z+dz*.06},
    target:{x:centre.x+dx*8,y:1.6-Math.tan(tilt+.22)*8,z:centre.z+dz*8}};
  return {fov:58,position:{x:centre.x-dx*5.2,y:4.5,z:centre.z-dz*5.2},
    target:{x:centre.x+dx*4,y:.6-Math.tan(tilt)*5,z:centre.z+dz*4}};
}

/** Free play shares one lens between rendering and touch projection.
 * A phone looks down the attack. Keep the two wings and the player behind
 * the ball in reach. The wide preset keeps the stadium's TV composition. */
export function practiceCameraPose(mode:FootballCamera,scenario:Pick<PassingScenario,'width'|'height'>,
  focus:Point,aspect:number,yaw=0,pitch=0,zoom=1):FootballCameraPose{
  if(mode!=='broadcast')return footballCameraPose(mode,scenario,focus,aspect,yaw,pitch);
  const ratio=Number.isFinite(aspect)&&aspect>0?aspect:1;
  const centre=scenarioToWorld(focus,scenario);
  const magnification=Number.isFinite(zoom)?Math.max(1,Math.min(1.5,zoom)):1;
  const pose=footballCameraPose(mode,scenario,focus,ratio);
  if(ratio<1.42){
    // Blend the heading on tablets so a resize never swings by 60 degrees.
    const transition=Math.max(0,(ratio-.9)/.52);
    const blend=transition*transition*(3-2*transition);
    const mix=(near:number,wide:number)=>near+(wide-near)*blend;
    const dx=pose.target.x-pose.position.x,dz=pose.position.z-pose.target.z;
    const dy=pose.position.y-pose.target.y;
    const distance=mix(Math.max(19,13.55/ratio+1.9),Math.hypot(dx,dy,dz));
    const angle=mix(.045,Math.atan2(dz,dx));
    const elevation=mix(.61,.64),reach=distance*Math.sqrt(1-elevation*elevation);
    const x=mix(centre.x*.68+1.3,pose.target.x),z=mix(centre.z*.74-.94,pose.target.z);
    const y=mix(.35,pose.target.y);
    pose.fov=mix(51,pose.fov);
    pose.target={x,y,z};
    pose.position={x:x-reach*Math.cos(angle),y:y+distance*elevation,z:z+reach*Math.sin(angle)};
  }
  // With less space outside the centre, follow the play more closely.
  const follow=(magnification-1)*1.6;
  // Leave room to aim upfield while moving the point of focus. Taper
  // the lead as the ball approaches the net.
  const lead=Math.max(0,Math.min(4.5,(scenario.width/200-centre.x)*.35));
  const dx=(centre.x+lead-pose.target.x)*follow,dz=(centre.z-pose.target.z)*follow;
  pose.target.x+=dx;pose.position.x+=dx;
  pose.target.z+=dz;pose.position.z+=dz;
  const fit=ratio>2?Math.min(1.38,ratio/2):1;
  if(magnification*fit>1)pose.fov=Math.atan(Math.tan(pose.fov*Math.PI/360)/(magnification*fit))*360/Math.PI;
  return pose;
}
