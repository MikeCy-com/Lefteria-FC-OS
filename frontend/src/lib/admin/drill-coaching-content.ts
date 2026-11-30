import {validDrillAnimation,normalizeAnimation,type DrillAnimation} from './drill-animation.ts';
export const coachingTextKeys=["summary","development_level","intensity","age_bands","topic_tags","setup","equipment","technical_principles","tactical_principles","common_errors","success_criteria","key_points","regressions","progressions","variations","safety","phase","work_rest","pitch_dimensions","pitch_area","image_url","video_url"] as const;
export type CoachingTextKey=typeof coachingTextKeys[number];
export type DrillStep={title:string;difficulty:'beginner'|'intermediate'|'advanced';instructions:string;image_url?:string;video_url?:string};
export type DrillCoachingContent=Partial<Record<CoachingTextKey,string>> & {min_players?:number;max_players?:number;recommended_players?:number;steps?:DrillStep[];animation?:DrillAnimation};
const plain=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);
const text=(v:unknown,max=2000):v is string=>typeof v==='string'&&v.length<=max&&!/[\x00-\x09\x0b-\x1f\x7f-\x9f]/.test(v);
export const validDrillMediaUrl=(v:unknown):boolean=>v===''||(typeof v==='string'&&v.length<=2000&&/^https:\/\/[a-zA-Z0-9.-]+(?:\/|\?|$)/.test(v)&&!/[\s\x00-\x1f]/.test(v));
export function validDrillCoachingContent(v:unknown):v is DrillCoachingContent{
 if(!plain(v)||new TextEncoder().encode(JSON.stringify(v)).length>40000)return false;
 for(const [key,value] of Object.entries(v)){
  if((coachingTextKeys as readonly string[]).includes(key)){
   if(!text(value)||(['image_url','video_url'].includes(key)&&!validDrillMediaUrl(value)))return false;
   if(key==='development_level'&&!['','foundation','youth','intermediate','advanced','performance'].includes(value))return false;
   if(key==='intensity'&&!['','low','medium','high'].includes(value))return false;
  }else if(['min_players','max_players','recommended_players'].includes(key)){
   if(typeof value!=='number'||!Number.isInteger(value)||value<1||value>99)return false;
  }else if(key==='animation'){
   if(!validDrillAnimation(value))return false;
  }else if(key==='steps'){
   if(!Array.isArray(value)||value.length>20||!value.every(step=>plain(step)&&Object.keys(step).every(k=>['title','difficulty','instructions','image_url','video_url'].includes(k))&&text(step.title,180)&&!!step.title.trim()&&text(step.instructions)&&!!step.instructions.trim()&&['beginner','intermediate','advanced'].includes(String(step.difficulty))&&(!Object.hasOwn(step,'image_url')||validDrillMediaUrl(step.image_url))&&(!Object.hasOwn(step,'video_url')||validDrillMediaUrl(step.video_url))))return false;
  }else return false;
 }
 const min=v.min_players as number|undefined,max=v.max_players as number|undefined,rec=v.recommended_players as number|undefined;
 return !(min!==undefined&&max!==undefined&&min>max)&&!(rec!==undefined&&((min!==undefined&&rec<min)||(max!==undefined&&rec>max)));
}
export function normalizeDrillContent(value:DrillCoachingContent):DrillCoachingContent{
 const result:DrillCoachingContent={};
 for(const key of coachingTextKeys){const v=value[key]?.trim();if(v)result[key]=v;}
 for(const key of ['min_players','max_players','recommended_players'] as const){if(value[key]!==undefined)result[key]=value[key];}
 if(value.steps?.length)result.steps=value.steps.map(s=>({title:s.title.trim(),difficulty:s.difficulty,instructions:s.instructions.trim(),...(s.image_url?.trim()?{image_url:s.image_url.trim()}:{}),...(s.video_url?.trim()?{video_url:s.video_url.trim()}:{})}));
 if(value.animation!==undefined)result.animation=normalizeAnimation(value.animation);
 return result;
}
