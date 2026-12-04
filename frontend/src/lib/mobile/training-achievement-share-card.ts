import {educationalCatalog,validEducationalAchievements} from './training-achievements.ts';

export type ShareCardFormat='story'|'square';
const captions={
  first_lesson:'Ολοκλήρωσα το πρώτο μου μάθημα.',
  first_assessment:'Ολοκλήρωσα την πρώτη μου αξιολόγηση.',
  learning_consistency:'Συνεχίζω με συνέπεια την ποδοσφαιρική μου εκπαίδευση.',
  football_scholar:'Ολοκλήρωσα ένα σημαντικό εκπαιδευτικό ορόσημο.',
  first_football_iq:'Ολοκλήρωσα την πρώτη μου άσκηση Football IQ.',
  football_iq_explorer:'Εξερευνώ το Football IQ.',
  football_iq_scholar:'Εξελίσσω τις γνώσεις μου στο Football IQ.'
} as const;

// Presentation only. The caller must obtain fresh server authorization,
// including applicable guardian approval, before exposing preview/export.
// No identity or arbitrary text is accepted; this is not an authorization API.
export function educationalShareCard(collection:unknown,code:unknown,format:unknown){
  if((format!=='story'&&format!=='square')||!validEducationalAchievements(collection))return null;
  const badge=collection.items.find(x=>x.code===code&&x.earned);
  if(!badge)return null;
  return fixedShareCard(badge.code,format);
}

function fixedShareCard(code:unknown,format:ShareCardFormat){
  const meta=educationalCatalog.find(x=>x.code===code);
  if(!meta)return null;
  return Object.freeze({
    width:1080,height:format==='story'?1920:1080,
    brand:'ΛΕΥΤΕΡΙΑ FC ACADEMY',label:'TRAINING HUB · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ',
    title:meta.title, milestone:captions[meta.code],url:'https://lefteriafc.cy/',
    caption:captions[meta.code]+' | Training Hub · Ψηφιακή μάθηση | https://lefteriafc.cy/',
    filename:format==='story'?'training-hub-story.png':'training-hub-square.png'
  });
}

// Render using local canvas primitives only: no remote images, SDKs,
// device/account metadata, network requests or automatic publication.
export async function renderEducationalSharePng(collection:unknown,code:unknown,format:unknown):Promise<Blob|null>{
  return renderCard(educationalShareCard(collection,code,format));
}

// Strict server-response decoder for the future consent-gated export API.
// This is presentation-only validation, not a substitute for server authority.
export function authorizedEducationalShareCard(value:unknown,code:unknown,format:unknown){
  if((format!=='story'&&format!=='square')||typeof value!=='object'||value===null||Array.isArray(value))return null;
  const r=value as Record<string,unknown>;
  if(Object.keys(r).length!==4||!['status','catalog_version','code','format'].every(k=>Object.hasOwn(r,k))||
    r.status!=='authorized'||r.catalog_version!==1||r.code!==code||r.format!==format)return null;
  return fixedShareCard(code,format);
}

export async function renderAuthorizedEducationalSharePng(value:unknown,code:unknown,format:unknown):Promise<Blob|null>{
  return renderCard(authorizedEducationalShareCard(value,code,format));
}

async function renderCard(card:ReturnType<typeof fixedShareCard>):Promise<Blob|null>{
  if(!card||typeof document==='undefined')return null;
  const canvas=document.createElement('canvas');
  canvas.width=card.width;canvas.height=card.height;
  const ctx=canvas.getContext('2d');
  if(!ctx)return null;
  const middle=card.height/2;
  ctx.fillStyle='#111318';ctx.fillRect(0,0,card.width,card.height);
  ctx.strokeStyle='#e4bd67';ctx.lineWidth=4;ctx.strokeRect(48,48,984,card.height-96);
  ctx.textAlign='center';ctx.textBaseline='middle';
  const line=(value:string,y:number,size:number,color:string,weight=700)=>{
    ctx.font=weight+' '+size+'px sans-serif';ctx.fillStyle=color;
    ctx.fillText(value,540,y,900);
  };
  line(card.brand,middle-350,42,'#ffffff');
  line(card.label,middle-280,32,'#e4bd67');
  ctx.beginPath();ctx.arc(540,middle-95,110,0,Math.PI*2);
  ctx.strokeStyle='#e4bd67';ctx.lineWidth=8;ctx.stroke();
  ctx.beginPath();ctx.moveTo(487,middle-95);ctx.lineTo(525,middle-56);ctx.lineTo(594,middle-132);
  ctx.lineWidth=14;ctx.lineCap='round';ctx.lineJoin='round';ctx.stroke();
  line(card.title,middle+90,62,'#ffffff');
  line(card.milestone,middle+185,38,'#ffffff',400);
  line('ONE TEAM • ONE DREAM',middle+285,34,'#e4bd67');
  line(card.url,middle+350,30,'#ffffff',400);
  return new Promise(resolve=>canvas.toBlob(blob=>resolve(blob?.type==='image/png'?blob:null),'image/png'));
}
