import type {PassingEvidence,PassingFrame,PassingReplay,PassingScenario,Point} from './football-iq-engine.ts';

export type ReviewLane={target:number;from:Point;to:Point};

// The same pitch coordinates used by the diagram; never relative to a
// player's heading or an assessment of how good the pass would be.
export function reviewLaneDirection({from,to}:ReviewLane):string|null{
  const x=to.x-from.x,y=to.y-from.y;
  if(!Number.isFinite(x)||!Number.isFinite(y)||(x===0&&y===0))return null;
  const horizontal=x<0?'αριστερά':'δεξιά',vertical=y<0?'πάνω':'κάτω';
  if(Math.abs(y)<=Math.abs(x)/2)return horizontal;
  if(Math.abs(x)<=Math.abs(y)/2)return vertical;
  return 'διαγώνια '+vertical+' '+horizontal;
}

export function reviewTimeText(tick:number,last:number):string{
  const seconds=(value:number)=>(value/10).toFixed(1).replace('.',',');
  return seconds(tick)+' από '+seconds(last)+' δευτερόλεπτα';
}

export type PassingReviewMoment={start:number;end:number;selected:ReviewLane;alternatives:ReviewLane[];
  outcome:PassingEvidence['outcome'];title:string;advice:string};

// The evidence is from the deterministic Rule V1 replay in this session.
// A receipt is checked by the caller before this preview can be opened.
// Available lanes describe geometry at the decision tick, not guaranteed outcomes.
export function passingReviewMoments(scenario:PassingScenario,replay:PassingReplay):PassingReviewMoment[]{
  if(!replay.finished||replay.rule_version!==scenario.rule_version)return [];
  const moments:PassingReviewMoment[]=[];
  for(const e of replay.evidence){
    const before:PassingFrame|undefined=replay.frames[e.started_tick-1];
    const after:PassingFrame|undefined=replay.frames[e.ended_tick];
    if(!before||!after||before.tick!==e.started_tick-1||after.tick!==e.ended_tick||
      before.carrier!==e.from||e.ended_tick<e.started_tick)continue;
    const target=before.actors.find(a=>a.id===e.to);
    const origin=before.actors.find(a=>a.id===e.from);
    if(!target||!origin||origin.position.x!==e.origin.x||origin.position.y!==e.origin.y||
      target.position.x!==e.destination.x||target.position.y!==e.destination.y)continue;
    const alternatives:ReviewLane[]=[];
    for(const id of e.other_clear_targets){
      const actor=scenario.actors.find(a=>a.id===id&&a.attacker);
      const position=before.actors.find(a=>a.id===id)?.position;
      if(actor&&position&&id!==e.from&&id!==e.to&&!alternatives.some(a=>a.target===id))
        alternatives.push({target:id,from:{...e.origin},to:{...position}});
    }
    const title=e.outcome==='intercepted'?'Η πάσα ανακόπηκε':'Η πάσα έφτασε στον συμπαίκτη';
    const advice=e.outcome==='intercepted'
      ? alternatives.length?'Κοίτα τις ελεύθερες γραμμές πάσας πριν αποφασίσεις. Ο αντίπαλος μπορεί να αλλάξει θέση.':'Δοκίμασε να μετακινηθείς για να ανοίξεις νέα γωνία πάσας.'
      : e.lane_clear?'Συνέχισε να βρίσκεις χώρο και να υποστηρίζεις τον συμπαίκτη σου.':'Η πάσα έφτασε, αλλά υπήρχε πίεση. Έλεγξε τον χώρο πριν την επόμενη πάσα.';
    moments.push({start:before.tick,end:after.tick,selected:{target:e.to,from:{...e.origin},to:{...e.destination}},
      alternatives,outcome:e.outcome,title,advice});
  }
  return moments;
}
