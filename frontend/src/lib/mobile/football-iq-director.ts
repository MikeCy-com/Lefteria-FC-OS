import type {FootballCamera} from './football-iq-scene-types.ts';
import type {momentsOf} from './football-iq-rehearsal.ts';

type Moment=ReturnType<typeof momentsOf>[number];
type Direction={camera:FootballCamera;speed:number;label:string};
const smooth=(t:number)=>{const u=Math.max(0,Math.min(1,t));return u*u*(3-2*u);};
export const isKick=(e:Moment)=>e.action==='pass'||e.action==='cross'||e.action==='shot';

/** Every camera cut and speed ramp is a function of recorded match time.
 * The same time has the same result after a backward scrub, loop or pause.
 * Keep related contacts together to avoid a fast cut between two touches. */
export function directReplay(events:readonly Moment[],at:number):Direction{
  let speed=1,camera:FootballCamera='broadcast',label='';
  let lastKick:Moment|undefined;
  const opening=events.find(isKick);
  if(opening&&at<=opening.at&&opening.at-at>470&&opening.at-at<2100)camera='follow';
  for(const event of events){
    const age=at-event.at,kind=event.action;
    if(age< -520)break;
    const kick=isKick(event);
    const shot=kind==='shot';
    const finish=kind==='goal'||kind==='miss'||kind==='intercept';
    if(kick&&age>=0)lastKick=event;
    if(age>=0&&age<500)label=event.label;
    if(finish){
      if(kind!=='intercept'&&lastKick?.action==='shot'&&age>=-120&&at-lastKick.at>=95)camera='goal';
      continue;
    }
    const floor=shot?.15:kick?.25:.31;
    const window=smooth((age+(kick?395:240))/(kick?310:175))*smooth(((shot?470:330)-age)/(shot?320:230));
    speed=Math.min(speed,1-(1-floor)*window);
    if(kick){
      // Skip a broadcast flash between two closely spaced touches.
      const linked=kind==='pass'&&age>=245&&age<570&&events.some(next=>
        next.at>event.at&&next.at-event.at<805&&(next.action==='receive'||next.action==='first-touch'));
      if(age>=-470&&(age<(shot?145:245)||linked))camera='touchline';
      else if(age>0)camera=shot?'goal':kind==='cross'?'broadcast':'follow';
    }else if(age>=-245&&age<365){
      camera='touchline';
    }
  }
  if(lastKick&&at-lastKick.at>1300&&!events.some(e=>Math.abs(e.at-at)<490))camera='broadcast';
  return {speed,camera,label};
}

export function adjacentSample(at:number,first:number,end:number,interval:number,direction:1|-1){
  const n=(at-first)/interval;
  const index=direction===1?Math.floor(n+1e-8)+1:Math.ceil(n-1e-8)-1;
  return Math.max(first,Math.min(end,first+index*interval));
}

/** Repeat just the selected contact, retaining its approach and follow-through. */
export function contactWindow(time:number,first:number,end:number){
  return {from:Math.max(first,time-740),to:Math.min(end,time+680)};
}
