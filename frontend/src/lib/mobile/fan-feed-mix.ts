import type {components} from '../api/schema';
import type {PublicOrganization} from '../public/types.ts';

type Contract = components['schemas']['FanFeedRules'];
export type MixRules = {[K in keyof Contract]: K extends 'ads_enabled' ? boolean : number};
export const channels = ['reels','stories','photos','events','products','fixtures','polls'] as const;
export type Channel = typeof channels[number];
export type MixPolicy = {asOf:number; scopes:Record<PublicOrganization,MixRules>};
export type MixSession = {seed:number; policy:MixPolicy|null};
export const owners = ['lefteria_fc','lefteria_fc_academy'] as const;

export function readRules(input:unknown):MixRules {
  if(!input||typeof input!=='object') throw Error('Invalid mix');
  const obj=input as Record<string,unknown>;
  const fields=[...channels,'freshness','variety','club_share','ad_gap'] as const;
  if(Object.keys(obj).length!==fields.length+1||typeof obj.ads_enabled!=='boolean')throw Error('Incomplete rules');
  for(const key of fields){
    const value=obj[key];
    if(typeof value!=='number'||!Number.isInteger(value)||value<(key==='ad_gap'?3:0)||value>(key==='ad_gap'?20:10))
      throw Error('Invalid weight');
  }
  return input as MixRules;
}

/** Decode the public projection on the server. No defaults from the editor or another owner. */
export function readMixPage(page:components['schemas']['FanMixPage']):MixPolicy {
  const asOf=Date.parse(page.server_time),defaults=readRules(page.defaults);
  if(!Number.isFinite(asOf)||!Array.isArray(page.items)||page.items.length>2)throw Error('Invalid policy');
  const scopes={lefteria_fc:defaults,lefteria_fc_academy:defaults};
  const seen=new Set<string>();
  for(const row of page.items){
    const owner=row.organization_id;
    if((owner!=='lefteria_fc'&&owner!=='lefteria_fc_academy')||seen.has(owner)||
      typeof row.revision!=='number'||!Number.isSafeInteger(row.revision)||row.revision<1)throw Error('Invalid scope');
    scopes[owner]=readRules(row.rules);
    seen.add(owner);
  }
  return {asOf,scopes};
}

// Disposable visit entropy. No account, device, engagement or history enters the seed.
export function freshMix(policy:MixPolicy|null):MixSession {
  return {seed:Math.floor(Math.random()*4294967296),policy};
}
export function noise(seed:number,key:string){
  let hash=seed^0x811c9dc5;
  for(let i=0;i<key.length;i++)hash=Math.imul(hash^key.charCodeAt(i),16777619);
  hash=Math.imul(hash^(hash>>>16),0x7feb352d);
  hash=Math.imul(hash^(hash>>>15),0x846ca68b);
  return ((hash^(hash>>>16))>>>0)/4294967296;
}

export type MixEntry<T> = {
  key:string; value:T; owner:PublicOrganization|'fans'; author:string; channel:Channel|'text';
  format:'video'|'photo'|'text'|'interactive'|'shop'; timestamp?:number; live?:boolean;
};
type Candidate<T> = MixEntry<T> & {quality:number; variety:number};
type Pool<T> = {id:string; owner:string; weight:number; share:number; credit:number; items:Candidate<T>[]; head:number};

// A missed policy read keeps personal posts and ordinary editorial material usable.
// Products and paid placements need confirmed eligibility. No guest or member data crosses scopes.
const fallback:MixRules={reels:5,stories:5,photos:5,events:5,products:0,fixtures:5,polls:3,
  freshness:5,variety:7,club_share:5,ad_gap:20,ads_enabled:false};
const community={...fallback,reels:9,photos:7,club_share:12};
const hour=3600000;
function quality<T>(item:MixEntry<T>,rules:MixRules,session:MixSession){
  const age=item.timestamp!==undefined&&session.policy? (session.policy.asOf-item.timestamp)/hour : NaN;
  const timed=item.channel==='fixtures'||item.channel==='events';
  const recent=!Number.isFinite(age)?0:timed?
    (age>12?-0.5:Math.exp(-Math.abs(age)/48)):Math.exp(-Math.max(0,age)/96);
  const editorial=item.format==='video'?0.15:item.format==='photo'?0.08:0;
  return (item.live?2:0)+editorial+recent*rules.freshness/10+noise(session.seed,item.key)*0.72;
}

