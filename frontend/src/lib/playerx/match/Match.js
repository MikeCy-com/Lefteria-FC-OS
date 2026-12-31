import {Vector3} from 'three';
import {BALL_RADIUS} from '../../football/ball-size.ts';
import {BallPhysics,STEP} from './BallPhysics.js';
import {fieldFor,squad,moveAI,steer,outlet,closest,clamp,gap} from './TeamAI.js';

/** @import {Format,Match,Side,Input,Player,Strike} from './types.ts' */
export const DURATION=180;
const dest=new Vector3();
/** @param {Side} side @returns {Side} */
const opposite=side=>side===1?-1:1;

/** @param {Match} m @param {Side} side @param {number} number */
function shirt(m,side,number){
  const found=m.players.find(p=>p.side===side&&p.number===number);
  if(!found)throw new RangeError('Shirt missing in lineup');
  return found;
}

/** @param {Format} size @returns {Match} */
export function createMatch(size){
  const field=fieldFor(size),players=[...squad(field,1),...squad(field,-1)];
  /** @type {Match} */
  const m={field,players,ball:new BallPhysics(),carrier:null,control:players[0],receiver:null,last:players[0],
    time:0,end:DURATION,phase:'playing',score:[0,0],possession:[0,0],restart:null,
    event:'',eventUntil:0,touchAt:-1,freeAt:-1,heldSince:0};
  kickoff(m,1);
  return m;
}

/** @param {Match} m @param {string} text */
function announce(m,text){m.event=text;m.eventUntil=m.time+1.25;}

/** @param {Match} m @param {Player} p */
function take(m,p){
  m.carrier=m.last=p;m.receiver=null;
  m.heldSince=m.time;p.receiveAt=m.time;m.touchAt=m.time;
  if(p.side===1&&p.role!=='keeper')m.control=p;
  else if(m.control.role==='keeper')m.control=shirt(m,1,4);
  m.ball.vel.copy(p.vel).multiplyScalar(.65);m.ball.spin.set(0,0,0);
}

/** @param {Match} m @param {Side} side */
function kickoff(m,side){
  for(const p of m.players){
    p.pos.copy(p.home);p.vel.set(0,0,0);p.heading=p.side*Math.PI/2;
    p.motion=nextStill(p.number);
    p.tackleAt=p.diveAt=p.receiveAt=p.kickAt=-10;
  }
  // Keep the opposing centre forward outside the centre circle.
  const forward=shirt(m,opposite(side),9);
  forward.pos.x=side*(m.field.size===11?9.6:m.field.z*.31+.55);
  m.ball.reset();m.control=shirt(m,1,9);
  const p=shirt(m,side,9);p.pos.set(-side*.43,0,0);
  take(m,p);
}

function nextStill(number=0){return {phase:number*.71,stride:0,turn:0,lean:0,pace:0};}

/** @param {Match} m @param {Player} p @param {Strike} kind @param {Input} input */
function release(m,p,kind,input){
  const {ball:b,field:f}=m;
  if(gap(p,b.pos)>.98||b.pos.y>.68)return;
  if(kind==='shot'){
    const keeper=shirt(m,opposite(p.side),1);
    const corner=Math.abs(input.z)>.22?Math.sign(input.z):keeper.pos.z>0?-1:1;
    const distance=Math.max(.15,f.x-b.pos.x*p.side);
    const curl=corner*p.side*16;
    // Leave room inside the post for the ball and compensate for the bend.
    const target=corner*(f.goal-.38+Math.min(1,distance*distance*.0018));
    const speed=clamp(18+distance*.38,18,29);
    const t=Math.hypot(distance,target-b.pos.z)/speed;
    b.kick(p.side*distance,target-b.pos.z,speed,clamp(.65/t+t*5.15,1.3,8.5),curl);
  }else{
    const mate=input.target===undefined?outlet(m,p,input.x,input.z):
      m.players.find(q=>q.side===p.side&&q.number===input.target&&q!==p&&q.role!=='keeper');
    if(!mate)return;
    const d=gap(mate,b.pos),cross=kind==='cross';
    const speed=clamp(9+d*.48,10,cross?25:22),lead=clamp(d/speed,.1,1.1);
    const x=clamp(mate.pos.x+mate.vel.x*lead,.5-f.x,f.x-.5);
    const z=clamp(mate.pos.z+mate.vel.z*lead,.5-f.z,f.z-.5);
    if(cross)b.loft(x-b.pos.x,z-b.pos.z,speed,22*Math.sign(z-b.pos.z));
    else b.kick(x-b.pos.x,z-b.pos.z,speed);
    m.receiver=mate;
    if(p.side===1)m.control=mate;
  }
  p.kick=kind;p.kickAt=m.time;
  m.last=p;m.freeAt=m.time;m.carrier=null;
}

