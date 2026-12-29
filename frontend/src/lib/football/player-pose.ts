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
  sole:number,toe:number,yaw:number,depth=0){
  const down=height-sole,spread=Math.atan2(side,down),plane=Math.hypot(down,side);
  const length=Math.hypot(plane,forward);
  const hip=-Math.atan2(forward,plane)-angle((thigh*thigh+length*length-shin*shin)/(2*thigh*length));
  const knee=angle((length*length-thigh*thigh-shin*shin)/(2*thigh*shin));
  leg.root.position.set(sign*.101+shift,height,depth);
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
  const practice=!!(active&&footwork?.practice&&model.identity.kit!=='keeper');
  const rest=practice?still:0;
  // Stagger the ready poses. The small weight transfer is tied to recorded
  // time so paused replays, back steps and frame-rate changes stay identical.
  const beat=practice?now*.0031+model.identity.id*1.847:0;
  const settle=rest*Math.sin(beat),breath=rest*Math.sin(.63*beat);
  const gather=practice?(footwork?.backswing??0)*free:0;
  const receiver=practice?footwork?.receiveBoot:undefined;
  const receiveSide=receiver?.sign??1;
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
  const lift=practice?.25+.222*cross+.117*shot:.224+.155*cross+.069*shot;
  const sweep=.063*cross-.11*shot,yaw=.32+.21*cross-.23*shot;
  const steer=Math.min(1,Math.max(-1,footwork?.firstTouchSide??0))*give;
  const leftKick=direction<0?strike:0,rightKick=strike-leftKick;
  const leftFollow=direction<0?follow:0,rightFollow=follow-leftFollow;
  const reach=boot?.reach??.115,widthAtImpact=(boot?.width??.115)-.101;
  // Follow peaks at 0.6. A driven shot extends the knee and holds the ankle
  // firm across the body. The upward swing of a cross leads with the instep.
  const extension=practice?reach+(.453+.21*shot+.049*cross-reach)/.6:.405+.13*shot-.036*cross;
  const pointToe=practice?.52*shot-.32*cross-.08:-.2;
  const set=.092*still-.055*keeper+.017*weight+(work?.stagger??0);
  const plantZ=boot?.plantZ??.045;
  const takeLeft=receiveSide<0?trap:0,takeRight=trap-takeLeft;
  const giveLeft=receiveSide<0?give:0,giveRight=give-giveLeft;
  const cushion=receiver?.reach??.044;
  const draw=.062+(receiver?.drop??0)*.023;
  const catchLift=(receiver?.drop??0)*Math.sin(approach*Math.PI)*.078;
  const taking=.017+catchLift;
  const pullLeft=direction<0?gather:0,pullRight=gather-pullLeft;
  const back=.144+.154*shot+.053*cross,heel=.076+.133*shot+.064*cross;
  let lf=free*left.forward-set+plantZ*rightKick+reach*leftKick+(extension-reach)*leftFollow+
    .045*takeRight+cushion*takeLeft-draw*giveLeft-pullLeft*(back+.72*left.forward);
  let rf=free*right.forward+set+plantZ*leftKick+reach*rightKick+(extension-reach)*rightFollow+
    .045*takeLeft+cushion*takeRight-draw*giveRight-pullRight*(back+.72*right.forward);
  let lt=left.toe*Math.max(0,free-1.6*pullRight)-.09*leftKick+pointToe*leftFollow-.11*takeLeft+.055*giveLeft+.31*pullLeft;
  let rt=right.toe*Math.max(0,free-1.6*pullLeft)-.09*rightKick+pointToe*rightFollow-.11*takeRight+.055*giveRight+.31*pullRight;
  let ly=ankle+left.lift*Math.max(0,free-1.6*pullRight)+.029*leftKick+lift*leftFollow+taking*takeLeft+.013*giveLeft+heel*pullLeft;
  let ry=ankle+right.lift*Math.max(0,free-1.6*pullLeft)+.029*rightKick+lift*rightFollow+taking*takeRight+.013*giveRight+heel*pullRight;
  const shift=motion.shift*run-.092*direction*strike-.077*receiveSide*trap+turn*.125+.038*weight+
    (work?.shift??0)+.03*steer+.019*settle-.052*direction*gather;
  const width=.083*still+.068*keeper-.012*run;
  const receiveWidth=(receiver?.width??.115)-.101;
  let ls=-width+((boot?.plantX??-.157)+.101)*rightKick-.056*takeRight-receiveWidth*takeLeft-
    widthAtImpact*leftKick-shift+(work?.lx??0)-sweep*leftFollow+(receiveSide<0?.067*steer:0);
  let rs=width+((boot?.plantX??.157)-.101)*leftKick+widthAtImpact*rightKick+.056*takeLeft+
    receiveWidth*takeRight-shift+(work?.rx??0)+sweep*rightFollow+(receiveSide>0?.067*steer:0);
  // The supporting boot lands before the striking boot. Keep that foot
  // on the same patch of grass while the pelvis moves into the swing.
  if(practice&&boot&&now<model.kickAt&&model.kickAt-now<170){
    const t=Math.min(1,(now-model.kickAt+170)/110),weight=t*t*(3-2*t);
    if(direction<0){
      rf+=weight*(plantZ-rf);rs+=weight*(boot.plantX-.101-shift-rs);
      ry+=weight*(ankle-ry);rt*=1-weight;
    }else{
      lf+=weight*(plantZ-lf);ls+=weight*(boot.plantX+.101-shift-ls);
      ly+=weight*(ankle-ly);lt*=1-weight;
    }
  }
  let height=.854-.05*keeper-.013*run-.011*sprint+motion.rise*run-.033*brace-.092*cut
    -.039*load-.045*contact+.054*follow-.008*give-(work?.drop??0)+(work?.gait.height??0)*run;
  // Move the two hip sockets on a rigid pelvic axis. Solve back from each
  // original ankle target after rotating it, so neither foot slides on a cut.
  const yawHip=practice?limit(.223*(lf-rf)+.29*turn+.055*settle+.089*direction*gather,.23):0;
  const bankHip=practice?.078*motion.shift*run/.038+.04*settle+.033*direction*strike:0;
  const hipY=.101*Math.sin(bankHip),hipZ=.101*Math.cos(bankHip)*Math.sin(yawHip);
  const inset=.101*(1-Math.cos(bankHip)*Math.cos(yawHip));
  if(practice)height+=.022*still+.005*breath+.014*run-.017*gather;
  height=supportHeight(height-hipY,lf-hipZ,ls-inset,ly)+hipY;
  height=supportHeight(height+hipY,rf+hipZ,rs+inset,ry)-hipY;
  const open=.19*still+.055*run+(work?.open??0);
  const inside=receiver?.64:.5;
  legPose(model.leftLeg,-1,height-hipY,shift+inset,lf-hipZ,ls-inset,ly,lt,
    -open-.08*(rightKick+takeRight)-yaw*leftKick-inside*takeLeft-.15*giveLeft+
    (receiveSide<0?.25*steer:0)-(work?.leftPlantAngle??0),hipZ);
  legPose(model.rightLeg,1,height+hipY,shift-inset,rf+hipZ,rs+inset,ry,rt,
    open+.08*(leftKick+takeLeft)+yaw*rightKick+inside*takeRight+.15*giveRight+
    (receiveSide>0?.25*steer:0)+(work?.rightPlantAngle??0),-hipZ);

  const pitch=.201+.069*load+.062*keeper-.033*run+(motion.lean+(work?.gait.lean??0))*run+lean*free-.076*brace+
    .083*trap-.12*follow+(work?.pitch??0)+.19*shot*strike-.095*cross*strike-
    .046*rest+.012*breath-.061*gather;
  const twist=-.135*scan+motion.ribs*(.65*run+.35*sprint)+.17*weight+.36*turn+
    direction*(.212*strike-(.79+.31*shot-.14*cross)*follow)+receiveSide*(-.23*trap+.152*give)+
    (work?.twist??0)+.21*steer-.37*yawHip+.158*direction*gather;
  const roll=-turn*free+motion.shift*run+direction*((.163+.125*cross)*strike-.085*follow)+.103*receiveSide*trap-.072*weight+(work?.roll??0)-.023*settle;
  model.body.position.set(shift,height,0);
  model.body.rotation.set(pitch,twist,roll,'YXZ');
  model.head.rotation.set(-pitch*.76+.098*contact,-twist*.81+turn*.66,-roll*.77);
  armPose(model.leftArm,-1,motion.leftDrive,motion.leftBend,motion.leftSpread,
    run,sprint,still,keeper,turn,brace,strike,follow,trap,direction);
  armPose(model.rightArm,1,motion.rightDrive,motion.rightBend,motion.rightSpread,
    run,sprint,still,keeper,turn,brace,strike,follow,trap,direction);
  // Scapulae glide across the ribs as the opposite leg drives. In an
  // unpressured stance the arms hang lower, with independent soft elbows.
  const quiet=rest*(1-(work?.balance??0));
  const travel=practice?.023*run*(motion.leftDrive-motion.rightDrive)*.5:0;
  model.leftArm.root.position.set(-.216,.46+.004*breath+.008*settle,-travel);
  model.rightArm.root.position.set(.216,.46+.004*breath-.008*settle,travel);
  if(practice){
    model.leftArm.root.rotation.z+=.175*quiet+.111*takeRight-.162*pullRight;
    model.rightArm.root.rotation.z-=.175*quiet+.111*takeLeft-.162*pullLeft;
    model.leftArm.joint.rotation.x+=.53*quiet+.091*settle;
    model.rightArm.joint.rotation.x+=.53*quiet-.091*settle;
    model.leftArm.root.rotation.x+=.18*quiet+.41*pullLeft-.21*pullRight;
    model.rightArm.root.rotation.x+=.18*quiet+.41*pullRight-.21*pullLeft;
    const trailing=direction<0?model.leftArm:model.rightArm;
    trailing.root.rotation.x+=.74*shot*follow;
    trailing.root.rotation.z+=direction*.18*shot*follow;
    model.leftArm.end.rotation.z+=.085*quiet+.04*run;
    model.rightArm.end.rotation.z-=.085*quiet+.04*run;
  }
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
