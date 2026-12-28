/** Pose only. World position, heading, possession and the game clock belong to the scene. */
import {Euler,Quaternion} from 'three';
import {footballContactPose,footballFootstep,FOOTBALL_SEGMENT_MS} from './motion.ts';
import type {FootballPlayer} from './players.ts';

const thigh=.43,shin=.42,ankle=.081;
const reach=thigh+shin-.007; // leave a little knee flex at full extension
const angle=(cosine:number)=>Math.acos(Math.max(-1,Math.min(1,cosine)));
const rotation=new Euler(),boot=new Quaternion();

// Lower the one shared pelvis if either foot needs extra reach. Ease into the
// constraint so the grounded boot can keep travelling backwards at field speed.
function supportHeight(height:number,forward:number,side:number,sole:number){
  const limit=sole+Math.sqrt(Math.max(0,reach*reach-forward*forward-side*side));
  const overlap=Math.max(0,.018-Math.abs(limit-height));
  return Math.min(height,limit)-overlap*overlap/(4*.018);
}

function legPose(leg:FootballPlayer['leftLeg'],sign:number,height:number,shift:number,forward:number,side:number,
  sole:number,toe:number,yaw:number){
  const down=height-sole,spread=Math.atan2(side,down),plane=Math.hypot(down,side);
  const length=Math.hypot(plane,forward);
  const hip=-Math.atan2(forward,plane)-angle((thigh*thigh+length*length-shin*shin)/(2*thigh*length));
  const knee=angle((length*length-thigh*thigh-shin*shin)/(2*thigh*shin));
  leg.root.position.set(sign*.101+shift,height,0);
  leg.root.rotation.set(hip,0,spread,'ZXY');
  leg.joint.rotation.x=knee;
  // Cancel both the knee bend and the sideways placement before directing
  // the instep. Otherwise turning the toes also rolls the studs underground.
  leg.end.quaternion.setFromEuler(rotation.set(-hip-knee,0,-spread,'XZY'));
  leg.end.quaternion.multiply(boot.setFromEuler(rotation.set(toe,yaw,0,'YXZ')));
}

function armPose(arm:FootballPlayer['leftArm'],sign:number,swing:number,run:number,sprint:number,
  ready:number,turn:number,balance:number){
  const drive=-sign*swing;
  const extension=sign<0?balance:balance*.43;
  arm.root.rotation.set(
    .065+.21*run+drive*(.53+.22*sprint)-.18*ready+sign*balance*.29,
    -sign*(.09+.13*run)+turn*.35,
    sign*(.14+.09*run+.49*ready+.44*extension)+turn*.48,'ZXY');
  arm.joint.rotation.x=-.37-.27*run-.52*sprint+.17*drive-.39*ready-.18*balance;
  arm.end.rotation.set(.075+.11*run,sign*(.13+.17*run),-sign*(.07+.06*ready));
}

export function animateFootballRig(model:FootballPlayer,now:number,active:boolean){
  const {phase,pace,stride,turn,lean}=model;
  const left=footballFootstep(phase,pace,stride),right=footballFootstep(phase+Math.PI,pace,stride);
  const {kick,follow,receive}=footballContactPose(now-model.kickAt,now-model.receiveAt,active);
  // The scene can announce a new receiver one visual segment before arrival.
  // Match the receive envelope's zero slope at contact. Never anticipate a
  // kick or a reception that hasn't been explicitly scheduled.
  const until=model.receiveAt-now;
  const approach=active&&until>0&&until<FOOTBALL_SEGMENT_MS?1-until/FOOTBALL_SEGMENT_MS:0;
  const cushion=receive+approach*approach*(3-2*approach);
  const strike=kick+(1-kick)*follow,trap=(1-strike)*cushion;
  const contact=strike+trap,free=1-contact,run=stride*free,sprint=pace*run;
  const still=(1-stride)*free,ready=model.identity.kit==='keeper'?still:0;
  // Keep the eye line on play but vary which leg carries the weight while
  // waiting. At rest an athlete holds the stance without an idle render loop.
  const support=Math.sin(model.identity.id*2.39)*(still-ready);

  // A pass can arrive on either half of the stride. Blend *to* the contact
  // targets, rather than adding a kick to a foot that could be behind the hip.
  const lf=free*left.forward-.043*still+.045*contact;
  const rf=free*right.forward+.043*still+.115*kick+.34*follow+.044*trap;
  const lt=left.toe*free,rt=right.toe*free-.09*kick-.23*follow-.11*trap;
  const ly=ankle+left.lift*free;
  const ry=ankle+right.lift*free+.029*kick+.21*follow+.017*trap;
  const rhythm=phase-Math.PI*(.56-.27*pace);
  const shift=-Math.cos(rhythm)*run*.022-.045*contact+turn*.065+.029*support;
  const width=.047*still+.071*ready-.012*run;
  const ls=-width-.056*contact-shift,rs=width+.014*contact-shift;
  let height=.895-.043*ready-.045*run-.012*sprint-.013*Math.cos(rhythm*2)*run-.042*contact;
  height=supportHeight(height,lf,ls,ly);
  height=supportHeight(height,rf,rs,ry);
  legPose(model.leftLeg,-1,height,shift,lf,ls,ly,lt,-.12*still-.055*run-.08*contact);
  legPose(model.rightLeg,1,height,shift,rf,rs,ry,rt,.12*still+.055*run+.32*strike+.5*trap);

  // The opposite shoulder leads with each planted foot. Keep the line of
  // sight steadier than the chest and open the arms for balance on contact.
  const swing=(left.forward-right.forward)*free/.78;
  const pitch=.079+.05*run+lean*free+.115*ready+.072*trap-.055*follow+.062*still;
  const twist=-swing*.14-.17*strike-.075*trap+.14*support;
  const roll=-turn-.034*Math.cos(rhythm)*run+.12*strike+.055*trap-.045*support;
  model.body.position.set(shift,height,0);
  model.body.rotation.set(pitch,twist,roll,'YXZ');
  model.head.rotation.set(-pitch*.73+.065*contact,-twist*.73+turn*.66,-roll*.66);
  armPose(model.leftArm,-1,swing,run,sprint,ready,turn,contact);
  armPose(model.rightArm,1,swing,run,sprint,ready,turn,contact);
  model.leftArm.joint.rotation.x-=.19*(still-ready)+.12*support;
  model.rightArm.joint.rotation.x-=.19*(still-ready)-.12*support;
}
