import type {PassingFrame,Point} from './football-iq-engine.ts';

/** Cameras are presentation preferences, never part of a submitted attempt. */
export type FootballCamera='tactical'|'follow'|'player';
export type FootballCameraMode=FootballCamera;
export type FootballPick={kind:'player';id:number}|{kind:'ground';point:Point};
export type FootballPitchPick=FootballPick;
export type FootballSceneFailure='webgl-unavailable'|'context-lost'|'render-failed';
export type FootballSceneOptions={
  onPick:(pick:FootballPitchPick)=>void;
  onFailure:(reason:FootballSceneFailure)=>void;
  reducedMotion?:boolean;
};
export interface FootballScene {
  updateFrame(frame:PassingFrame):void;
  setCamera(mode:FootballCameraMode):void;
  setPaused(paused:boolean):void;
  setInteractive(enabled:boolean):void;
  resize():void;
  dispose():void;
}
