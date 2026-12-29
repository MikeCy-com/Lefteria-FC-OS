import {eventNames} from '../mobile/football-iq-rehearsal.ts';

type Action=keyof typeof eventNames;
export type PracticeNotice={at:number;label:string;read:boolean};

// This inbox belongs to one take. Use absolute recording time, since the
// oldest frame advances and a replay fork can start halfway into a move.
export function updateNotices(previous:PracticeNotice[],first:number,at:number,event:Action|null|undefined){
  const retained=previous.length&&previous[previous.length-1].at<first?
    previous.filter(item=>item.at>=first):previous;
  if(!event||event==='switch'||at<=first||at<=(retained[0]?.at??-1))return retained;
  return [{at,label:eventNames[event],read:false},...retained].slice(0,12);
}

export function readNotices(items:PracticeNotice[],at?:number){
  return items.map(item=>at===undefined||item.at===at?{...item,read:true}:item);
}
