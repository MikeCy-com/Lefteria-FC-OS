import {validMatchDate} from '../public/fixture-clock.ts';

export const BOARD_SLUG='canonical-playerx-boards';
export const BOARD_OWNER='lefteria_fc_academy';
export const themes={gold:['#141b22','#ffce46'],lime:['#0e2622','#b6fa61'],white:['#18273f','#f4f8ff']} as const;
export type BoardTheme=keyof typeof themes;
export type BoardEffect='fade'|'slide'|'cut';
export type BoardSlot={key:string;audience:'all_ages';theme:BoardTheme;start:string;end:string};
export type BoardSettings={version:1;active:boolean;seconds:number;effect:BoardEffect;slots:BoardSlot[]};
export type BoardCard={text:string;theme:BoardTheme};
export type BoardFeed={version:1;seconds:number;effect:BoardEffect;cards:BoardCard[];ttl:number};
export const initialBoards=():BoardSettings=>({version:1,active:false,seconds:8,effect:'fade',slots:[]});

const settings=(s:BoardSettings|BoardFeed)=>s?.version===1&&Number.isInteger(s.seconds)&&s.seconds>=4&&s.seconds<=30&&
  ['fade','slide','cut'].includes(s.effect);
const theme=(t:unknown)=>typeof t==='string'&&Object.hasOwn(themes,t);
export function boardSettings(text:string):BoardSettings|null{
  try{
    if(!text||text.length>5000)return null;
    const s:BoardSettings=JSON.parse(text);
    if(!settings(s)||Object.keys(s).length!==5||typeof s.active!=='boolean'||!Array.isArray(s.slots)||
       s.slots.length>8||s.active&&!s.slots.length)return null;
    const keys=new Set<string>();
    for(const slot of s.slots){
      if(!slot||Object.keys(slot).length!==5||slot.audience!=='all_ages'||typeof slot.key!=='string'||
        !/^[0-9a-f]{64}$/.test(slot.key)||keys.has(slot.key)||!theme(slot.theme)||
        typeof slot.start!=='string'||typeof slot.end!=='string'||!validMatchDate(slot.start)||
        !validMatchDate(slot.end)||slot.start<='0001-01-01'||slot.start>slot.end)return null;
      keys.add(slot.key);
    }
    return s;
  }catch{return null;}
}

// Same plain text alphabet as the native LED atlas. No links or markup.
export const safeLabel=(s:unknown):s is string=>typeof s==='string'&&s===s.trim()&&
  /^[A-Za-z0-9À-ÖØ-öø-ÿΆΈΉΊΌΎΏΐ-ώ &'.()!+,-]{1,36}$/u.test(s)&&/[A-Za-z0-9À-ÖØ-öø-ÿΆ-ώ]/u.test(s);
export function validBoardFeed(value:unknown):value is BoardFeed{
  const v=value as BoardFeed;
  return settings(v)&&Number.isInteger(v.ttl)&&v.ttl>0&&v.ttl<=45&&Array.isArray(v.cards)&&v.cards.length<=8&&
    v.cards.every(c=>c&&safeLabel(c.text)&&theme(c.theme));
}
