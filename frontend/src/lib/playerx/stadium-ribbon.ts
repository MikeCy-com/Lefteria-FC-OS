import * as THREE from 'three';
import type {FootballResources} from '../football/resources.ts';
import {themes,validBoardFeed,type BoardFeed,type BoardCard} from './board-settings.ts';

const local:BoardFeed={version:1,ttl:45,seconds:8,effect:'fade',cards:[
  {text:'PLAYERX',theme:'lime'},{text:'ΛΕΥΤΕΡΙΑ FC',theme:'gold'},{text:'ONE TEAM  •  ONE DREAM',theme:'white'}]};

export function boardRotation(){
  let list=local,expiry=Infinity,elapsed=0,previous='';
  return {
    install(result:unknown,started:number){
      const next=validBoardFeed(result)&&result.cards.length?result:local;
      const key=JSON.stringify([next.cards,next.seconds,next.effect]);
      if(previous!==key){previous=key;elapsed=0;list=next;}
      expiry=next===local?Infinity:started+next.ttl*1000;
    },
    frame(now:number,dt:number,reduced:boolean){
      if(now>=expiry)this.install(null,now);
      elapsed=(elapsed+Math.max(0,dt))%(list.cards.length*list.seconds);
      const index=Math.floor(elapsed/list.seconds),card=list.cards[index];
      const blend=reduced||list.effect==='cut'||list.cards.length<2?0:
        Math.max(0,Math.floor((elapsed%list.seconds-list.seconds+.48)*25))/12;
      return {card,next:list.cards[(index+1)%list.cards.length],effect:list.effect,blend};
    }
  };
}

export function stadiumRibbon(scene:THREE.Scene,r:FootballResources,width:number,depth:number,
  signal:AbortSignal,invalidate:()=>void){
  const rotation=boardRotation(),W=768,H=96;
  const {context:ctx,map}=r.canvasMap(W,H,()=>{});
  map.wrapS=THREE.RepeatWrapping;
  const surface=r.material(new THREE.MeshBasicMaterial({map,toneMapped:false}));
  const positions:number[]=[],uv:number[]=[],triangles:number[]=[];
  const edge=(x:number,z:number,dx:number,dz:number)=>{
    const l=Math.round(Math.hypot(dx,dz)/7.6),a=positions.length/3;
    positions.push(x,.055,z,x+dx,.055,z+dz,x,.93,z,x+dx,.93,z+dz);
    uv.push(0,0,l,0,0,1,l,1);triangles.push(a,a+1,a+2,a+2,a+1,a+3);
  };
  // Front faces only. Behind a goal or on a low orbit the near board is culled.
  const X=width/2+2.55,Z=depth/2+2.02;
  edge(-X,-Z,2*X,0);edge(X,Z,-2*X,0);
  edge(-X,Z,0,-2*Z);edge(X,-Z,0,2*Z);
  const geometry=r.geometry(new THREE.BufferGeometry());
  geometry.setAttribute('position',new THREE.Float32BufferAttribute(positions,3));
  geometry.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2));geometry.setIndex(triangles);
  r.mesh(geometry,surface,scene).name='PlayerX LED';
  function paint(card:BoardCard,x:number,alpha:number){
    const [ground,light]=themes[card.theme];
    ctx.globalAlpha=alpha;ctx.fillStyle=ground;ctx.fillRect(x,0,W,H);
    ctx.fillStyle=light;ctx.fillRect(x+4,7,7,H-14);ctx.fillRect(x+W-11,7,7,H-14);
    ctx.font='900 58px sans-serif';ctx.textAlign='center';ctx.textBaseline='middle';
    ctx.fillText(card.text,x+W/2,H/2+2,W-60);
    ctx.globalAlpha=alpha*.12;ctx.fillStyle='#000';
    for(let i=3;i<H;i+=4)ctx.fillRect(x,i,W,1);
    ctx.globalAlpha=1;
  }
  const motion=window.matchMedia('(prefers-reduced-motion: reduce)');
  let last:BoardCard|undefined,lastStep=-1;
  function tick(dt:number){
    const {card,next,blend,effect}=rotation.frame(performance.now(),dt,motion.matches);
    if(last===card&&lastStep===blend)return;
    last=card;lastStep=blend;
    const shift=effect==='slide'?Math.round(blend*W):0;
    paint(card,-shift,1);
    if(blend)paint(next,shift?W-shift:0,shift?1:blend);
    map.needsUpdate=true;
  }
  tick(0);
  let timer=0,expiryTimer=0,request:AbortController|undefined;
  async function poll(){
    if(signal.aborted||document.hidden||request)return;
    clearTimeout(timer);
    const started=performance.now(),control=request=new AbortController();
    const timeout=setTimeout(()=>control.abort(),4000);
    let response:unknown;
    try{
      const data=await fetch('/playerx?boards=1',{headers:{Accept:'application/json'},cache:'no-store',
        credentials:'omit',redirect:'error',referrerPolicy:'no-referrer',signal:control.signal});
      if(data.ok&&data.headers.get('content-type')?.startsWith('application/json')){
        const text=await data.text();
        if(text.length<4096)response=JSON.parse(text);
      }
    }catch{/* No signed-in fallback, private endpoint or stale advertisement. */}
    finally{clearTimeout(timeout);request=undefined;}
    if(signal.aborted)return;
    clearTimeout(expiryTimer);
    rotation.install(response,started);tick(0);invalidate();
    if(validBoardFeed(response)&&response.cards.length){
      // A paused canvas also needs a fresh frame at the Cyprus date boundary.
      const remaining=started+response.ttl*1000-performance.now();
      if(remaining>0)expiryTimer=window.setTimeout(()=>{tick(0);invalidate();},Math.ceil(remaining)+1);
    }
    timer=window.setTimeout(poll,30000);
  }
  signal.addEventListener('abort',()=>{clearTimeout(timer);clearTimeout(expiryTimer);request?.abort();},{once:true});
  document.addEventListener('visibilitychange',()=>{if(!document.hidden){tick(0);invalidate();void poll();}},{signal});
  void poll();
  return tick;
}