/** Weighted fair scheduling over a bounded number of source queues.
 * A group's share is split across its currently available formats. Large catalogs
 * cannot buy more slots by containing more rows. Compare at most six alternatives
 * per queue for author variety, with one stable random draw per item and position.
 * The pinned prefix is replayed against current eligibility, never resurrected.
 */
export function rankFeed<T>(entries:MixEntry<T>[],session:MixSession,pinned:readonly string[]=[]):T[]{
  const pools=new Map<string,Pool<T>>();
  const available=new Map<string,Candidate<T>>();
  const queue=new Map<string,Pool<T>>();
  for(const entry of entries){
    if(available.has(entry.key))continue;
    const rules=entry.owner==='fans'?community:session.policy?.scopes[entry.owner]??fallback;
    const weight=entry.channel==='text'?4:rules[entry.channel];
    if(!weight||!rules.club_share)continue;
    const id=entry.owner+'/'+entry.channel;
    let pool=pools.get(id);
    if(!pool){
      pool={id,owner:entry.owner,weight,share:rules.club_share,credit:0,items:[],head:0};
      pools.set(id,pool);
    }
    const candidate={...entry,quality:quality(entry,rules,session),variety:rules.variety/10};
    available.set(entry.key,candidate);
    queue.set(entry.key,pool);
    pool.items.push(candidate);
  }
  const decks=[...pools.values()];
  for(const deck of decks)deck.items.sort((a,b)=>b.quality-a.quality||a.key.localeCompare(b.key));
  const result:T[]=[],lastByAuthor=new Map<string,number>(),lastByType=new Map<string,number>();
  let lastShop=-4,lock=0;
  while(available.size){
    const position=result.length;
    const weights=new Map<string,number>(),shares=new Map<string,number>();
    for(const deck of decks){
      while(deck.head<deck.items.length&&!available.has(deck.items[deck.head].key))deck.head++;
      if(deck.head===deck.items.length)continue;
      weights.set(deck.owner,(weights.get(deck.owner)??0)+deck.weight);
      shares.set(deck.owner,deck.share);
    }
    const total=[...shares.values()].reduce((a,b)=>a+b,0);
    let pick:Candidate<T>|undefined,best=-Infinity;
    while(lock<pinned.length&&!pick)pick=available.get(pinned[lock++]);
    const fixed=!!pick;
    for(const deck of decks){
      if(deck.head>=deck.items.length)continue;
      deck.credit+=deck.share/total*deck.weight/weights.get(deck.owner)!;
      if(fixed)continue;
      const draw=noise(session.seed,deck.id+'#'+position)*0.55;
      for(let i=deck.head;i<Math.min(deck.items.length,deck.head+6);i++){
        const item=deck.items[i];
        if(!available.has(item.key))continue;
        if(item.channel==='products'&&(position<2||position-lastShop<4))continue;
        const sinceAuthor=position-(lastByAuthor.get(item.author)??-10);
        const sinceType=position-(lastByType.get(item.format)??-10);
        const fatigue=item.variety*((sinceAuthor===1?0.98:sinceAuthor===2?0.28:0)+(sinceType===1?0.45:0));
        const score=deck.credit+draw+item.quality*0.67-fatigue;
        if(score>best){best=score;pick=item;}
      }
    }
    // Avoid a tail consisting solely of products. Keep one card for a shop-only pool.
    if(!pick&&position===0)pick=decks.find(d=>d.head<d.items.length)?.items[0];
    if(!pick)break;
    queue.get(pick.key)!.credit-=1;
    lastByAuthor.set(pick.author,position);
    lastByType.set(pick.format,position);
    if(pick.channel==='products')lastShop=position;
    available.delete(pick.key);
    result.push(pick.value);
  }
  return result;
}
