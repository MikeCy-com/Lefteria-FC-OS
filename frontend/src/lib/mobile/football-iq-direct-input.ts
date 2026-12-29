import {lookDelta} from './football-iq-practice-view.ts';
import type {Point} from './football-iq-engine.ts';
import {holdTime,type FieldTuning,driveFromDrag,steerPlayer,tapCommand,travelRadius,type FieldCommand,type FieldDrive,type PracticeHit} from './football-iq-gesture.ts';
import type {FootballCamera,FootballViewBasis} from './football-iq-scene-types.ts';

export type FieldFeedback={
  start:Point;end:Point;drive?:FieldDrive;preview?:FieldCommand;target?:number;hold?:number;
};
type Session={id:number;time:number;start:Point;end:Point;hit:PracticeHit;controlled:number;carrier:number|null;
  looking:boolean;map:boolean;drag:boolean;switchCommand?:FieldCommand;flight:boolean;secondary:boolean;radius:number;rect:DOMRect;loftMs:number};
type Host={
  team:number[];
  read:()=>{controlled:number;carrier:number|null;camera:FootballCamera;basis:FootballViewBasis;enabled:boolean;tuning?:FieldTuning};
  hit:(x:number,y:number)=>PracticeHit|null;
  turn?:(radians:number)=>void;
  radarHit?:(button:HTMLElement,y:number)=>PracticeHit|null;
  move:(drive:FieldDrive|null,buffer:boolean,impulse?:boolean)=>void;
  pass:(command:FieldCommand)=>void;
  cancelSwitch:(command:FieldCommand)=>void;
  go:(point:Point|null)=>void;
  feedback:(value:FieldFeedback|null)=>void;
};

/** Claim practice gestures before canvas orbit / tactical click listeners.
 * A second finger can kick without taking the steering pointer. */
