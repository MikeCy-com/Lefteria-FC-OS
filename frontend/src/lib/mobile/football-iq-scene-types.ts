import type {FilmFrame} from './football-iq-film.ts';
import type {PassingFrame,Point} from './football-iq-engine.ts';
import type {FootballGraphicsQuality} from '../football/graphics-quality.ts';

/** Cameras are presentation preferences, never part of a submitted attempt. */
export type FootballCamera='broadcast'|'tactical'|'follow'|'player'|'touchline'|'goal';
export type FootballCameraMode=FootballCamera;
/** Normalized ground-plane directions from the actual rendered camera. */
export type FootballViewBasis={right:Point;forward:Point};
export type FootballPick={kind:'player';id:number}|{kind:'ground';point:Point};
export type FootballPitchPick=FootballPick;
export type FootballSceneFailure='webgl-unavailable'|'context-lost'|'render-failed';
export type FootballSceneOptions={
  onPick:(pick:FootballPitchPick)=>void;
  onFailure:(reason:FootballSceneFailure)=>void;
  onViewBasis?:(basis:FootballViewBasis)=>void;
  reducedMotion?:boolean;
  quality?:FootballGraphicsQuality;
};
export interface FootballScene {
  practiceHit?:(x:number,y:number)=>import('./football-iq-gesture.ts').PracticeHit|null;
  showFilm(moment:FilmFrame):void;
  updateFrame(frame:PassingFrame,reviewFocus?:number):void;
  setCamera(mode:FootballCameraMode):void;
  turnPractice?(angle:number,absolute?:boolean):void;
  setPracticeZoom?(value:number):void;
  setSelectedTarget(id:number|null):void;
  setPaused(paused:boolean):void;
  setInteractive(enabled:boolean):void;
  resize():void;
  setQuality(quality:FootballGraphicsQuality):void;
  dispose():void;
}
