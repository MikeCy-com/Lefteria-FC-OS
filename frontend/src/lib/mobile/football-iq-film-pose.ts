import type {FootballAthlete} from './football-iq-athlete.ts';
import type {PassingScenario} from './football-iq-engine.ts';
import type {FootballCamera} from './football-iq-scene-types.ts';
import {scenarioToWorld} from './football-iq-input.ts';
import {animateFootballRig,focusFootballPlayer} from '../football/player-pose.ts';
import {filmPlant,type FilmFrame} from './football-iq-film.ts';

/** Draw both renderers from the same immutable motion sample. */
export function poseRecordedPlayers(sample:FilmFrame,scenario:PassingScenario,models:Map<number,FootballAthlete>,
  mode:FootballCamera,selectedTarget:number|null,ball:{x:number;y:number;z:number}){
  const {at,frame,poses}=sample;
  for(const [i,pose] of poses.entries()){
    const model=models.get(pose.id)!;
    const position=frame.actors[i].position,p=scenarioToWorld(position,scenario);
    model.group.position.set(p.x,0,p.z);
    model.group.rotation.y=model.angle=pose.angle;
    model.speed=pose.speed;model.moving=pose.speed>.01;
    model.phase=pose.phase;model.pace=pose.pace;model.stride=pose.stride;
    model.lean=pose.lean;model.turn=pose.turn;model.receiveAt=pose.receiveAt;model.kickAt=pose.kickAt;
    const work={...pose.work,strikeFoot:filmPlant(pose,position,at)};
    animateFootballRig(model,at,true,work);
    // Reset the gaze filter so a reverse seek cannot inherit the last view.
    focusFootballPlayer(model,ball,0,false);
    focusFootballPlayer(model,ball,0,true,pose.work.scan);
    model.group.visible=!(mode==='player'&&pose.id===sample.focus);
    model.label.visible=model.group.visible&&(pose.id===selectedTarget||mode!=='touchline'&&pose.id===sample.focus);
    model.pick.position.copy(model.group.position);model.pick.position.y=.91;model.pick.updateMatrixWorld();
  }
}
