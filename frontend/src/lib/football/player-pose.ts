/** Pose only. World position, heading, possession and the game clock belong to the scene. */
import {Euler,Quaternion} from 'three';
import {footballContactPose,footballFootstep,FOOTBALL_KICK_MS,FOOTBALL_SEGMENT_MS} from './motion.ts';
import {footballLandmarks} from './player-landmarks.ts';
import {balanceArm,prepareFootwork,type FootballFootwork} from './player-footwork.ts';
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

function armPose(arm:FootballPlayer['leftArm'],sign:number,drive:number,bend:number,spread:number,
  run:number,sprint:number,still:number,keeper:number,turn:number,brake:number,strike:number,follow:number,trap:number,kickingSide:number){
  // The opposite arm reaches across the pass to balance the instep, then
  // sweeps back as the chest comes through. The receiver opens both arms.
  const brace=sign*kickingSide<0?1:.53;
  const pump=drive*(.44*run+.56*sprint);
  // As the wrist passes the shorts, open the shoulder and carry the hand
  // outside the hip. The inside arm needs this space even on a sharp cut.
  const sweep=.5*(1+Math.tanh(3*drive))*(.21*run+.47*sprint);
  const reach=pump+(.025+sign*.16)*still-.29*keeper+sign*(kickingSide*(.39*strike-.78*follow)+.26*trap);
  const flare=spread*run+.155*sweep+.13*brake+(.49+sign*.05)*still+.36*keeper+
    brace*(.86*strike+.27*follow)+.64*trap;
  const fold=.66*(run-sprint)+bend*sprint+(1.38-sign*.044)*still-.16*keeper+
    (.86-.16*sign*kickingSide)*strike+.72*trap;
  const open=.17+.12*sprint-.31*sweep-.75*keeper;
  arm.root.rotation.set(reach,-sign*open+turn*.23,sign*flare+.42*(turn+sign*Math.abs(turn)),'ZXY');
  arm.joint.rotation.set(-fold,-sign*(.06+.09*sprint),sign*.045);
  arm.end.rotation.set(.16-.11*pump,sign*(.21+.18*sprint),-sign*(.08+.07*brake));
}

