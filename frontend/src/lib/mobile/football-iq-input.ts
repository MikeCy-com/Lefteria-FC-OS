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

/** Look toward the attacking end on narrow screens. Both touch aiming
 * and steering use the resulting view, with the goal in the upper half. */
export function practiceCameraPose(mode:FootballCamera,scenario:Pick<PassingScenario,'width'|'height'>,
  focus:Point,aspect:number,yaw=0,pitch=0):FootballCameraPose{
  if(mode==='broadcast'&&aspect<1.17){
    const c=scenarioToWorld(focus,scenario);
    const dist=Math.max(24,18/Math.max(.38,aspect));
    const x=Math.max(-4,Math.min(5,c.x*.42+1.6)),z=c.z*.4;
    return {fov:51,position:{x:x-dist*.697,y:dist*.701,z:z+dist*.15},target:{x,y:.35,z}};
  }
  return footballCameraPose(mode,scenario,focus,aspect,yaw,pitch);
}
