import {createFootballPractice,practiceScenario,PRACTICE_STEP_MS,type PracticeFrame,type PracticeAction} from './football-iq-practice.ts';
import {createFootballFilm,type FilmFrame} from './football-iq-film.ts';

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
  const pitch=practiceScenario(),game=createFootballPractice(pitch);
  const take=createFootballFilm(pitch,PRACTICE_STEP_MS);
  take.append(game.initial);
  const kicks:Record<number,PracticeAction>={54:'pass',79:'cross',114:'shoot'};
  for(let i=1;i<=145;i++){
    const gait=i<13?'walk':i<26?'jog':i<38?'run':i<53?'sprint':'run';
    const move=i<13?{x:-1,y:-.5}:i<26?{x:.05,y:-1}:i<38?{x:1,y:.3}:
      i<53?{x:.2,y:1}:i<70?{x:1,y:.1}:i<=78?{x:.15,y:1}:i<=107?{x:1,y:.15}:{x:1,y:-1};
    const frame=game.step({gait,move,close:i<=12||i>=30&&i<=39,action:kicks[i],target:i<65?11:7,
      aim:{x:pitch.width,y:960}});
    take.append(frame);
    if(frame.finished)break;
  }
  return take.frames;
}
