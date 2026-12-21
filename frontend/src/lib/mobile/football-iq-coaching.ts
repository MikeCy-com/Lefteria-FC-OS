import type {PassingEvidence,PassingReplay,PassingScenario,Point} from './football-iq-engine.ts';

export type FootballCoachingStage='observe'|'choose'|'reflect';
export type FootballCoachingFeedback={
  key:string;tone:'positive'|'encouraging';title:string;explanation:string;nextAction:string;fieldTip:string;
  from:number;receiver:number;outcome:PassingEvidence['outcome'];laneClear:boolean;alternatives:number[];
};
export type FootballCoachingState={
  stage:FootballCoachingStage;inFlight:boolean;feedback:FootballCoachingFeedback|null;
};

// Observation cues, not a second decision engine or a prescribed answer.
export const footballCoachingHints:readonly Readonly<{title:string;text:string}>[]=Object.freeze([
  Object.freeze({title:'Κοίτα πρώτα τον χώρο',text:'Πριν διαλέξεις πάσα, δες πού βρίσκονται οι συμπαίκτες και οι αντίπαλοι.'}),
  Object.freeze({title:'Βρες τη γραμμή πάσας',text:'Φαντάσου τη διαδρομή της μπάλας. Μπορεί κάποιος αντίπαλος να μπει ανάμεσα;'}),
  Object.freeze({title:'Δημιούργησε νέα γωνία',text:'Αν η διαδρομή είναι κλειστή, μετακινήσου λίγο και κοίτα ξανά. Ο χώρος αλλάζει.'})
]);

const samePoint=(a:Point,b:Point)=>Number.isFinite(a.x)&&Number.isFinite(a.y)&&a.x===b.x&&a.y===b.y;

/**
 * Temporary coaching from the existing Rule V1 replay. It never awards points,
 * completes a lesson, chooses the next pass, or confirms a saved result.
 * An open lane describes the decision moment, never a guaranteed reception.
 */
