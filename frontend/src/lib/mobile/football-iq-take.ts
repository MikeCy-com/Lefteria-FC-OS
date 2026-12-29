import type {PassingScenario} from './football-iq-engine.ts';
import {createFootballFilm,type FilmFrame} from './football-iq-film.ts';
import {createFootballPractice,practiceScenario,PRACTICE_STEP_MS as step,
  type PracticeInput,type PracticeFrame,type PracticeSnapshot} from './football-iq-practice.ts';

type Checkpoint={
  game:PracticeSnapshot;
  motion:ReturnType<ReturnType<typeof createFootballFilm>['checkpoint']>;
};
const capacity=1+24000/step;

/** One bounded, memory-only recording. Interpolated frames are for viewing.
 * Play resumes only on an actual tick, with its velocities and ball flight. */
export function createPracticeTake(scenario:PassingScenario=practiceScenario(),seed?:Checkpoint){
  const game=createFootballPractice(scenario);
  const film=createFootballFilm(scenario,step,capacity);
  const history=new Map<number,Checkpoint>();
  let current=seed?game.restore(seed.game):game.initial;
  if(seed)film.resume(seed.motion);
  else film.append(current);
  function remember(){
    if(history.size===capacity)history.delete(film.frames[0].at-step);
    history.set(current.tick*step,{game:game.snapshot(),motion:film.checkpoint()});
  }
  remember();
  function advance(input:PracticeInput={}){
    if(!current.finished){
      current=game.step(input);
      film.append(current);
      remember();
    }
    return current;
  }
  function fork(ms:number):PracticeTake|null{
    const saved=history.get(ms);
    if(!saved||saved.game.frame.finished)return null;
    // Clone once here, not on every frame. Neither branch can modify the
    // other's targets, presentation sample, or pressure state.
    return createPracticeTake(scenario,structuredClone(saved));
  }
  return {frames:film.frames,get current(){return current;},advance,fork};
}
export type PracticeTake={
  frames:FilmFrame[];readonly current:PracticeFrame;
  advance:(input?:PracticeInput)=>PracticeFrame;
  fork:(ms:number)=>PracticeTake|null;
};

/** A tap on an event means "let me make this decision". Back up before
 * release, or just enough to direct the next reception. Elsewhere scrubbing
 * takes over at the last complete tick. No guesses before the buffer starts. */
export function decisionPoint(tape:readonly FilmFrame[],at:number,selected:number|null){
  const first=tape[0]?.at,last=tape[tape.length-1]?.at;
  if(!tape.length||!Number.isFinite(at)||at<first||at>last)return null;
  let index=Math.floor((at-first)/step);
  const frame=(i:number)=>tape[i]?.frame as PracticeFrame|undefined;
  const sample=frame(index);
  if(!sample?.practice)return null;
  const event=sample.practice.event;
  const marked=at===selected;
  if(marked&&(event==='first-touch'||event==='receive')){
    // Start in flight. A very short wall pass may allow just one input.
    if(frame(index-1)?.carrier!==null)return null;
    index--;
    for(let i=1;i<6&&frame(index-1)?.carrier===null;i++)index--;
  }else if(sample.finished||sample.carrier===null&&sample.practice.target===null||
           marked&&(event==='shot'||event==='pass'||event==='cross')){
    // A shot in flight cannot be steered after it leaves the foot.
    if(sample.finished)index--;
    while(index>=0&&frame(index)?.carrier===null)index--;
    if(index<0)return null;
    const owner=frame(index)?.carrier;
    for(let i=0;i<4&&index>0&&frame(index-1)?.carrier===owner;i++)index--;
  }
  return tape[index]?.at??null;
}