export function animateFootballRig(model:FootballPlayer,now:number,active:boolean,footwork?:FootballFootwork,seconds=0){
  const {phase,pace,stride,turn,lean}=model;
  const left=footballFootstep(phase,pace,stride),right=footballFootstep(phase+Math.PI,pace,stride);
  const motion=footballLandmarks(phase,pace);
  const {kick,follow,receive}=footballContactPose(now-model.kickAt,now-model.receiveAt,active);
  const until=model.receiveAt-now;
  const approach=active&&until>0&&until<FOOTBALL_SEGMENT_MS?1-until/FOOTBALL_SEGMENT_MS:0;
  // Keep the planted leg locked through peak extension (40% of the kick).
  // Then release the hip, both feet and the shoulders together into gait.
  const release=kick>0?Math.max(0,((now-model.kickAt)/FOOTBALL_KICK_MS-.4)/.6):1;
  // The recorded foot is already approaching the ball in the last sample
  // before release. Blend into contact instead of snapping between poses.
  const wind=active&&footwork?.strikeFoot&&now<model.kickAt?Math.max(0,1-(model.kickAt-now)/50):0;
  const strike=wind?wind*wind*(3-2*wind):1-release*release*(3-2*release);
  const trap=(1-strike)*(receive+approach*approach*(3-2*approach));
  const give=4*receive*(1-receive)*(1-strike);
  const contact=strike+trap,free=1-contact,run=stride*free,sprint=pace*run;
  const still=(1-stride)*free,keeper=model.identity.kit==='keeper'?still:0;
  const weight=Math.sin(model.identity.id*2.39)*(still-keeper);
  const brace=Math.min(1,Math.max(0,(.1*pace-lean)*8))*free;
  const cut=Math.abs(turn)*free;
  const load=(footwork?.load??0)*free,scan=(footwork?.scan??0)*free;
  const work=prepareFootwork(model,active?footwork:undefined,seconds,left,right,free);
  if(work){
    motion.rise*=work.gait.lift;motion.ribs*=work.gait.shoulder;
    motion.leftDrive*=work.gait.drive;motion.rightDrive*=work.gait.drive;
    // Follow the loaded leg when shuffling. A backpedal reverses the arm
    // drive along with the boots without turning the whole player around.
    motion.shift+=work.lateral*(.48*(left.lift-right.lift)-motion.shift);
    motion.rise+=work.lateral*(.22*(left.lift+right.lift)-.014-motion.rise);
    motion.ribs*=(1-work.lateral)*(1-2*work.reverse);
    const swap=work.reverse*(motion.rightDrive-motion.leftDrive);
    motion.leftDrive+=swap;
    motion.rightDrive-=swap;
  }

  // A staggered stance, compression on the loaded leg, and a short inward
  // draw after first touch. Adapt the start of the swing to the last touch.
  // At peak extension either instep reaches the same follow-through.
  const boot=footwork?.strikeFoot,direction=boot?.sign??1;
  // Open the instep and lift for a cross. Drive over the top of a shot,
  // following across the body. The instant of impact is shared by all three.
  const cross=footwork?.strike==='cross'?1:0,shot=footwork?.strike==='shot'?1:0;
  const extension=.405+.13*shot-.036*cross,lift=.224+.155*cross+.069*shot;
  const sweep=.063*cross-.11*shot,yaw=.32+.21*cross-.23*shot;
  const steer=Math.min(1,Math.max(-1,footwork?.firstTouchSide??0))*give;
  const leftKick=direction<0?strike:0,rightKick=strike-leftKick;
  const leftFollow=direction<0?follow:0,rightFollow=follow-leftFollow;
  const reach=boot?.reach??.115,widthAtImpact=(boot?.width??.115)-.101;
  const set=.092*still-.055*keeper+.017*weight+(work?.stagger??0);
  const plantZ=boot?.plantZ??.045;
  const lf=free*left.forward-set+plantZ*rightKick+.045*trap+reach*leftKick+(extension-reach)*leftFollow;
  const rf=free*right.forward+set+plantZ*leftKick+reach*rightKick+(extension-reach)*rightFollow+.044*trap-.062*give;
  const lt=left.toe*free-.09*leftKick-.2*leftFollow;
  const rt=right.toe*free-.09*rightKick-.2*rightFollow-.11*trap+.055*give;
  const ly=ankle+left.lift*free+.029*leftKick+lift*leftFollow;
  const ry=ankle+right.lift*free+.029*rightKick+lift*rightFollow+.017*trap+.013*give;
  const shift=motion.shift*run-.092*direction*strike-.077*trap+turn*.125+.038*weight+(work?.shift??0)+.03*steer;
  const width=.083*still+.068*keeper-.012*run;
  const ls=-width+((boot?.plantX??-.157)+.101)*rightKick-.056*trap-widthAtImpact*leftKick-shift+(work?.lx??0)-sweep*leftFollow;
  const rs=width+((boot?.plantX??.157)-.101)*leftKick+widthAtImpact*rightKick+.014*trap-shift+(work?.rx??0)+sweep*rightFollow+.067*steer;
  let height=.854-.05*keeper-.013*run-.011*sprint+motion.rise*run-.033*brace-.092*cut
    -.039*load-.045*contact+.054*follow-.008*give-(work?.drop??0)+(work?.gait.height??0)*run;
  height=supportHeight(height,lf,ls,ly);
  height=supportHeight(height,rf,rs,ry);
  const open=.19*still+.055*run+(work?.open??0);
  legPose(model.leftLeg,-1,height,shift,lf,ls,ly,lt,-open-.08*(rightKick+trap)-yaw*leftKick-(work?.leftPlantAngle??0));
  legPose(model.rightLeg,1,height,shift,rf,rs,ry,rt,open+.08*leftKick+yaw*rightKick+.5*trap+.15*give+.25*steer+(work?.rightPlantAngle??0));

  const pitch=.201+.069*load+.062*keeper-.033*run+(motion.lean+(work?.gait.lean??0))*run+lean*free-.076*brace+
    .083*trap-.12*follow+(work?.pitch??0)+.19*shot*strike-.095*cross*strike;
  const twist=-.135*scan+motion.ribs*(.65*run+.35*sprint)+.17*weight+.36*turn+
    direction*(.212*strike-(.79+.31*shot-.14*cross)*follow)-.23*trap+.152*give+(work?.twist??0)+.21*steer;
  const roll=-turn*free+motion.shift*run+direction*((.163+.125*cross)*strike-.085*follow)+.103*trap-.072*weight+(work?.roll??0);
  model.body.position.set(shift,height,0);
  model.body.rotation.set(pitch,twist,roll,'YXZ');
  model.head.rotation.set(-pitch*.76+.098*contact,-twist*.81+turn*.66,-roll*.77);
  armPose(model.leftArm,-1,motion.leftDrive,motion.leftBend,motion.leftSpread,
    run,sprint,still,keeper,turn,brace,strike,follow,trap,direction);
  armPose(model.rightArm,1,motion.rightDrive,motion.rightBend,motion.rightSpread,
    run,sprint,still,keeper,turn,brace,strike,follow,trap,direction);
  if(load>0){
    model.leftArm.root.rotation.z-=.21*load;
    model.rightArm.root.rotation.z+=.21*load;
  }
  const counter=direction>0?model.leftArm:model.rightArm;
  counter.root.rotation.z-=direction*strike*(.21*cross+.137*shot);
  counter.root.rotation.x+=direction*follow*(.39*shot-.21*cross);
  if(work){
    balanceArm(model.leftArm,-1,work.balance,work.shieldLeft);
    balanceArm(model.rightArm,1,work.balance,work.shieldRight);
  }
}

