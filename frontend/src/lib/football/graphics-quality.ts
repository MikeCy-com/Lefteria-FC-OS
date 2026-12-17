/** Rendering preferences are local to the device and never enter a football assessment or drill save. */
export type FootballGraphicsQuality='auto'|'economy'|'high';
export const FOOTBALL_GRAPHICS_STORAGE_KEY='lefteria:football:graphics-quality:v1';

export function parseFootballGraphicsQuality(value:unknown):FootballGraphicsQuality{
  return value==='economy'||value==='high'?value:'auto';
}

/** Browser storage may be disabled (private browsing, sandbox, blocked cookies). Fail open to the safe auto preset. */
export function readFootballGraphicsQuality(storage?:Pick<Storage,'getItem'>|null):FootballGraphicsQuality{
  try{
    const target=storage===undefined?(typeof window==='undefined'?null:window.localStorage):storage;
    return parseFootballGraphicsQuality(target?.getItem(FOOTBALL_GRAPHICS_STORAGE_KEY));
  }catch{return 'auto';}
}

export function saveFootballGraphicsQuality(quality:FootballGraphicsQuality,storage?:Pick<Storage,'setItem'>|null):boolean{
  try{
    const target=storage===undefined?(typeof window==='undefined'?null:window.localStorage):storage;
    if(!target)return false;
    target.setItem(FOOTBALL_GRAPHICS_STORAGE_KEY,parseFootballGraphicsQuality(quality));
    return true;
  }catch{return false;}
}
