import type {Point} from './football-iq-engine.ts';
import type {PracticeAction,PracticeGait} from './football-iq-practice.ts';
import type {FootballViewBasis,FootballPick} from './football-iq-scene-types.ts';
import {footballControlDirection} from './football-iq-controls.ts';

export type PracticeHit=FootballPick|{kind:'goal';y:number};
export type FieldCommand={action:PracticeAction;target?:number;power?:number;aim?:number};
export type FieldDrive={direction:Point|null;gait:PracticeGait;close:boolean;amount:number};
export const LOFT_MS=340;
export const travelOptions={short:'Μικρή',normal:'Κανονική',long:'Μεγάλη'} as const;
export const holdOptions={quick:'Σύντομο',normal:'Κανονικό',patient:'Παρατεταμένο'} as const;
export type FieldTuning={travel:keyof typeof travelOptions;hold:keyof typeof holdOptions};
export const defaults:FieldTuning={travel:'normal',hold:'normal'};
const tuningKey='playerx.practice.controls.v1';
export function readTuning(store?:Pick<Storage,'getItem'>):FieldTuning{
  try{
    const [travel,hold]=(store??window.localStorage).getItem(tuningKey)?.split('|')??[];
    if(Object.hasOwn(travelOptions,travel)&&Object.hasOwn(holdOptions,hold))return {travel,hold} as FieldTuning;
  }catch{ /* Storage can be disabled. */ }
  return {...defaults};
}
export function saveTuning(value:FieldTuning,store?:Pick<Storage,'setItem'>){
  try{
    (store??window.localStorage).setItem(tuningKey,value.travel+'|'+value.hold);
    return true;
  }catch{return false;}
}
export const holdTime=(mode:FieldTuning['hold']='normal')=>({quick:230,normal:LOFT_MS,patient:530})[mode];
const clamp=(x:number,lo:number,hi:number)=>Math.max(lo,Math.min(x,hi));
export const travelRadius=(w:number,h:number,travel:FieldTuning['travel']='normal')=>
  clamp(Math.min(w,h)*.225,76,122)*({short:.73,normal:1,long:1.32})[travel];
export const strikePower=(ms:number)=>clamp(.42+Math.max(0,ms-90)*.00074,.42,1);

/** CSS distances are independent of pixel density. The camera, not the
 * touch device, defines which way is forward. Re-centering brakes. */
export function driveFromDrag(dx:number,dy:number,radius:number,basis:FootballViewBasis):FieldDrive{
  const d=Math.hypot(dx,dy);
  const amount=Number.isFinite(d)&&radius>0?clamp(d/radius,0,1):0;
  const direction=amount>.09?footballControlDirection({x:dx,y:dy},basis):null;
  const gait=amount<.33?'walk':amount<.58?'jog':amount<.83?'run':'sprint';
  return {direction,gait,close:amount<.45,amount};
}

export function approach(gap:number):{gait:PracticeGait;close:boolean}{
  // Slow down ahead of a tapped point so momentum cannot cause an endless orbit.
  return {gait:gap>1160?'sprint':gap>470?'run':gap>160?'jog':'walk',close:gap<220};
}

export function tapCommand(hit:PracticeHit,held:number,controlled:number,carrier:number|null,team:readonly number[],loftMs=LOFT_MS):FieldCommand|null{
  if(carrier===null||!team.includes(controlled)||!team.includes(carrier))return null;
  const power=strikePower(held);
  if(hit.kind==='goal')return controlled===carrier?{action:'shoot',power,aim:hit.y}:null;
  if(hit.kind!=='player'||!team.includes(hit.id))return null;
  if(controlled!==carrier){
    return hit.id===carrier||hit.id===controlled?{action:'call',power}:{action:'switch',target:hit.id};
  }
  if(hit.id===controlled)return null;
  return {action:held>=loftMs?'cross':'pass',power,target:hit.id};
}

/** A drag that starts on a runner takes control without kicking. A drag
 * during flight only directs the first touch of the intended receiver. */
export function steerPlayer(hit:PracticeHit,controlled:number,carrier:number|null,team:readonly number[]){
  return carrier!==null&&hit.kind==='player'&&team.includes(hit.id)&&hit.id!==controlled?hit.id:null;
}

export function diagramHit(point:Point,players:readonly {id:number;position:Point}[],width:number,height:number,reach:number):PracticeHit{
  let id:number|undefined,gap=reach;
  for(const a of players){
    const d=Math.hypot(a.position.x-point.x,a.position.y-point.y);
    if(d<gap){gap=d;id=a.id;}
  }
  if(id!==undefined)return {kind:'player',id};
  if(point.x>=width-140&&Math.abs(point.y-height/2)<310)return {kind:'goal',y:point.y};
  return {kind:'ground',point};
}