const gaze=new WeakMap<FootballPlayer,{yaw:number;pitch:number}>();
const sight=new Quaternion();
const limit=(v:number,maximum:number)=>Math.max(-maximum,Math.min(maximum,v));

/** After ball placement, aim the head in player space. Look down at a nearby
 * touch and raise the eyes as the ball leaves. Ease back to the running line
 * when the ball is behind, avoiding a left/right snap at the angle wrap. */
export function focusFootballPlayer(model:FootballPlayer,ball:{x:number;y:number;z:number},seconds:number,active:boolean,shoulderCheck=0){
  if(!active){gaze.delete(model);return;}
  const {group,body,head}=model;
  const dx=ball.x-group.position.x,dz=ball.z-group.position.z,distance=Math.hypot(dx,dz);
  const sin=Math.sin(group.rotation.y),cos=Math.cos(group.rotation.y);
  const ahead=dx*sin+dz*cos,side=dx*cos-dz*sin;
  const visible=Math.min(1,Math.max(0,(1+ahead/Math.max(.01,distance))*1.4));
  // When the touch runs out in front, check upfield. A first touch at the
  // instep or a pass crossing the runner's line still has their full attention.
  const space=Math.max(0,1-((ahead-1)/.4)**2-(side/.38)**2);
  const scan=space*space*model.stride;
  const yaw=limit(Math.atan2(side,Math.max(.24,ahead)),.61)*visible*(1-.74*scan)-.52*shoulderCheck;
  const pitch=limit(Math.atan2(body.position.y+head.position.y-ball.y,distance)*.54,.46)*visible*(1-.76*scan);
  let look=gaze.get(model);
  if(!look){
    look={yaw,pitch};gaze.set(model,look);
  }else{
    const blend=1-Math.exp(-17*Math.max(0,Math.min(seconds,.05)));
    look.yaw+=(yaw-look.yaw)*blend;look.pitch+=(pitch-look.pitch)*blend;
  }
  // Stabilise against the moving chest, within a comfortable neck envelope.
  sight.setFromEuler(rotation.set(look.pitch,look.yaw,0,'YXZ'));
  head.quaternion.copy(body.quaternion).invert().multiply(sight);
  rotation.setFromQuaternion(head.quaternion,'YXZ');
  head.rotation.set(limit(rotation.x,.3),limit(rotation.y,.65),limit(rotation.z,.24),'YXZ');
}
