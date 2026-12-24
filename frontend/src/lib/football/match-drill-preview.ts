import {validDrillAnimation,type DrillAnimation,type Position} from '../admin/drill-animation.ts';
import {mappedPitchEvent,type PitchMappingDraft} from './match-pitch-mapping.ts';
import type {Point} from './match-analysis.ts';

export type MappedDrillObject='ball'|'player';
const position=(point:Point):Position=>({x:Math.round(point.x*100),y:Math.round(point.y*100)});

/** A local illustrative draft in the canonical existing drill-animation format.
 * Object and time are explicitly chosen by staff, never inferred from footage.
 * This is not a measured movement, a saved drill, or a Football IQ assessment. */
export function mappedDrillPreview(draft:PitchMappingDraft,object:MappedDrillObject,seconds:number):DrillAnimation|null{
  if((object!=='ball'&&object!=='player')||!Number.isInteger(seconds)||seconds<1||seconds>10)return null;
  const event=mappedPitchEvent(draft);
  if(!event?.target)return null;
  const start=position(event.origin),end=position(event.target);
  if(start.x===end.x&&start.y===end.y)return null;
  const animation:DrillAnimation={version:1,objects:[object],frames:[{seconds,positions:[start]},{seconds:1,positions:[end]}]};
  return validDrillAnimation(animation)?animation:null;
}