export function footballCoaching(scenario:PassingScenario,replay:PassingReplay):FootballCoachingState{
  const current=replay.frames.at(-1);
  const inFlight=current?.carrier===null;
  const state:FootballCoachingState={stage:current?.tick===0?'observe':'choose',inFlight,feedback:null};
  if(!current||current.tick!==replay.frames.length-1||replay.rule_version!==scenario.rule_version||inFlight)return state;
  // A new flight must not keep praising or explaining a previous decision.
  // Inspect only the newest completed pass; never fall back to stale evidence.
  const evidence=replay.evidence.at(-1);
  if(!evidence||!Number.isInteger(evidence.started_tick)||!Number.isInteger(evidence.ended_tick)||
    evidence.started_tick<1||evidence.ended_tick<evidence.started_tick||evidence.ended_tick>current.tick||
    typeof evidence.lane_clear!=='boolean'||!Array.isArray(evidence.other_clear_targets))return state;
  const before=replay.frames[evidence.started_tick-1],after=replay.frames[evidence.ended_tick];
  const origin=before?.actors.find(actor=>actor.id===evidence.from);
  const receiver=before?.actors.find(actor=>actor.id===evidence.to);
  if(!before||!after||before.tick!==evidence.started_tick-1||after.tick!==evidence.ended_tick||
    before.carrier!==evidence.from||evidence.from===evidence.to||!origin||!receiver||
    !scenario.actors.some(actor=>actor.attacker&&actor.id===evidence.from)||
    !scenario.actors.some(actor=>actor.attacker&&actor.id===evidence.to)||
    !samePoint(origin.position,evidence.origin)||!samePoint(receiver.position,evidence.destination))return state;
  if(evidence.outcome==='received'){
    if(after.carrier!==evidence.to||!samePoint(after.ball,evidence.destination))return state;
  }else if(evidence.outcome==='intercepted'){
    if(!after.finished||!replay.finished||current.tick!==after.tick||
      !scenario.actors.some(actor=>!actor.attacker&&actor.id===after.carrier))return state;
  }else return state;

  const alternatives=[...new Set(evidence.other_clear_targets)].filter(id=>id!==evidence.from&&id!==evidence.to&&
    scenario.actors.some(actor=>actor.attacker&&actor.id===id)&&before.actors.some(actor=>actor.id===id));
  const target='#'+evidence.to;
  const options=alternatives.map(id=>'#'+id).join(', ');
  let title:string,explanation:string,nextAction:string,fieldTip:string;
  if(evidence.outcome==='received'&&evidence.lane_clear){
    title='Η πάσα έφτασε!';
    explanation=`Ο ${target} πήρε την μπάλα. Η γραμμή πάσας ήταν ανοιχτή τη στιγμή της επιλογής σου.`;
    nextAction='Κοίτα ξανά τον χώρο και στήριξε τον συμπαίκτη σου.';
    fieldTip='Μετά την πάσα, κινήσου για να προσφέρεις μια νέα επιλογή στον συμπαίκτη σου.';
  }else if(evidence.outcome==='received'){
    title='Η πάσα έφτασε με πίεση';
    explanation=`Ο ${target} πήρε την μπάλα, αλλά η γραμμή ήταν υπό πίεση τη στιγμή της επιλογής σου.`;
    nextAction='Πριν την επόμενη πάσα, έλεγξε αν υπάρχει πιο καθαρή διαδρομή.';
    fieldTip='Μια ολοκληρωμένη πάσα χρειάζεται και συνέχεια: κοίτα πού μπορείς να βοηθήσεις τώρα.';
  }else if(evidence.lane_clear){
    title='Ο αντίπαλος πρόλαβε την πάσα';
    const defenderBefore=before.actors.find(actor=>actor.id===after.carrier);
    const defenderAfter=after.actors.find(actor=>actor.id===after.carrier);
    const defenderMoved=defenderBefore&&defenderAfter&&!samePoint(defenderBefore.position,defenderAfter.position);
    explanation=`Η γραμμή προς τον ${target} ήταν ανοιχτή όταν επέλεξες, αλλά ${defenderMoved?'ο αντίπαλος μετακινήθηκε και ανέκοψε την μπάλα':'η μπάλα ανακόπηκε πριν φτάσει'}.`;
    nextAction='Παρατήρησε και την κίνηση του αντιπάλου, όχι μόνο τη θέση του.';
    fieldTip='Ο χώρος αλλάζει γρήγορα. Σήκωσε το κεφάλι και κοίτα ξανά πριν παίξεις.';
  }else{
    title='Η πάσα ανακόπηκε';
    explanation=`Η γραμμή προς τον ${target} ήταν κλειστή τη στιγμή της επιλογής σου.`;
    if(alternatives.length)explanation+=` Υπήρχε ανοιχτή γραμμή προς ${options} εκείνη τη στιγμή· αυτό δεν εγγυάται ότι η πάσα θα έφτανε.`;
    else explanation+=' Δεν καταγράφηκε άλλη ανοιχτή γραμμή εκείνη τη στιγμή.';
    nextAction=alternatives.length?'Δες όλες τις επιλογές πριν αποφασίσεις για την πάσα.':'Μετακινήσου για να δημιουργήσεις διαφορετική γωνία πάσας.';
    fieldTip='Πριν πάρεις την μπάλα, κοίτα πού είναι οι συμπαίκτες και οι αντίπαλοί σου.';
  }
  return {stage:'reflect',inFlight:false,feedback:{
    key:`${evidence.started_tick}:${evidence.ended_tick}:${evidence.from}:${evidence.to}`,
    tone:evidence.outcome==='received'&&evidence.lane_clear?'positive':'encouraging',
    title,explanation,nextAction,fieldTip,from:evidence.from,receiver:evidence.to,
    outcome:evidence.outcome,laneClear:evidence.lane_clear,alternatives
  }};
}
