import type {components} from '../api/schema';
import {validKnowledgeCommand,type KnowledgeCommand} from './zev-brain.ts';

type WebAnswer=components['schemas']['ZevWebAnswer'];
type Part={text:string;url?:string};
export type WebResult={parts:Part[];spoken:string;date:string;draft?:KnowledgeCommand;el:boolean};

// Only a direct request opens a public preview. Never infer consent from chat history.
export function webIntent(input:string){
  const match=input.trim().match(/^(?:(?:hey |ok )?(?:zev|ζεβ|ζευ|ζεφ)[ ,:]+)?(?:(?:can|could|will) you )?(?:please )?(?:search (?:online|(?:the )?(?:web|internet))|(?:research|look up) (?:online|on (?:the )?(?:web|internet))|find (?:information|sources) (?:online|on (?:the )?(?:web|internet))|web search|look it up online|learn (?:online|from (?:the )?(?:internet|web))|(?:ψ[αά]ξε|κ[αά]νε [εέ]ρευνα) (?:online|στο (?:διαδ[ιί]κτυο|[ιί]ντερνετ))|μ[αά]θε απ[οό] το (?:διαδ[ιί]κτυο|[ιί]ντερνετ))(?:[ ,:]+(?:(?:for|about|για) )?(.*))?$/iu);
  return match?(match[1]??'').trim():null;
}

export function publicSource(value:unknown){
  if(typeof value!=='string'||value.length>1000||!value.startsWith('https://')||/[\s\\@\p{Cc}]/u.test(value))return null;
  try{
    const url=new URL(value);
    if(url.protocol!=='https:'||url.port||url.username||url.password||!url.hostname.includes('.')||
      /(?:\.\d+|\.|\.localhost|\.local|\.internal|\.test|\.invalid|\.home|\.lan|\.arpa)$/i.test(url.hostname))return null;
    return url;
  }catch{return null;}
}

function librarySource(url:URL){
  // The library requires a durable HTTPS location. Keep semantic queries intact on screen.
  const source=new URL(url);
  source.hash='';
  for(const key of [...source.searchParams.keys()])if(/^utm_/i.test(key))source.searchParams.delete(key);
  return !source.search&&source.href.length<=500?source.href:null;
}

export function webResult(answer:WebAnswer,requestId:string,question:string,el:boolean):WebResult|null{
  if(answer.request_id!==requestId||typeof answer.searched_at!=='string'||!Number.isFinite(Date.parse(answer.searched_at))||
    typeof answer.text!=='string'||answer.text.length>3000||!Array.isArray(answer.citations)||
    !answer.citations.length||answer.citations.length>12)return null;
  let previous=0;
  const parts:Part[]=[],sources=new Set<string>();
  for(const link of answer.citations){
    const url=publicSource(link?.url);
    if(!url||typeof link.start!=='number'||typeof link.end!=='number'||!Number.isSafeInteger(link.start)||
      !Number.isSafeInteger(link.end)||link.start<previous||link.end<=link.start||link.end>answer.text.length)return null;
    parts.push({text:answer.text.slice(previous,link.start)},{text:url.hostname,url:url.href});
    const source=librarySource(url);
    if(source)sources.add(source);
    previous=link.end;
  }
  parts.push({text:answer.text.slice(previous)});
  const spoken=parts.filter(p=>!p.url).map(p=>p.text).join('').replace(/ +([.,;])/gu,'$1').trim();
  if(!spoken)return null;
  const searched=new Date(answer.searched_at);
  const date=searched.toISOString().slice(0,10);
  const expires=new Date(searched.getTime()+30*86400000).toISOString().slice(0,10);
  const [source,...others]=sources;
  const references=others.length?'\n'+others.join('\n'):'';
  const draft={id:requestId,expected_revision:0,scope:'general',kind:'research',state:'draft',
    source_url:source,title:Array.from(question).slice(0,90).join('').trim(),
    body:spoken+'\n'+(el?'Έρευνα ιστού':'Web search')+' · '+date+references,expires_on:expires};
  return {parts,spoken,date,el,draft:source&&validKnowledgeCommand(draft)?draft:undefined};
}