export function bindField(node:HTMLElement,host:Host){
  const sessions=new Map<number,Session>();
  let charge=0;
  function show(s:Session,drive?:FieldDrive){
    const held=performance.now()-s.time;
    const local=(p:Point)=>({x:p.x-s.rect.left,y:p.y-s.rect.top});
    const preview=s.drag?undefined:tapCommand(s.hit,held,s.controlled,s.carrier,host.team,s.loftMs)??undefined;
    const hold=preview?.action==='pass'||preview?.action==='cross'?Math.min(1,held/s.loftMs):undefined;
    host.feedback({start:local(s.start),end:local(s.end),drive,preview,hold,
      target:s.hit.kind==='player'&&host.team.includes(s.hit.id)?s.hit.id:undefined});
    clearTimeout(charge);
    if(preview&&held<920){
      const delay=held<s.loftMs?Math.min(40,Math.ceil(s.loftMs-held)):40;
      charge=window.setTimeout(()=>{if(sessions.has(s.id))show(s);},delay);
    }
  }
  function driveFor(s:Session,basis:FootballViewBasis){
    return driveFromDrag(s.end.x-s.start.x,s.end.y-s.start.y,s.radius,basis);
  }
  // With the first thumb held forward, turning with the other should also
  // steer the run. There may be no new move event from the stationary thumb.
  function heldDrive(basis:FootballViewBasis){
    for(const s of sessions.values())if(s.drag)return driveFor(s,basis);
    return null;
  }
  function finish(s:Session,commit:boolean){
    if(!sessions.delete(s.id))return;
    if(node.hasPointerCapture(s.id))node.releasePointerCapture(s.id);
    clearTimeout(charge);
    host.feedback(null);
    const current=host.read();
    if(s.drag||s.looking){
      if(s.drag){
        // A quick drag can end before the first simulation step.
        if(!commit&&s.switchCommand)host.cancelSwitch(s.switchCommand);
        host.move(null,commit&&current.carrier===null,commit&&performance.now()-s.time<135);
      }
      for(const other of sessions.values()){
        if(!other.looking&&current.enabled)show(other,other.drag?driveFor(other,current.basis):undefined);
      }
      return;
    }
    if(!commit||!current.enabled||current.controlled!==s.controlled||current.carrier!==s.carrier)return;
    const cmd=tapCommand(s.hit,performance.now()-s.time,s.controlled,s.carrier,host.team,s.loftMs);
    if(cmd){
      // A steering finger still on glass belongs to the old player.
      for(const other of sessions.values())finish(other,false);
      host.pass(cmd);
    }else if(!s.secondary&&s.hit.kind==='ground')host.go(s.hit.point);
    else if(!s.secondary&&s.hit.kind==='player'&&s.hit.id===current.controlled)host.go(null);
  }
  function clear(){
    for(const s of sessions.values())finish(s,false);
    clearTimeout(charge);host.feedback(null);
  }
  function down(e:PointerEvent){
    const el=e.target;
    if(!(el instanceof Element)||e.button!==0||sessions.size>=2)return;
    const surface=el.closest('canvas,.fallback-pitch');
    const map=surface?null:el.closest<HTMLElement>('[data-radar-target]');
    if(!surface&&!map)return;
    const h=host.read();
    if(!h.enabled)return;
    const {clientX:x,clientY:y}=e;
    let hit=map?host.radarHit?.(map,y):host.hit(x,y);
    if(map&&(!hit||!tapCommand(hit,0,h.controlled,h.carrier,host.team)))return;
    const orbit=h.camera==='touchline'||h.camera==='follow';
    if(orbit&&(!hit||hit.kind==='ground')&&h.carrier!==null)return;
    if(!hit)hit={kind:'player',id:h.controlled};
    const secondary=sessions.size>0;
    if(secondary){
      const primary=sessions.values().next().value;
      if(!primary||(!primary.drag&&!primary.looking))return;
      const canLook=primary.drag&&h.camera==='player'&&host.turn;
      if(!canLook&&!tapCommand(hit,0,h.controlled,h.carrier,host.team))return;
    }
    const rect=node.getBoundingClientRect();
    try{node.setPointerCapture(e.pointerId);}catch{return;}
    e.preventDefault();e.stopPropagation();
    // Capturing the gesture here also bypasses the scene's mouse-focus handler.
    if(e.pointerType==='mouse')el.closest<HTMLElement>('[role="application"]')?.focus({preventScroll:true});
    const s:Session={id:e.pointerId,time:performance.now(),start:{x,y},end:{x,y},hit,
      controlled:h.controlled,carrier:h.carrier,map:!!map,looking:false,drag:false,flight:h.carrier===null,secondary,rect,
      radius:travelRadius(rect.width,rect.height,h.tuning?.travel),loftMs:holdTime(h.tuning?.hold)};
    sessions.set(s.id,s);show(s);
  }
  function move(e:PointerEvent){
    const s=sessions.get(e.pointerId);
    if(!s)return;
    e.stopPropagation();
    const h=host.read();
    if(!h.enabled){finish(s,false);return;}
    const previous=s.end;
    s.end={x:e.clientX,y:e.clientY};
    const dx=e.clientX-s.start.x,dy=e.clientY-s.start.y;
    if(s.map){
      // A moving dot is locked at press time. Sliding off cancels the kick.
      if(Math.hypot(dx,dy)>14)finish(s,false);
      return;
    }
    if(!s.drag&&!s.looking&&Math.hypot(dx,dy)<10)return;
    // Classify before hit-specific movement. Swiping across a teammate or
    // goal must not kick, switch player, or steer a first touch.
    const canTurn=!s.secondary||s.looking||Array.from(sessions.values()).some(other=>other.drag);
    if(canTurn&&!s.drag&&h.camera==='player'&&host.turn&&(s.looking||Math.abs(dx)>Math.abs(dy))){
      const delta=s.looking?e.clientX-previous.x:dx;
      if(!s.looking){s.looking=true;clearTimeout(charge);host.feedback(null);}
      host.turn(lookDelta(delta,s.rect.width));
      return;
    }
    if(s.secondary){finish(s,false);return;}
    if(s.hit.kind==='goal'&&!s.flight){
      const hit=host.hit(e.clientX,e.clientY);
      if(hit?.kind==='goal')s.hit=hit;
      else if(Math.hypot(dx,dy)>42){finish(s,false);return;}
      show(s);return;
    }
    if(!s.drag){
      s.drag=true;
      const target=steerPlayer(s.hit,h.controlled,h.carrier,host.team);
      if(target!==null){
        s.switchCommand={action:'switch',target};
        host.pass(s.switchCommand);
      }
    }
    const drive=driveFor(s,h.basis);
    host.move(drive,false);
    if(sessions.size===1)show(s,drive);
  }
  function up(e:PointerEvent){
    const s=sessions.get(e.pointerId);
    if(!s)return;
    e.stopPropagation();
    if(e.type==='pointerup'&&(e.clientX!==s.end.x||e.clientY!==s.end.y))move(e);
    finish(s,e.type==='pointerup');
  }
  function menu(e:Event){if(sessions.size)e.preventDefault();}
  node.addEventListener('pointerdown',down,true);
  node.addEventListener('pointermove',move,true);
  for(const name of ['pointerup','pointercancel','lostpointercapture'] as const)node.addEventListener(name,up,true);
  node.addEventListener('contextmenu',menu);
  return {clear,heldDrive,destroy(){
    clear();
    node.removeEventListener('pointerdown',down,true);
    node.removeEventListener('pointermove',move,true);
    for(const name of ['pointerup','pointercancel','lostpointercapture'] as const)node.removeEventListener(name,up,true);
    node.removeEventListener('contextmenu',menu);
  }};
}
