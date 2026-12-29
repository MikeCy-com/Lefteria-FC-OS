import {practiceScenario,type PracticeFrame,type PracticeAction} from './football-iq-practice.ts';
import type {FilmFrame} from './football-iq-film.ts';
import {createPracticeTake} from './football-iq-take.ts';

export const eventNames={
  pass:'Πάσα',cross:'Σέντρα',shot:'Σουτ',goal:'Γκολ',miss:'Άουτ',receive:'Υποδοχή',
  'first-touch':'Πρώτη επαφή',intercept:'Ανακοπή',switch:'Αλλαγή παίκτη'
};

export function momentsOf(frames:readonly FilmFrame[]){
  return frames.flatMap(({frame,at})=>{
    const action=(frame as PracticeFrame).practice.event;
    return action&&action!=='switch'?[{at,action,label:eventNames[action]}]:[];
  });
}

/** A coach demonstration built with the very same controls, in a fresh
 * local simulation. Never advance the learner's live session to demonstrate. */
export function practiceExample(){
  return practiceDemonstration().frames;
}

export function practiceDemonstration(){
  const pitch=practiceScenario(),take=createPracticeTake(pitch);
  const kicks:Record<number,PracticeAction>={54:'pass',79:'cross',114:'shoot'};
  for(let i=1;i<=145;i++){
    const gait=i<13?'walk':i<26?'jog':i<38?'run':i<53?'sprint':'run';
    const move=i<13?{x:-1,y:-.5}:i<26?{x:.05,y:-1}:i<38?{x:1,y:.3}:
      i<53?{x:.2,y:1}:i<70?{x:1,y:.1}:i<=78?{x:.15,y:1}:i<=107?{x:1,y:.15}:{x:1,y:-1};
    const frame=take.advance({gait,move,close:i<=12||i>=30&&i<=39,action:kicks[i],target:i<65?11:7,
      aim:{x:pitch.width,y:960}});
    if(frame.finished)break;
  }
  return take;
}
