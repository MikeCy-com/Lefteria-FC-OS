import {validMemberTrainingSummary} from './academy-training-drills.ts';
export const trainingIntensities=['','low','moderate','high'] as const;
export type TrainingIntensity=typeof trainingIntensities[number];
export type MemberBrief={theme:string;intensity:TrainingIntensity;arrival:string;objective:string;equipment:string;players:string;parents:string};
export const emptyMemberBrief=():MemberBrief=>({theme:'',intensity:'',arrival:'',objective:'',equipment:'',players:'',parents:''});
const clock=/^(?:[01]\d|2[0-3]):[0-5]\d$/;
const intensityLabels={low:'Χαμηλή',moderate:'Μέτρια',high:'Υψηλή'} as const;
export function buildMemberBrief(brief:MemberBrief,startTime:string):string|null{
  if(!trainingIntensities.includes(brief.intensity)||brief.arrival&&(!clock.test(brief.arrival)||!clock.test(startTime.slice(0,5))||brief.arrival>startTime.slice(0,5)))return null;
  const fields:[string,string,number][]=[
    ['Θέμα',brief.theme,120],['Ένταση',brief.intensity?intensityLabels[brief.intensity]:'',20],
    ['Προσέλευση',brief.arrival,5],['Στόχος',brief.objective,240],['Εξοπλισμός',brief.equipment,180],
    ['Για αθλητές',brief.players,240],['Για γονείς',brief.parents,240]
  ];
  if(fields.some(([,value,max])=>typeof value!=='string'||value.length>max||/[\x00-\x1f\x7f-\x9f]/.test(value)))return null;
  const summary=fields.filter(([,value])=>value.trim()).map(([label,value])=>label+': '+value.trim()).join('\n');
  return validMemberTrainingSummary(summary)?summary:null;
}