/** @param {Match} m @param {Player} p */
function decide(m,p){
  const held=m.time-m.heldSince;
  if(p.role==='keeper'){
    if(held>.84&&m.time-p.diveAt>1)release(m,p,'pass',{x:0,z:0,sprint:false});
    return;
  }
  if(held<.39)return;
  const distance=Math.hypot(p.pos.x-m.field.x*p.side,p.pos.z);
  const pressed=m.players.some(q=>q.side!==p.side&&gap(q,p.pos)<2.9);
  if(distance<Math.min(19,m.field.x*.47))release(m,p,'shot',{x:0,z:0,sprint:false});
  else if(pressed||held>1.85){
    const target=outlet(m,p);
    if(target&&(!pressed||gap(target,p.pos)>2)){
      const cross=Math.abs(p.pos.z)>m.field.z*.48&&target.role==='striker'&&gap(target,p.pos)>9;
      release(m,p,cross?'cross':'pass',{x:0,z:0,sprint:false,target:target.number});
    }
  }
}

/** Separate shoulders before measuring which boot can play the ball.
 * @param {Match} m */
function separate(m){
  const {players,field:f}=m;
  for(let i=0;i<players.length;i++){
    const a=players[i];
    for(let j=i+1;j<players.length;j++){
      const b=players[j],x=a.pos.x-b.pos.x,z=a.pos.z-b.pos.z;
      if(x*x+z*z>=.64*.64)continue;
      const len=Math.hypot(x,z),push=(.64-len)*.5;
      const dx=len?x*push/len:push,dz=len?z*push/len:0;
      a.pos.x+=dx;a.pos.z+=dz;b.pos.x-=dx;b.pos.z-=dz;
    }
    a.pos.x=clamp(a.pos.x,.24-f.x,f.x-.24);a.pos.z=clamp(a.pos.z,.24-f.z,f.z-.24);
  }
}

/** @param {Match} m @param {Player} p */
function dribble(m,p){
  const {ball:b}=m,d=gap(p,b.pos),speed=p.vel.length();
  // A catch has to settle before the keeper can distribute on the ground.
  if(p.role==='keeper'&&b.pos.y>.68&&m.time-m.heldSince<.75)return;
  if(d>1.07||b.pos.y>.72){
    m.carrier=null;m.last=p;m.freeAt=m.time;return;
  }
  const elapsed=m.time-m.touchAt;
  // Alternating plants at phase 0 and π. Allow a short braking touch.
  if((elapsed>.085||elapsed>.045&&speed>1&&d<.29)&&(Math.abs(Math.sin(p.motion.phase))<.17||d<.29||speed<.6||elapsed>.38)){
    b.touch(p);m.touchAt=m.time;
  }
}

/** @param {Match} m @param {Player} p */
function tackle(m,p){
  const age=m.time-p.tackleAt;
  if(age<.095||age>.23||!m.carrier||p.side===m.carrier.side||m.carrier.role==='keeper')return;
  const b=m.ball;
  const x=p.pos.x+Math.sin(p.heading)*.61,z=p.pos.z+Math.cos(p.heading)*.61;
  if(b.pos.y>.36||Math.hypot(x-b.pos.x,z-b.pos.z)>.47)return;
  b.kick(Math.sin(p.heading),Math.cos(p.heading),3.7,.45);
  m.last=p;m.carrier=null;m.freeAt=m.time;
  announce(m,'Τάκλιν');
}

/** Live interceptions, predicted dives and reachable rebounds. No designated
 * pass target can claim the ball through a closer opponent. @param {Match} m */
function collect(m){
  const {ball:b}=m;
  // Let a successful poke clear the challenged boot before either player
  // tries to take the loose ball again, including on the contact tick.
  const poke=m.freeAt-m.last.tackleAt>=.095&&m.freeAt-m.last.tackleAt<=.23;
  if(poke&&m.time-m.freeAt<.12)return;
  let winner=null,nearest=Infinity;
  for(const p of m.players){
    if(p===m.last&&!poke&&m.time-m.freeAt<.24)continue;
    const keeper=p.role==='keeper'&&Math.abs(p.pos.x+p.side*m.field.x)<m.field.x*.23
      &&Math.abs(p.pos.z)<m.field.goal*3;
    const d=gap(p,b.pos),age=m.time-p.diveAt;
    const diving=keeper&&age>=0&&age<.56;
    const reach=diving?Math.sin(Math.PI*age/.56):0;
    const height=keeper?1.48+reach*.9:.62;
    if(b.pos.y>height||d> (keeper?.76+reach*.79:.61)||d>=nearest)continue;
    if(keeper&&age>.56&&age<1.12)continue;
    nearest=d;winner=p;
  }
  if(!winner)return;
  if(winner.role==='keeper'){
    if(nearest>.93||b.pos.y>1.68){
      b.kick(winner.side*.68,Math.sign(b.pos.z||1),Math.max(4,b.vel.length()*.34),2.1);
      m.last=winner;m.receiver=null;m.freeAt=m.time;
      announce(m,'Απόκρουση');return;
    }
    announce(m,'Μπλοκάρισμα');
  }else if(m.last.side!==winner.side)announce(m,'Κλέψιμο');
  take(m,winner);
}

