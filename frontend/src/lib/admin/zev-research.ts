import type {components} from '../api/schema';
type S=components['schemas'];
export type ResearchCommand=S['ZevResearchCommand'];
export type ResearchArticle=Omit<S['ZevResearchArticle'],'year'>&{year:number|null};
export type ResearchSearch=Omit<S['ZevResearchSearch'],'hit_count'|'articles'>&{hit_count:number|null;articles:ResearchArticle[]};
export type ResearchBoard={enabled:boolean;total:number;searches:ResearchSearch[]};
export type ResearchImport=S['ZevResearchImport'];

export const researchTopics={
  youth_training:'Αναπτυξιακό ποδόσφαιρο & προπόνηση',
  decision_making:'Λήψη αποφάσεων & ποδοσφαιρική νοημοσύνη',
  injury_prevention:'Πρόληψη τραυματισμών',
  motivation:'Κίνητρα & αυτοπεποίθηση',
  goalkeeping:'Προπόνηση τερματοφυλάκων'
} as const;
export type ResearchTopic=keyof typeof researchTopics;
export const researchStates={reserved:'Χωρίς επιβεβαιωμένο αποτέλεσμα',completed:'Ολοκληρώθηκε',failed:'Αποτυχία αναζήτησης'} as const;
const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const id=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const time=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v));
const pmid=(v:unknown):v is string=>typeof v==='string'&&/^[1-9][0-9]{0,9}$/.test(v);
const text=(v:unknown,max:number):v is string=>typeof v==='string'&&v.length>0&&v.length<=max&&v.trim()===v&&
  !/[\u0000-\u001f\u007f-\u009f\ud800-\udfff]/u.test(v);
export function researchSource(value:unknown):string|null{
  return pmid(value)?'https://europepmc.org/article/MED/'+value:null;
}
export function researchSearch(v:unknown):ResearchSearch|null{
  if(!rec(v,['id','topic','state','requested_at','finished_at','hit_count','articles'])||
    !id(v.id)||typeof v.topic!=='string'||!Object.hasOwn(researchTopics,v.topic)||
    typeof v.state!=='string'||!Object.hasOwn(researchStates,v.state)||!time(v.requested_at)||
    !Array.isArray(v.articles)||v.articles.length>5)return null;
  if(v.state==='reserved'){
    return v.finished_at===null&&v.hit_count===null&&!v.articles.length?v as unknown as ResearchSearch:null;
  }
  if(!time(v.finished_at)||Date.parse(v.finished_at)<Date.parse(v.requested_at))return null;
  if(v.state==='failed')return v.hit_count===null&&!v.articles.length?v as unknown as ResearchSearch:null;
  if(!number(v.hit_count,0,2147483647)||v.articles.length>v.hit_count)return null;
  const seen=new Set<string>();
  for(const a of v.articles){
    if(!rec(a,['pmid','title','journal','year'])||!pmid(a.pmid)||seen.has(a.pmid)||!text(a.title,300)||
      !(a.journal===null||text(a.journal,150))||!(a.year===null||number(a.year,1900,2100)))return null;
    seen.add(a.pmid);
  }
  return v as unknown as ResearchSearch;
}
export function researchBoard(v:unknown):ResearchBoard|null{
  if(!rec(v,['enabled','total','searches'])||typeof v.enabled!=='boolean'||!number(v.total,0,2000)||
    !Array.isArray(v.searches)||v.searches.length!==Math.min(v.total,20))return null;
  const searches=v.searches.map(researchSearch);
  return searches.every(s=>s!==null)&&new Set(searches.map(s=>s?.id)).size===searches.length?v as unknown as ResearchBoard:null;
}
export function researchImport(v:unknown,expected:string):ResearchImport|null{
  return rec(v,['knowledge_id','pmid','created'])&&id(v.knowledge_id)&&pmid(v.pmid)&&v.pmid===expected&&
    typeof v.created==='boolean'?v as unknown as ResearchImport:null;
}
