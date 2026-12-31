import type {Vector3} from 'three';
import type {FootballMotion} from '../../football/motion.ts';

export type Side=1|-1;
export type Format=5|7|9|11;
export type CameraMode='broadcast'|'pro'|'orbit';
export type Role='keeper'|'defender'|'midfielder'|'striker';
export type Strike='pass'|'cross'|'shot';
export type Action=Strike|'tackle'|'switch';
export type Input={x:number;z:number;sprint:boolean;action?:Action;target?:number};
export type Field={size:Format;x:number;z:number;goal:number;bar:number};
export type Player={
  side:Side; number:number; role:Role; home:Vector3; pos:Vector3; vel:Vector3;
  heading:number; motion:FootballMotion; kickAt:number; receiveAt:number; tackleAt:number;
  diveAt:number; diveSide:number; diveHeight:number; kick:Strike;
};
export type Match={
  field:Field; players:Player[]; ball:import('./BallPhysics.js').BallPhysics;
  carrier:Player|null; control:Player; receiver:Player|null; last:Player;
  time:number; end:number; phase:'playing'|'restart'|'finished';
  score:[number,number]; possession:[number,number];
  restart:{at:number;side:Side;x:number;z:number;reason:'goal'|'corner'|'throw'|'goalKick'}|null;
  event:string; eventUntil:number; touchAt:number; freeAt:number; heldSince:number;
};
