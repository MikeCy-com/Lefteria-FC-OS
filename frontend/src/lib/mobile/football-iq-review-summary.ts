import type {PassingReplay,PassingScenario} from './football-iq-engine.ts';
import {passingReviewMoments} from './football-iq-review.ts';

export type ReviewSpeed=0.25|0.5|1;
export function replayIntervalMs(speed:ReviewSpeed):number{
  return speed===0.25?400:speed===1?100:200;
}
export type PassingReviewSummary={completed:number;received:number;intercepted:number;openLanes:number};

/** Descriptive counts of completed local replay evidence, not real technique,
 * an assessment, a score, a grade or a completion authority. Fail closed on
 * incomplete/mismatched evidence. No extra engine or persisted data. */
export function passingReviewSummary(scenario:PassingScenario,replay:PassingReplay):PassingReviewSummary|null{
  const last=replay.frames.at(-1);
  if(!replay.finished||!last?.finished||last.tick!==replay.frames.length-1||replay.rule_version!==scenario.rule_version)return null;
  let received=0,intercepted=0,openLanes=0,previousEnd=0;
  if(!replay.evidence.every(e=>Array.isArray(e.other_clear_targets)))return null;
  const moments=passingReviewMoments(scenario,replay);
  if(moments.length!==replay.evidence.length)return null;
  for(const [index,e] of replay.evidence.entries()){
    if(!Number.isInteger(e.started_tick)||!Number.isInteger(e.ended_tick)||
      e.started_tick<=previousEnd||e.ended_tick<e.started_tick||e.ended_tick>last.tick||
      typeof e.lane_clear!=='boolean'||e.from===e.to||
      !scenario.actors.some(a=>a.attacker&&a.id===e.from)||!scenario.actors.some(a=>a.attacker&&a.id===e.to)||
      moments[index].start!==e.started_tick-1||moments[index].end!==e.ended_tick)return null;
    const after=replay.frames[e.ended_tick];
    if(e.outcome==='received'&&after.carrier===e.to&&after.ball.x===e.destination.x&&after.ball.y===e.destination.y)received++;
    else if(e.outcome==='intercepted'&&after.finished&&e.ended_tick===last.tick&&scenario.actors.some(a=>!a.attacker&&a.id===after.carrier))intercepted++;
    else return null;
    if(e.lane_clear)openLanes++;
    previousEnd=e.ended_tick;
  }
  return {completed:received+intercepted,received,intercepted,openLanes};
}

/** Camera anchor only: reverse seeks into a ball flight must use that moment's
 * last attacking carrier, not the most recently viewed frame. No frame mutation. */
export function passingReviewFocus(scenario:PassingScenario,replay:PassingReplay,tick:number):number|null{
  if(replay.rule_version!==scenario.rule_version||!Number.isInteger(tick)||tick<0||tick>=replay.frames.length)return null;
  for(let i=tick;i>=0;i--){
    const frame=replay.frames[i];if(!frame||frame.tick!==i)return null;
    if(frame.carrier!==null&&scenario.actors.some(a=>a.attacker&&a.id===frame.carrier))return frame.carrier;
  }
  return null;
}
