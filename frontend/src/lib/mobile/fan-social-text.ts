import {validRosterSlug} from '../public/public-urls.ts';
import {fanCreatorHref,type FanMention} from './fan-social.ts';

const validTag=/^[a-z0-9_α-ωάέήίόύώϊϋΐΰ]{1,64}$/u;
export function topicKey(input:string|null){
  const key=(input??'').trim().replace(/^#/,'').normalize('NFC').toLowerCase().replaceAll('ς','σ');
  return validTag.test(key)?key:null;
}
// Map the canonical public URL reversibly. Never use a roster ID, a participant name or a guessed fixture.
export function matchTopic(slug?:string){
  if(!validRosterSlug(slug))return null;
  return topicKey('match_'+slug.replaceAll('-','_'));
}
export function topicHref(tag:string){
  return '/app?'+new URLSearchParams({tab:'home',channel:'community',view:'tag',tag});
}
export function sharedPostHref(reference:string){
  return '/app?'+new URLSearchParams({tab:'home',channel:'community',shared:reference});
}
export type SocialPart={text:string;href?:string;tag?:string;handle?:string};
/** Preserve whitespace and punctuation. Only the server can turn a handle into a member link. */
export function socialParts(input:string,mentions:FanMention[]=[]){
  const body=input.normalize('NFC'),parts:SocialPart[]=[];
  const tokens=/(?:^|[^A-Za-z0-9_Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰ#])(#([A-Za-z0-9_Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰ]{1,64}))(?![A-Za-z0-9_Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰ])|(?:^|[\s([{,;:!?])(@([A-Za-z0-9][A-Za-z0-9_.-]{1,28}[A-Za-z0-9]))(?![A-Za-z0-9_-]|\.[A-Za-z0-9])/gu;
  let cursor=0;
  for(const match of body.matchAll(tokens)){
    const text=match[1]??match[3],start=(match.index??0)+match[0].length-text.length;
    if(start>cursor)parts.push({text:body.slice(cursor,start)});
    const tag=topicKey(match[2]),handle=match[4]?.toLowerCase();
    const member=handle&&mentions.find(row=>row.handle===handle);
    if(tag)parts.push({text,tag,href:topicHref(text.slice(1))});
    else if(member)parts.push({text,handle,href:fanCreatorHref(member.member_id)});
    else parts.push({text,handle});
    cursor=start+text.length;
  }
  if(cursor<body.length)parts.push({text:body.slice(cursor)});
  return parts;
}
export function captionLimits(body:string){
  const parts=socialParts(body);
  const tags=new Set(parts.flatMap(part=>part.tag?[part.tag]:[]));
  const handles=new Set(parts.flatMap(part=>part.handle?[part.handle]:[]));
  return handles.size>10?'Μπορείς να αναφέρεις έως 10 μέλη.':tags.size>20?'Μπορείς να βάλεις έως 20 hashtag.':'';
}