/** @param {Match} m @param {{kind:string;x:number;z:number}} out */
function deadBall(m,out){
  const {field:f}=m,end=out.x>0?1:-1;
  const side=opposite(m.last.side);
  m.phase='restart';m.carrier=m.receiver=null;
  if(out.kind==='goal'){
    m.score[end===1?0:1]++;
    m.restart={reason:'goal',side:opposite(end),x:0,z:0,at:m.time+1.8};
    announce(m,'ΓΚΟΛ!');
  }else if(out.kind==='side'){
    m.restart={reason:'throw',side,x:clamp(out.x,.7-f.x,f.x-.7),z:out.z,at:m.time+1};
    announce(m,'Πλάγιο');
  }else if(side===end){
    m.restart={reason:'corner',side,x:out.x,z:(out.z<0?-1:1)*f.z,at:m.time+1};
    announce(m,'Κόρνερ');
  }else{
    m.restart={reason:'goalKick',side,x:end*(f.x-1.6),z:0,at:m.time+1};
    announce(m,'Ελεύθερο');
  }
}

/** @param {Match} m @param {NonNullable<Match['restart']>} r */
function restart(m,r){
  m.phase='playing';m.restart=null;
  if(r.reason==='goal'){kickoff(m,r.side);return;}
  const {field:f}=m;
  const x=clamp(r.x,.55-f.x,f.x-.55),z=clamp(r.z,.55-f.z,f.z-.55);
  m.ball.reset(x,z);
  const taker=r.reason==='goalKick'?shirt(m,r.side,1):closest(m,r.side);
  if(!taker)return;
  const face=Math.atan2(-x,-z);
  taker.pos.set(x-Math.sin(face)*.35,0,z-Math.cos(face)*.35);
  taker.heading=face;taker.vel.set(0,0,0);
  for(const q of m.players){
    if(q===taker||gap(q,m.ball.pos)>2.7)continue;
    q.pos.lerp(q.home,.24);q.vel.set(0,0,0);
  }
  take(m,taker);
}

/** One fixed simulation step. Only the first substep consumes a button press.
 * @param {Match} m @param {Input} input */
export function advance(m,input,auto=false){
  if(m.phase==='finished')return;
  m.time=Math.min(m.end,m.time+STEP);
  if(m.time>=m.end){
    m.phase='finished';m.event='Λήξη αγώνα';m.eventUntil=Infinity;return;
  }
  if(m.restart){
    if(m.restart.reason==='goal'){
      const b=m.ball;
      b.pos.x=clamp(b.pos.x+b.vel.x*STEP,-m.field.x-1.04,m.field.x+1.04);
      b.pos.y=Math.max(BALL_RADIUS,b.pos.y-.022);
    }
    if(m.time>=m.restart.at)restart(m,m.restart);
    return;
  }
  const held=m.carrier;
  if(held)m.possession[held.side===1?0:1]+=STEP;
  if(!auto&&input.action==='switch'&&held?.side!==1){
    m.control=closest(m,1,m.control)??m.control;
  }
  if(held){
    if(held===m.control&&!auto){
      if(input.action==='pass'||input.action==='cross'||input.action==='shot')
        release(m,held,input.action,input);
    }else decide(m,held);
  }
  const home=closest(m,1),away=closest(m,-1);
  for(const p of m.players){
    const press=p.side===1?home:away;
    if(p===m.control&&!auto){
      const k=(input.sprint?7.55:5.2)/Math.max(1,Math.hypot(input.x,input.z));
      steer(m,p,input.x*k,input.z*k,STEP);
      if(input.action==='tackle'&&m.carrier?.side===-1&&m.time-p.tackleAt>.82)p.tackleAt=m.time;
    }else{
      moveAI(m,p,press,dest,STEP);
      if(m.carrier&&p.side!==m.carrier.side&&gap(p,m.ball.pos)<1.17&&m.time-p.tackleAt>.88)
        p.tackleAt=m.time;
    }
  }
  separate(m);
  if(m.carrier)dribble(m,m.carrier);
  for(const p of m.players)tackle(m,p);
  const out=m.ball.step(m.field);
  if(out)deadBall(m,out);
  else if(!m.carrier)collect(m);
}

/** @param {Match} m */
export function statistics(m){
  const [a,b]=m.possession,percent=a+b>0?Math.round(a*100/(a+b)):null;
  const seconds=Math.floor(m.time+1e-8);
  return {clock:String(Math.floor(seconds/60)).padStart(2,'0')+':'+String(seconds%60).padStart(2,'0'),
    percent,home:m.score[0],away:m.score[1],shirt:m.control.number,
    event:m.eventUntil>m.time?m.event:'',attacking:m.carrier===m.control,
    finished:m.phase==='finished'};
}
