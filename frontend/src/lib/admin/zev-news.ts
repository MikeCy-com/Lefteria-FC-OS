import type {components} from '../api/schema';
import {createApiClient} from '../api/client.ts';
import {AccessChanged} from './assistant-knowledge.ts';
import {publicSource,type WebResult} from './zev-web.ts';

export type ArticleSource=Pick<components['schemas']['ZevCreation'],'kind'|'title'|'sources'|'body'>;
type Article=components['schemas']['AdminNewsDraftEditable'];
export type NewsOwner='lefteria_fc'|'lefteria_fc_academy';

// Only the shipped public research format can be copied into an unpublished
// draft. The reviewer note stays on the board, outside the article.
export function newsArticle(item:ArticleSource):Article|null{
  const board=item.kind==='improvement'&&/^Article · (?:Lefteria FC OS|PlayerX|FootVers) · .+$/u.test(item.title);
  const interactive=item.kind==='custom'&&/^(?:Website article about|Άρθρο ιστοσελίδας για) .+$/iu.test(item.title);
  if(!(board||interactive)||!item.sources.length||!item.sources.every(s=>publicSource(s)))return null;
  const match=/^([^\n]{1,55})\n(?:Draft|Προσχέδιο) · ([^\n]{1,580})\n(?:Review before use|Έλεγχος πριν από τη χρήση) · ([^\n]{1,130})$/u.exec(item.body);
  if(!match||/[<>\r@]|:\/\/|www\./iu.test(item.body))return null;
  const title=match[1].trim(),content=match[2].trim();
  if(!title||!content||!match[3].trim())return null;
  return {title,content,excerpt:'',category:'Νέα',audience:'both',is_featured:false,image_url:null};
}

export function requestedArticle(title:string,web:WebResult){
  const item={kind:'custom',title,body:web.spoken,sources:web.parts.flatMap(p=>p.url?[p.url]:[])};
  return newsArticle(item)?item:undefined;
}

const pending=new Set<NewsOwner>();
export async function saveNewsArticle(item:ArticleSource,owner:NewsOwner,signal:AbortSignal,isCurrent:()=>boolean){
  const article=newsArticle(item);
  if(!article||!['lefteria_fc','lefteria_fc_academy'].includes(owner))throw Error('Invalid article');
  // Serialize the read and write across tabs without persisting draft text.
  // The server exposes the latest 30 drafts. This cannot exclude concurrent
  // writes from other devices or a match outside that window.
  const active=AbortSignal.any([signal,AbortSignal.timeout(15000)]);
  const save=()=>saveOnce(article,owner,active,isCurrent);
  const locks=globalThis.window?.navigator.locks;
  if(locks)return locks.request('zev-news-'+owner,{mode:'exclusive',signal:active},save);
  if(pending.has(owner))throw Error('Save already in progress');
  pending.add(owner);
  try{return await save();}finally{pending.delete(owner);}
}

async function saveOnce(article:Article,owner:NewsOwner,signal:AbortSignal,isCurrent:()=>boolean){
  const api=createApiClient({baseUrl:location.origin});
  const options={params:{query:{organization_id:owner}},cache:'no-store' as const,credentials:'same-origin' as const,
    redirect:'error' as const,signal};
  const guard=(status?:number)=>{
    options.signal.throwIfAborted();
    if(!isCurrent()||document.hidden||status===401||status===403)throw new AccessChanged();
  };
  guard();
  const prior=await api.GET('/api/admin/website/news-drafts',options);
  guard(prior.response.status);
  if(!prior.response.ok||prior.data?.organization_id!==owner||!Array.isArray(prior.data.drafts))
    throw Error('Could not check existing drafts');
  const same=(d:components['schemas']['AdminNewsDraftDto'])=>d?.organization_id===owner&&d.status==='draft'&&
    /^draft_[0-9a-f]{32}$/.test(d.id)&&Object.entries(article).every(([k,v])=>d.article?.[k as keyof Article]===v);
  if(prior.data.drafts.some(same))return 'existing';
  const saved=await api.POST('/api/admin/website/news-drafts',{...options,body:{article},headers:{'X-Lefteria-Admin':'1'}});
  guard(saved.response.status);
  if(!saved.response.ok||!saved.data||saved.data.version!==1||!same(saved.data))throw Error('Unconfirmed article draft');
  return 'created';
}
