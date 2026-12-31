import {clubDay,snapshotInstant} from '../public/fixture-clock.ts';
import {publishedChoices} from '../public/website-campaigns.ts';
import {isPublishedWebsitePage} from '../public/website-pages.ts';
import type {PublicSections} from '../public/sections-types.ts';
import {BOARD_OWNER,BOARD_SLUG,boardSettings,safeLabel,type BoardFeed} from '../playerx/board-settings.ts';

const empty=():BoardFeed=>({version:1,cards:[],seconds:8,effect:'cut',ttl:45});

export async function activeBoards(pages:unknown,feed:PublicSections):Promise<BoardFeed>{
  if(!Array.isArray(pages)||pages.length!==1||!isPublishedWebsitePage(pages[0],BOARD_OWNER)||
     pages[0].slug!==BOARD_SLUG||feed?.organization_id!==BOARD_OWNER)return empty();
  const page=pages[0].page;
  if(page.menu_parent!=='hidden'||page.menu_order!==0||page.blocks.length!==1||
    page.blocks[0].type!=='paragraph'||page.blocks[0].url!==null||page.hero_window||page.native_sections)return empty();
  const config=boardSettings(page.blocks[0].text),now=snapshotInstant(feed);
  if(!config?.active||now===null)return empty();
  const day=clubDay(now);
  if(!day)return empty();
  const choices=await publishedChoices(feed,BOARD_OWNER,'sponsor');
  // Never authorize a name match or rely on IDs alone. Editing a name,
  // logo or public slug invalidates the previously approved fingerprint.
  const cards=[];
  for(const slot of config.slots){
    if(day<slot.start||day>slot.end)continue;
    const matches=choices.filter(c=>c.key===slot.key);
    if(matches.length!==1)continue;
    const {id,name}=matches[0];
    if(!safeLabel(name)||choices.filter(c=>c.id===id).length!==1)continue;
    cards.push({text:name,theme:slot.theme});
  }
  let ttl=45;
  while(ttl>0&&clubDay(now+ttl*1000)!==day)ttl--;
  return ttl&&cards.length?{version:1,cards,seconds:config.seconds,effect:config.effect,ttl}:empty();
}

// Only this representation goes through the existing school allow-list.
export function boardRequest(url:URL,request:Request){
  return request.method==='GET'&&url.pathname==='/playerx'&&url.search==='?boards=1'&&
    request.headers.get('accept')==='application/json';
}
export async function boardResponse(read:()=>Promise<BoardFeed>){
  let feed=empty();
  try{feed=await read();}catch{/* Unavailable publication never keeps an old sponsor alive. */}
  return Response.json(feed,{headers:{'Cache-Control':'private, no-store',Vary:'Accept','X-Content-Type-Options':'nosniff'}});
}
