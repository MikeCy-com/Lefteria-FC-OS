import type {AnalysisEvent,EventKind,Point,Quality} from './match-analysis.ts';
import {mappedPitchEvent,type PitchMappingDraft} from './match-pitch-mapping.ts';

/** Common physical-pitch reference chosen by the analyst, not automatically
 * inferred camera orientation or direction of play. A rotated map is 180°,
 * not a mirror; if neither applies, leave the event unconfirmed. */
export type PitchOrientation='reference'|'rotated';
export type MappedEvent={id:number;timeMs:number;kind:EventKind;quality:Quality;origin:Point;target:Point|null};
export const pitchGridColumns=6,pitchGridRows=4;
export type PitchCell={column:number;row:number;count:number};
const rotate=(point:Point,orientation:PitchOrientation):Point=>orientation==='rotated'?{x:1-point.x,y:1-point.y}:{...point};
const bin=(value:number,count:number)=>Math.min(count-1,Math.max(0,Math.floor(value*count)));

/** Counts selected manual tags only. No time-on-pitch, tracking, player IDs,
 * pass completion, physical distance, automatic calibration, or official score. */
export function mappedEventOverview(events:readonly AnalysisEvent[],
  drafts:Readonly<Partial<Record<number,PitchMappingDraft>>>,
  orientations:Readonly<Partial<Record<number,PitchOrientation>>>){
  const mapped:MappedEvent[]=[],seen=new Set<number>();
  let total=0,unmapped=0,unconfirmed=0;
  const cells:PitchCell[]=Array.from({length:pitchGridColumns*pitchGridRows},(_,i)=>({column:i%pitchGridColumns,row:Math.floor(i/pitchGridColumns),count:0}));
  for(const event of events){
    if(seen.has(event.id))continue;
    seen.add(event.id);total++;
    const draft=drafts[event.id],points=draft?mappedPitchEvent(draft):null;
    if(!points){unmapped++;continue;}
    const orientation=orientations[event.id];
    if(orientation!=='reference'&&orientation!=='rotated'){unconfirmed++;continue;}
    const origin=rotate(points.origin,orientation),target=points.target?rotate(points.target,orientation):null;
    mapped.push({id:event.id,timeMs:event.timeMs,kind:event.kind,quality:event.quality,origin,target});
    cells[bin(origin.y,pitchGridRows)*pitchGridColumns+bin(origin.x,pitchGridColumns)].count++;
  }
  const vectors=mapped.filter(e=>(e.kind==='pass'||e.kind==='shot')&&e.target!==null&&
    Math.hypot(e.target.x-e.origin.x,e.target.y-e.origin.y)>1e-8);
  return {total,mapped,unmapped,unconfirmed,cells,vectors,maximum:Math.max(0,...cells.map(c=>c.count))};
}
