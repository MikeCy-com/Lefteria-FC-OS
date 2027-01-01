import type {components} from '../api/schema';
import type {WebAdminSession} from './controller.ts';
import type {AdminOrganizationId} from './admin-organization.ts';
import {AccessChanged,type AssistantReply} from './assistant-knowledge.ts';
import {canOpenZev} from './zev-access.ts';
import {webIntent} from './zev-web.ts';

export type PlayerLookupRequest={el:boolean;search:string;owner?:AdminOrganizationId};
type Page=components['schemas']['AdminRosterPlayersPageDto'];
const academy='lefteria_fc_academy',team='lefteria_fc';
const limit=3;
const fold=(s:string)=>s.normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().replace(/ς/g,'σ');
const validName=(s:unknown):s is string=>typeof s==='string'&&s.length<=100&&
  /^\p{L}[\p{L}\p{M}]*(?:[ ’'-]\p{L}[\p{L}\p{M}]*)*$/u.test(s)&&
  (s.match(/\p{L}/gu)?.length??0)>=2&&s.split(' ').length<=6;

// Keep a recognized but incomplete private request here. An empty search
// means "ask for a name" and must never reach the roster or a model.
export function playerLookupRequest(input:string):PlayerLookupRequest|null{
  if(webIntent(input)!==null)return null;
  const prompt=input.normalize('NFC').trim().replace(/[?!;.:,;]+$/u,'').replace(/\s+/gu,' ')
    .replace(/^(?:(?:hey|ok) )?(?:zev|ζεβ|ζευ|ζεφ)[ ,:]+/iu,'')
    .replace(/^(?:please|παρακαλ[ωώ])[ ,:]+/iu,'');
  const en=/^(?:(?:can|could|will|would) you )?(?:please )?(?:find(?: me)?|look up|search(?: for)?|show(?: me)? (?:the )?player|player search)(?=[ ,:]|$)/iu;
  const gr=/^(?:μπορε[ιί]ς να (?:μου )?)?(?:βρ[εέ]ς|βρε[ιί]ς|ψ[αά]ξε|ψ[αά]ξεις|δε[ιί]ξε(?: μου)? (?:τον |την )?πα[ιί]κτη)(?: μου)?(?=[ ,:]|$)/iu;
  const lead=prompt.match(en)??prompt.match(gr);
  if(!lead)return null;
  const el=/\p{Script=Greek}/u.test(lead[0]);
  const clarify={el,search:''};
  let name=prompt.slice(lead[0].length).replace(/^[ ,:]+/u,'').replace(/[, ]+(?:please|παρακαλ[ωώ])$/iu,'')
    .replace(/^(?:the|a|an|για|τον|την|τη|το)(?: |$)/iu,'').replace(/^(?:τον|την|τη) /iu,'');
  // Keep the existing public research, schedule and finance intents available.
  if(/^(?:sources?|information|drills?|training|sessions?|games?|lessons?|matches|tasks?|reports?|debtors?|payments?|fees|πηγεσ|πληροφοριεσ|ασκησεισ|προπονηση|αγωνα|οφειλετεσ|χρεωσεισ|αναφορα)(?: |$)/u.test(fold(name)))return null;
  const prefix=name.match(/^(academy|first team|πρ[ωώ]τη[ς]? ομ[αά]δα[ς]?|ακαδημ[ιί]α[ς]?) /iu);
  if(prefix)name=name.slice(prefix[0].length);
  name=name.replace(/^(?:player|πα[ιί]κτη|πα[ιί]κτρια|ποδοσφαιριστ[ηή])(?:[ ,:]+|$)/iu,'')
    .replace(/^(?:named|called|με [οό]νομα)(?: |$)/iu,'');
  const suffix=name.match(/ (?:in|on|from|στην?|της|απ[οό] την?) (?:the )?(academy|first team|ακαδημ[ιί]α[ς]?|πρ[ωώ]τη[ς]? ομ[αά]δα[ς]?)$/iu);
  if(suffix)name=name.slice(0,-suffix[0].length);
  if(prefix&&suffix||/[\p{Cc}\p{Cf}]/u.test(input)||!validName(name)||
    /(?:^| )(?:me|player|players|all|everyone|both|and|or|in|from|the|please|academy|team|μου|τον|την|ολουσ|παικτη|παικτεσ|και|η|στην?|ακαδημια|ομαδα)(?: |$)/u.test(fold(name)))return clarify;
  const owner=prefix?.[1]??suffix?.[1];
  if(!owner)return {el,search:name};
  return {el,search:name,owner:/^(?:academy|ακαδημια)/u.test(fold(owner))?academy:team};
}

const exact=(v:unknown,keys:string[])=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const id=(v:unknown)=>typeof v==='string'&&v.length>0&&v.length<=128&&v===v.trim()&&
  !/[\p{Cc}\p{Cf}\\/]/u.test(v)&&v!=='.'&&v!=='..';
function roster(raw:unknown,owner:AdminOrganizationId,search:string){
  const page=raw as Page;
  if(!exact(page,['organization_id','ready','offset','limit','total','players'])||page.organization_id!==owner||
    page.ready!==true||page.offset!==0||page.limit!==limit||typeof page.total!=='number'||
    !Number.isSafeInteger(page.total)||page.total<0||page.total>25000||!Array.isArray(page.players)||
    page.players.length!==Math.min(limit,page.total))throw Error('Invalid roster');
  const seen=new Set<string>();
  const matches=[];
  for(const p of page.players){
    if(!exact(p,['id','name','team_id','academy_group_ids'])||!id(p.id)||seen.has(p.id)||
      typeof p.name!=='string'||p.name.length>200||!/^\p{L}[\p{L}\p{M} .’'-]*$/u.test(p.name)||
      !Array.isArray(p.academy_group_ids)||p.academy_group_ids.length>150||!p.academy_group_ids.every(id)||
      (owner===academy?p.team_id!==null:p.academy_group_ids.length>0||p.team_id!==null&&!id(p.team_id)))
      throw Error('Invalid player');
    seen.add(p.id);
    // The existing directory also matches identifiers. A match on an opaque
    // identifier alone does not establish a name match.
    if(fold(p.name).includes(fold(search)))matches.push({owner,id:p.id,name:p.name});
  }
  return {matches,more:page.total>limit};
}

export async function lookupPlayers(request:PlayerLookupRequest,user:WebAdminSession['user'],signal:AbortSignal,
  isCurrent:()=>boolean):Promise<AssistantReply>{
  const {el,search,owner}=request;
  const actor=user?.id;
  const hidden=new AbortController();
  const cancel=()=>{if(document.hidden)hidden.abort();};
  const active=AbortSignal.any([signal,hidden.signal,AbortSignal.timeout(20000)]);
  function guard(){
    cancel();
    active.throwIfAborted();
    if(!actor||user.id!==actor||!canOpenZev(user)||isCurrent()!==true)throw new AccessChanged();
  }
  guard();
  if(!validName(search)||owner!==undefined&&owner!==academy&&owner!==team)
    return {text:el?'Πες μου το όνομα του παίκτη που ψάχνεις.':'Please tell me the name of the player to find.'};
  const owners:AdminOrganizationId[]=owner?[owner]:[academy,team];
  async function read(organization_id:AdminOrganizationId){
    guard();
    try{
      // This private search operation is excluded from OpenAPI. Use the same
      // admin guard as the roster panel and the server's snake_case JSON body.
      const response=await fetch('/api/admin/football/players/search',{
        method:'POST',credentials:'same-origin',mode:'same-origin',redirect:'error',cache:'no-store',
        signal:active,headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({organization_id,offset:0,limit,search,exact_group_id:null,filter_group_id:null})
      });
      guard();
      if(response.status===401||response.status===403)throw new AccessChanged();
      if(response.status!==200||response.redirected)throw Error('Unconfirmed roster');
      const page:unknown=await response.json();
      guard();
      return roster(page,organization_id,search);
    }catch(error){
      guard();
      if(error instanceof AccessChanged)throw error;
      // Allow the other owner to report a denial even if this read failed.
      return null;
    }
  }
  document.addEventListener('visibilitychange',cancel);
  let pages;
  try{
    pages=await Promise.all(owners.map(read));
    guard();
  }finally{
    document.removeEventListener('visibilitychange',cancel);
    hidden.abort();
  }
  const results=pages.filter(page=>page!==null);
  if(results.length!==owners.length)return {text:el?'Δεν μπόρεσα να ελέγξω τη λίστα παικτών. Δοκίμασε ξανά.':
    'I couldn’t verify the player list. Please try again.'};
  const matches=results.flatMap(r=>r.matches);
  if(results.some(r=>r.more)||matches.length>1)return {text:el?
    'Χρειάζομαι πιο συγκεκριμένα στοιχεία. Δοκίμασε «Βρες» με ονοματεπώνυμο και ομάδα.':
    'Please narrow the search. Try “Find” with the full name and either the academy or first team.'};
  const player=matches[0];
  if(!player)return {text:el?'Δεν βρήκα αυτό το όνομα στους ενεργούς παίκτες που μπορείς να δεις.':
    'I found no name match among the active players you can access.'};
  // Only the private on-screen link contains the display name. Spoken text
  // has no name or identifier, and the URL never contains the search term.
  const youth=player.owner===academy;
  const params=new URLSearchParams({organization_id:player.owner,view:'players'});
  if(youth)params.set('player_id',player.id);
  const label=youth?(el?'Ακαδημία · Player 360':'Academy · Player 360'):(el?'Παίκτες πρώτης ομάδας':'First team roster');
  return {text:el?'Βρήκα μία αντιστοιχία στους ενεργούς παίκτες.':'I found one matching active player.',
    links:[{id:'player-lookup',name:player.name+' · '+label,href:'/admin/groups?'+params}]};
}
